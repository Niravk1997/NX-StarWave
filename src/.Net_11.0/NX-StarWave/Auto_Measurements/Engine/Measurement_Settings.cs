namespace Auto_Measurements
{
    public enum Top_Base_Method
    {
        /// <summary>Top/Base are the most common levels in the upper/lower half (like a scope). Falls back to Max/Min
        /// when the signal has no flat levels (sine, triangle).</summary>
        Histogram,
        /// <summary>Top = Maximum, Base = Minimum.</summary>
        Min_Max,
    }

    /// <summary>Reference levels and edge detection settings shared by all timing measurements.</summary>
    public sealed class Measurement_Settings
    {
        /// <summary>Low, mid and high reference levels in percent of Amplitude (Top - Base), measured from Base.</summary>
        public double Low_Percent { get; set; } = 10;
        public double Mid_Percent { get; set; } = 50;
        public double High_Percent { get; set; } = 90;

        /// <summary>Total width of the hysteresis band around the mid level, in percent of Amplitude. A crossing only counts
        /// once the signal has gone fully through the band, so noise riding on a slow edge can't create extra edges.</summary>
        public double Hysteresis_Percent { get; set; } = 10;

        public Top_Base_Method Top_Base { get; set; } = Top_Base_Method.Histogram;

        /// <summary>Statistics tables: add every cycle of a timing measurement (scope style) instead of one value per record. Off by default.</summary>
        public bool Statistics_Per_Cycle { get; set; } = false;

        public Measurement_Settings Clone() => (Measurement_Settings)MemberwiseClone();

        public static Measurement_Settings Create_Default() => new Measurement_Settings();
    }

    /// <summary>One measurement of one record. Per-cycle measurements carry every cycle's value in Samples.</summary>
    public readonly struct Measurement_Result
    {
        public readonly double Value;
        public readonly double[] Samples;

        public Measurement_Result(double value, double[] samples)
        {
            Value = value;
            Samples = samples;
        }

        public bool Is_Valid => !double.IsNaN(Value) && !double.IsInfinity(Value);

        public static readonly Measurement_Result Invalid = new Measurement_Result(double.NaN, System.Array.Empty<double>());

        public static Measurement_Result Single(double value) =>
            double.IsNaN(value) || double.IsInfinity(value) ? Invalid : new Measurement_Result(value, new[] { value });
    }

    /// <summary>Welford running mean / standard deviation with min, max and count. Not thread-safe; lock around it.</summary>
    public sealed class Running_Statistics
    {
        private double mean, m2;
        public long Count { get; private set; }
        public double Min { get; private set; } = double.NaN;
        public double Max { get; private set; } = double.NaN;
        public double Mean => Count > 0 ? mean : double.NaN;
        /// <summary>Sample standard deviation (n - 1), matching the previous MathNet-based table.</summary>
        public double Std_Dev => Count > 1 ? System.Math.Sqrt(m2 / (Count - 1)) : (Count == 1 ? 0 : double.NaN);

        public void Add(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return;
            Count++;
            double d = v - mean;
            mean += d / Count;
            m2 += d * (v - mean);
            if (Count == 1) { Min = v; Max = v; }
            else
            {
                if (v < Min) Min = v;
                if (v > Max) Max = v;
            }
        }

        public void Add(double[] values)
        {
            if (values == null) return;
            for (int i = 0; i < values.Length; i++) Add(values[i]);
        }

        public void Reset()
        {
            mean = 0; m2 = 0; Count = 0; Min = double.NaN; Max = double.NaN;
        }
    }
}
