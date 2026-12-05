using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Forward FFT (no scaling) for any length, planned once per length and reused.
    ///
    /// Oscilloscope record lengths (500, 2500, 15000, 50000, 130000, 1M ...) are rarely powers of two.
    /// MathNet handles those with Bluestein's algorithm, which is several times slower. This is a
    /// self-sorting (Stockham) mixed-radix FFT with radix 4/2/3/5 butterflies, a generic butterfly for other
    /// small primes, and Bluestein only for lengths with a prime factor above 64. Large transforms run their
    /// butterflies in parallel.
    /// </summary>
    public sealed class Mixed_Radix_FFT
    {
        private const int Largest_Direct_Prime = 64;
        private const int Parallel_Threshold = 1 << 15;

        public int Length { get; }

        private readonly int[] Radices;
        private readonly Complex[] Twiddles; //exp(-2*pi*i*k/N), k < N
        private readonly Complex[] Work;

        //Bluestein (chirp-z) data, used when Length has a large prime factor
        private readonly Mixed_Radix_FFT Bluestein_FFT;
        private readonly Complex[] Chirp;          //exp(-i*pi*k^2/N)
        private readonly Complex[] Chirp_Spectrum; //FFT of the conjugate chirp filter
        private readonly Complex[] Bluestein_Buffer;

        public Mixed_Radix_FFT(int length)
        {
            if (length < 1) throw new ArgumentOutOfRangeException(nameof(length));
            Length = length;
            var radices = Factor(length);

            if (radices == null)
            {
                //Bluestein: length-N DFT as a convolution of length M = power of two >= 2N - 1
                int m = 1;
                while (m < 2 * length - 1) m <<= 1;
                Bluestein_FFT = new Mixed_Radix_FFT(m);
                Chirp = new Complex[length];
                for (int k = 0; k < length; k++)
                {
                    long k2 = (long)k * k % (2L * length); //keep the angle small for accuracy
                    double angle = -Math.PI * k2 / length;
                    Chirp[k] = new Complex(Math.Cos(angle), Math.Sin(angle));
                }
                Chirp_Spectrum = new Complex[m];
                Chirp_Spectrum[0] = Complex.Conjugate(Chirp[0]);
                for (int k = 1; k < length; k++)
                {
                    Chirp_Spectrum[k] = Chirp_Spectrum[m - k] = Complex.Conjugate(Chirp[k]);
                }
                Bluestein_FFT.Forward(Chirp_Spectrum);
                Bluestein_Buffer = new Complex[m];
                return;
            }

            Radices = radices;
            Twiddles = new Complex[length];
            for (int k = 0; k < length; k++)
            {
                double angle = -2.0 * Math.PI * k / length;
                Twiddles[k] = new Complex(Math.Cos(angle), Math.Sin(angle));
            }
            Work = new Complex[length];
        }

        //Radix list (4s first, then 2, 3, 5, other small primes) or null if a prime factor is too large
        private static int[] Factor(int n)
        {
            var radices = new List<int>();
            while (n % 4 == 0) { radices.Add(4); n /= 4; }
            if (n % 2 == 0) { radices.Add(2); n /= 2; }
            for (int p = 3; p <= Largest_Direct_Prime && n > 1; p += 2)
            {
                while (n % p == 0) { radices.Add(p); n /= p; }
            }
            return n == 1 ? radices.ToArray() : null;
        }

        /// <summary>In-place forward DFT: X[f] = sum_t x[t] exp(-2*pi*i*t*f/N).</summary>
        public void Forward(Complex[] data)
        {
            if (data.Length != Length) throw new ArgumentException("Data length does not match the FFT length.");
            if (Length == 1) return;

            if (Radices == null)
            {
                Forward_Bluestein(data);
                return;
            }

            Complex[] x = data, y = Work;
            int n = Length, s = 1;
            foreach (int p in Radices)
            {
                int m = n / p;
                Stage(x, y, p, m, s);
                (x, y) = (y, x);
                n = m;
                s *= p;
            }
            if (!ReferenceEquals(x, data)) Array.Copy(x, data, Length);
        }

        //One Stockham decimation-in-frequency stage: s interleaved transforms of length n = p*m
        //y[k + s*(r + p*q)] = w_n^(q*r) * sum_j x[k + s*(q + m*j)] * w_p^(j*r)
        private void Stage(Complex[] x, Complex[] y, int p, int m, int s)
        {
            if (Length >= Parallel_Threshold && m >= 64)
            {
                int chunks = Math.Min(m, Environment.ProcessorCount * 4);
                Parallel.For(0, chunks, chunk =>
                {
                    int q0 = (int)((long)m * chunk / chunks), q1 = (int)((long)m * (chunk + 1) / chunks);
                    Stage_Range(x, y, p, m, s, q0, q1);
                });
            }
            else
            {
                Stage_Range(x, y, p, m, s, 0, m);
            }
        }

        private void Stage_Range(Complex[] x, Complex[] y, int p, int m, int s, int q0, int q1)
        {
            var tw = Twiddles;
            int N = Length;
            int sm = s * m;
            switch (p)
            {
                case 2:
                    for (int q = q0; q < q1; q++)
                    {
                        Complex w1 = tw[q * s];
                        int i0 = s * q, o0 = s * 2 * q;
                        for (int k = 0; k < s; k++)
                        {
                            Complex a0 = x[i0 + k], a1 = x[i0 + k + sm];
                            y[o0 + k] = a0 + a1;
                            y[o0 + k + s] = w1 * (a0 - a1);
                        }
                    }
                    break;

                case 4:
                    for (int q = q0; q < q1; q++)
                    {
                        Complex w1 = tw[q * s], w2 = tw[2 * q * s], w3 = tw[3 * q * s];
                        int i0 = s * q, o0 = s * 4 * q;
                        for (int k = 0; k < s; k++)
                        {
                            Complex a0 = x[i0 + k], a1 = x[i0 + k + sm], a2 = x[i0 + k + 2 * sm], a3 = x[i0 + k + 3 * sm];
                            Complex b0 = a0 + a2, b1 = a0 - a2, b2 = a1 + a3;
                            Complex d = a1 - a3;
                            Complex b3 = new Complex(d.Imaginary, -d.Real); //-i * (a1 - a3)
                            y[o0 + k] = b0 + b2;
                            y[o0 + k + s] = w1 * (b1 + b3);
                            y[o0 + k + 2 * s] = w2 * (b0 - b2);
                            y[o0 + k + 3 * s] = w3 * (b1 - b3);
                        }
                    }
                    break;

                case 3:
                    {
                        const double c = -0.5;
                        double sn = -Math.Sqrt(3) / 2; //sin(-2*pi/3)
                        for (int q = q0; q < q1; q++)
                        {
                            Complex w1 = tw[q * s], w2 = tw[2 * q * s];
                            int i0 = s * q, o0 = s * 3 * q;
                            for (int k = 0; k < s; k++)
                            {
                                Complex a0 = x[i0 + k], a1 = x[i0 + k + sm], a2 = x[i0 + k + 2 * sm];
                                Complex t1 = a1 + a2, t2 = a0 + c * t1;
                                Complex d = a1 - a2;
                                Complex t3 = new Complex(-sn * d.Imaginary, sn * d.Real); //i*sn*(a1-a2)
                                y[o0 + k] = a0 + t1;
                                y[o0 + k + s] = w1 * (t2 + t3);
                                y[o0 + k + 2 * s] = w2 * (t2 - t3);
                            }
                        }
                    }
                    break;

                default:
                    {
                        //Generic radix-p butterfly (direct p-point DFT), for 5 and other small primes
                        int step = N / p; //w_p^1 == W_N^(N/p)
                        var a = new Complex[p];
                        for (int q = q0; q < q1; q++)
                        {
                            int i0 = s * q, o0 = s * p * q;
                            for (int k = 0; k < s; k++)
                            {
                                for (int j = 0; j < p; j++) a[j] = x[i0 + k + j * sm];
                                for (int r = 0; r < p; r++)
                                {
                                    Complex sum = a[0];
                                    int idx = 0, inc = r * step;
                                    for (int j = 1; j < p; j++)
                                    {
                                        idx += inc;
                                        if (idx >= N) idx -= N;
                                        sum += a[j] * tw[idx];
                                    }
                                    y[o0 + k + r * s] = r == 0 ? sum : tw[(int)((long)q * r * s % N)] * sum;
                                }
                            }
                        }
                    }
                    break;
            }
        }

        private void Forward_Bluestein(Complex[] data)
        {
            var b = Bluestein_Buffer;
            int n = Length, m = b.Length;
            for (int k = 0; k < n; k++) b[k] = data[k] * Chirp[k];
            Array.Clear(b, n, m - n);
            Bluestein_FFT.Forward(b);
            for (int k = 0; k < m; k++) b[k] = Complex.Conjugate(b[k] * Chirp_Spectrum[k]); //conj trick: inverse via forward
            Bluestein_FFT.Forward(b);
            double scale = 1.0 / m;
            for (int k = 0; k < n; k++) data[k] = Complex.Conjugate(b[k]) * scale * Chirp[k];
        }
    }
}
