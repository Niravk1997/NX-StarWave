using NX_StarWave.Waveform_Model_Classes;
using System;
using System.Threading;

namespace Scope_Display
{
    /// <summary>
    /// Data shared by all grids of one scope display window.
    ///
    /// Input threads only ever call Post(): the newest waveform per input replaces any that hasn't been shown yet
    /// (a "latest frame" mailbox, so a fast source can't build up a queue). The window's UI thread calls Take_Pending()
    /// on its refresh timer and everything else runs on that thread.
    /// </summary>
    public sealed class Scope_State
    {
        public const int Inputs = 4;

        private readonly Channel_Waveform_Data[] Pending = new Channel_Waveform_Data[Inputs];
        private int Pending_Count;

        /// <summary>Waveform currently shown on each input (UI thread).</summary>
        public readonly Channel_Waveform_Data[] Latest = new Channel_Waveform_Data[Inputs];

        /// <summary>Acquisitions shown per input (UI thread).</summary>
        public readonly long[] Acquisitions = new long[Inputs];

        public readonly Channel_Settings[] Channels = new Channel_Settings[Inputs];

        public Grid_Style Grid_Style { get; set; } = Grid_Style.Dots;
        public Trace_Interpolation Interpolation { get; set; } = Trace_Interpolation.Sinc;
        public double Trace_Thickness { get; set; } = 1.2;

        /// <summary>Bumped whenever data or vertical settings change, so grids know to redraw.</summary>
        public int Version { get; private set; }

        public Scope_State(string[] names, string[] colors)
        {
            for (int i = 0; i < Inputs; i++)
            {
                Channels[i] = new Channel_Settings
                {
                    Name = names != null && i < names.Length && !string.IsNullOrWhiteSpace(names[i]) ? names[i] : "C" + (i + 1),
                    Color = colors != null && i < colors.Length && !string.IsNullOrWhiteSpace(colors[i]) ? colors[i] : Scope_Defaults.Colors[i],
                };
            }
        }

        /// <summary>Thread-safe: hands a new waveform to the display. Returns false if the input index is invalid.</summary>
        public bool Post(int input, Channel_Waveform_Data data)
        {
            if (input < 0 || input >= Inputs || data == null || data.Y_Data == null || data.X_Data == null) return false;
            lock (Pending)
            {
                if (Pending[input] == null) Pending_Count++;
                Pending[input] = data;
            }
            return true;
        }

        /// <summary>UI thread: moves posted waveforms to Latest. Returns which inputs changed (bit mask).</summary>
        public int Take_Pending()
        {
            int mask = 0;
            if (Volatile.Read(ref Pending_Count) == 0) return 0;
            lock (Pending)
            {
                for (int i = 0; i < Inputs; i++)
                {
                    if (Pending[i] == null) continue;
                    Latest[i] = Pending[i];
                    Pending[i] = null;
                    Acquisitions[i]++;
                    mask |= 1 << i;
                }
                Pending_Count = 0;
            }
            if (mask != 0) Version++;
            return mask;
        }

        public void Touch() => Version++;

        /// <summary>Drops every waveform (pending and shown) when the window closes.</summary>
        public void Release()
        {
            lock (Pending)
            {
                for (int i = 0; i < Inputs; i++) { Pending[i] = null; Latest[i] = null; }
                Pending_Count = 0;
            }
        }

        /// <summary>Time span covered by all waveforms (for auto timebase); NaN if there is no data.</summary>
        public (double Start, double Stop) Record_Span(bool[] which = null)
        {
            double a = double.PositiveInfinity, b = double.NegativeInfinity;
            for (int i = 0; i < Inputs; i++)
            {
                if (which != null && !which[i]) continue;
                var d = Latest[i];
                if (d == null) continue;
                int n = Math.Min(d.Data_Points, Math.Min(d.X_Data.Length, d.Y_Data.Length));
                if (n == 0) continue;
                // A record covers N sample intervals (Stop = Start + N * dt), so the screen ends one interval after the last sample.
                double dt = n > 1 ? (d.X_Data[n - 1] - d.X_Data[0]) / (n - 1) : 0;
                a = Math.Min(a, d.X_Data[0]);
                b = Math.Max(b, d.X_Data[n - 1] + dt);
            }
            return double.IsInfinity(a) ? (double.NaN, double.NaN) : (a, b);
        }

        public static int Points(Channel_Waveform_Data d) => d == null ? 0 : Math.Min(d.Data_Points, Math.Min(d.X_Data?.Length ?? 0, d.Y_Data?.Length ?? 0));
    }
}
