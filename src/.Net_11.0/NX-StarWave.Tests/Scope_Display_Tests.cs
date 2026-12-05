using NX_StarWave.Waveform_Model_Classes;
using Scope_Display;

/// <summary>Checks of the WPF-free part of the scope display window (Advance_Windows/Scope_Display/Core).</summary>
static class Scope_Display_Tests
{
    public static void Run(Checker Check)
    {
        bool Near(double a, double b, double tol) => Math.Abs(a - b) <= tol;

        // ---------- 1-2-5 steps ----------
        Check("1-2-5: smallest step at least the value", Scope_Math.Step_At_Least(0.037) == 0.05 && Scope_Math.Step_At_Least(0.05) == 0.05
            && Scope_Math.Step_At_Least(0.051) == 0.1 && Scope_Math.Step_At_Least(3e-9) == 5e-9 && Scope_Math.Step_At_Least(1.0) == 1,
            $"{Scope_Math.Step_At_Least(0.037)} {Scope_Math.Step_At_Least(0.051)} {Scope_Math.Step_At_Least(3e-9)}");
        Check("1-2-5: next step up/down", Scope_Math.Next_Step(0.05, 1) == 0.1 && Scope_Math.Next_Step(0.1, -1) == 0.05
            && Scope_Math.Next_Step(2e-9, 1) == 5e-9 && Scope_Math.Next_Step(5e-9, 1) == 1e-8 && Scope_Math.Next_Step(1, -1) == 0.5,
            $"{Scope_Math.Next_Step(0.05, 1)} {Scope_Math.Next_Step(0.1, -1)} {Scope_Math.Next_Step(5e-9, 1)}");

        // ---------- formatting ----------
        string f1 = Scope_Math.Format(0.12345, "V"), f2 = Scope_Math.Format(25e-9, "s", 3), f3 = Scope_Math.Format(99.99996e6, "Hz", 5), f4 = Scope_Math.Format(-0.0005, "V", 3);
        Check("engineering format with SI prefixes", f1 == "123.5 mV" && f2 == "25.0 ns" && f3 == "100.00 MHz" && f4 == "-500 µV", $"{f1} | {f2} | {f3} | {f4}");
        Check("units from channel info", Scope_Math.Units_From_Info("CH1,\"s\",\"Volts\"") == "V" && Scope_Math.Units_From_Info("A") == "A" && Scope_Math.Units_From_Info(null, "V") == "V");

        // ---------- decimation ----------
        {
            int n = 1_000_000;
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++) { x[i] = i * 1e-9; y[i] = Math.Sin(i * 1e-4); }
            y[123_457] = 5; // one-sample glitch
            var r = Trace_Decimator.Decimate(x, y, n, 0, n * 1e-9, 800);
            double peak = 0;
            for (int i = 0; i < r.Count; i++) peak = Math.Max(peak, r.Values[i]);
            Check("min/max decimation keeps a 1-sample glitch on a 1M-point record", r.Is_Envelope && r.Count <= 1600 && peak == 5, $"{r.Count} points, peak {peak}");

            var z = Trace_Decimator.Decimate(x, y, n, 100e-9, 200e-9, 800);
            Check("zoomed in: plain samples with one sample of margin", !z.Is_Envelope && z.Count == 102 && Near(z.Times[0], 99e-9, 1e-18) && Near(z.Times[z.Count - 1], 200e-9, 1e-18), $"{z.Count}, {z.Times[0]}..{z.Times[z.Count - 1]}");
        }

        // ---------- sin(x)/x ----------
        {
            // 100 MHz at 2 GS/s, 500 points: 20 samples per cycle, as in the uploaded recording.
            int n = 500; double dt = 0.5e-9;
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++) { x[i] = -125e-9 + i * dt; y[i] = Math.Sin(2 * Math.PI * 100e6 * x[i] + 0.3); }
            var s = Trace_Decimator.Sinc(x, y, n, -125e-9, 125e-9, 1600);
            Check("sinc: used for a sparse record", s.HasValue && !s.Value.Is_Envelope);
            var v = s.Value;
            double worst = 0, worst_sample = 0;
            for (int k = 0; k < v.Count; k++)
            {
                double t = v.Times[k];
                if (t < -110e-9 || t > 110e-9) continue; // away from the record ends
                worst = Math.Max(worst, Math.Abs(v.Values[k] - Math.Sin(2 * Math.PI * 100e6 * t + 0.3)));
            }
            for (int i = 20; i < n - 20; i++)
            {
                int k = Array.FindIndex(v.Times, t => Math.Abs(t - x[i]) < 1e-15);
                if (k >= 0) worst_sample = Math.Max(worst_sample, Math.Abs(v.Values[k] - y[i]));
            }
            Check("sinc: reconstructs the sine between samples, keeps the samples", worst < 2e-3 && worst_sample < 1e-12, $"between {worst:E1}, at samples {worst_sample:E1}");
            Check("sinc: not used when there are more samples than pixels", Trace_Decimator.Sinc(x, y, n, -125e-9, 125e-9, 400) == null);
        }

        // ---------- data mailbox ----------
        {
            var state = new Scope_State(new[] { "A", null, "", "D" }, null);
            Check("state: names and default colors", state.Channels[0].Name == "A" && state.Channels[1].Name == "C2" && state.Channels[2].Name == "C3"
                && state.Channels[1].Color == Scope_Defaults.Colors[1]);
            Channel_Waveform_Data Wave(double v, int n = 100) =>
                new Channel_Waveform_Data(true, Enumerable.Range(0, n).Select(i => i * 1e-9).ToArray(), Enumerable.Repeat(v, n).ToArray(), n * 1e-9, 0, n * 1e-9, n, "V");
            state.Post(1, Wave(1)); state.Post(1, Wave(2)); state.Post(3, Wave(3));
            int mask = state.Take_Pending();
            Check("state: only the newest waveform per input is kept", mask == 0b1010 && state.Latest[1].Y_Data[0] == 2 && state.Acquisitions[1] == 1 && state.Take_Pending() == 0);
            var (a, b) = state.Record_Span();
            Check("state: record span covers N sample intervals", a == 0 && Near(b, 100e-9, 1e-21), $"{a}..{b}");

            var ch = new Channel_Settings();
            Scope_Defaults.Auto_Scale(ch, -0.17, 0.19);
            Check("auto scale: about 6 divisions, centered", ch.Volts_Per_Div == 0.1 && Near(ch.Offset, -0.01, 1e-12) && !ch.Auto_Pending, $"{ch.Volts_Per_Div} V/div, offset {ch.Offset}");
        }
    }
}
