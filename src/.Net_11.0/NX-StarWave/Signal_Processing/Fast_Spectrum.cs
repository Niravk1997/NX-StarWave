using System;
using System.Numerics;

namespace NX_StarWave.Signal_Processing
{
    /// <summary>
    /// Single-sided RMS magnitude spectrum of a real waveform. The FFT plan and buffers are kept between calls,
    /// so repeated acquisitions of the same record length allocate nothing.
    /// Even lengths pack the real samples into a half-length complex FFT (half the work).
    /// </summary>
    public sealed class Fast_Spectrum
    {
        private int Planned_Length = -1;
        private Mixed_Radix_FFT Plan;
        private Complex[] Buffer = Array.Empty<Complex>();
        private Complex[] Split_Twiddles = Array.Empty<Complex>(); //exp(-2*pi*i*k/N), k < N/2

        /// <summary>
        /// Writes samples.Length / 2 RMS magnitudes (linear units) into rms_Out.
        /// window may be null (rectangular); window_Gain_Correction is N / sum(window).
        /// </summary>
        public void Compute(ReadOnlySpan<double> samples, double[] window, double window_Gain_Correction, Span<double> rms_Out)
        {
            int n = samples.Length;
            int half = n / 2;
            if (n < 2) return;
            if (rms_Out.Length < half) throw new ArgumentException("Output is shorter than samples.Length / 2.");
            if (window != null && window.Length != n) throw new ArgumentException("Window length must match the sample count.");

            Prepare(n);

            if ((n & 1) == 0)
            {
                //z[t] = x[2t] + i*x[2t+1]  ->  Z = FFT_{N/2}(z)  ->  split into the N-point spectrum
                var z = Buffer;
                for (int t = 0; t < half; t++)
                {
                    double re = samples[2 * t], im = samples[2 * t + 1];
                    if (window != null) { re *= window[2 * t]; im *= window[2 * t + 1]; }
                    z[t] = new Complex(re, im);
                }
                Plan.Forward(z);

                for (int k = 0; k < half; k++)
                {
                    Complex zk = z[k];
                    Complex zc = Complex.Conjugate(z[k == 0 ? 0 : half - k]);
                    Complex even = (zk + zc) * 0.5;
                    Complex odd = (zk - zc) * new Complex(0, -0.5);
                    Complex xk = even + Split_Twiddles[k] * odd;
                    rms_Out[k] = Spectrum_Scaling.Bin_Rms(k, n, window_Gain_Correction, xk.Magnitude);
                }
            }
            else
            {
                var z = Buffer;
                for (int t = 0; t < n; t++) z[t] = new Complex(window == null ? samples[t] : samples[t] * window[t], 0);
                Plan.Forward(z);
                for (int k = 0; k < half; k++)
                {
                    rms_Out[k] = Spectrum_Scaling.Bin_Rms(k, n, window_Gain_Correction, z[k].Magnitude);
                }
            }
        }

        private void Prepare(int n)
        {
            if (n == Planned_Length) return;
            bool even = (n & 1) == 0;
            int fft_Length = even ? n / 2 : n;
            Plan = new Mixed_Radix_FFT(fft_Length);
            Buffer = new Complex[fft_Length];
            if (even)
            {
                Split_Twiddles = new Complex[n / 2];
                for (int k = 0; k < n / 2; k++)
                {
                    double angle = -2.0 * Math.PI * k / n;
                    Split_Twiddles[k] = new Complex(Math.Cos(angle), Math.Sin(angle));
                }
            }
            Planned_Length = n;
        }
    }
}
