using System.Collections.Generic;

namespace Auto_Measurements
{
    /// <summary>Every automatic measurement the engine can make (names follow the LeCroy WaveRunner set).</summary>
    public enum Measurement_ID
    {
        // Horizontal (timing)
        Frequency,
        Period,
        Width_Positive,
        Width_Negative,
        Duty_Positive,
        Duty_Negative,
        Rise_10_90,
        Fall_90_10,
        Rise_20_80,
        Fall_80_20,
        Slew_Rate_Rise,
        Slew_Rate_Fall,
        Delay,
        Cycles,
        Rising_Edges,
        Falling_Edges,

        // Vertical (amplitude)
        Peak_Peak,
        Amplitude,
        Top,
        Base,
        Maximum,
        Minimum,
        Mean,
        Cyclic_Mean,
        Median,
        RMS,
        Cyclic_RMS,
        Std_Dev,
        Cyclic_Std_Dev,
        Overshoot_Positive,
        Overshoot_Negative,
        Area,
        Cyclic_Area,
        Points,
    }

    public enum Measurement_Group { Horizontal, Vertical }

    /// <summary>What a value is measured in. The display unit is resolved from this and the channel's Y unit.</summary>
    public enum Measurement_Unit_Kind
    {
        Time,            // s
        Frequency,       // Hz
        Vertical,        // channel unit (V, A, ...)
        Vertical_Time,   // channel unit x s (area)
        Vertical_per_Time, // channel unit / s (slew rate)
        Percent,         // %
        Count,           // plain number
    }

    public sealed class Measurement_Info
    {
        public Measurement_ID ID { get; }
        public string Name { get; }
        public string Short_Name { get; }
        public Measurement_Group Group { get; }
        public Measurement_Unit_Kind Unit_Kind { get; }
        /// <summary>True when the measurement is made once per cycle/edge, so statistics count every cycle.</summary>
        public bool Per_Cycle { get; }
        public string Description { get; }

        internal Measurement_Info(Measurement_ID id, string name, string short_name, Measurement_Group group, Measurement_Unit_Kind unit_kind, bool per_cycle, string description)
        {
            ID = id; Name = name; Short_Name = short_name; Group = group; Unit_Kind = unit_kind; Per_Cycle = per_cycle; Description = description;
        }

        public string Unit(string Y_Unit)
        {
            switch (Unit_Kind)
            {
                case Measurement_Unit_Kind.Time: return "s";
                case Measurement_Unit_Kind.Frequency: return "Hz";
                case Measurement_Unit_Kind.Vertical: return Y_Unit;
                case Measurement_Unit_Kind.Vertical_Time: return Y_Unit + "s";
                case Measurement_Unit_Kind.Vertical_per_Time: return Y_Unit + "/s";
                case Measurement_Unit_Kind.Percent: return "%";
                default: return "";
            }
        }

        public override string ToString() => Name;
    }

    public static class Measurement_Catalog
    {
        private static readonly Measurement_Info[] Items =
        {
            new Measurement_Info(Measurement_ID.Frequency, "Frequency", "Freq", Measurement_Group.Horizontal, Measurement_Unit_Kind.Frequency, true, "1 / period of each cycle, measured between consecutive edges at the mid level"),
            new Measurement_Info(Measurement_ID.Period, "Period", "Period", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "Time between consecutive edges of the same slope at the mid level"),
            new Measurement_Info(Measurement_ID.Width_Positive, "Width +", "Width+", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "Rising to next falling mid-level crossing"),
            new Measurement_Info(Measurement_ID.Width_Negative, "Width -", "Width-", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "Falling to next rising mid-level crossing"),
            new Measurement_Info(Measurement_ID.Duty_Positive, "Duty Cycle +", "Duty+", Measurement_Group.Horizontal, Measurement_Unit_Kind.Percent, true, "Width + as a percentage of the period"),
            new Measurement_Info(Measurement_ID.Duty_Negative, "Duty Cycle -", "Duty-", Measurement_Group.Horizontal, Measurement_Unit_Kind.Percent, true, "Width - as a percentage of the period"),
            new Measurement_Info(Measurement_ID.Rise_10_90, "Rise Time 10-90%", "Rise", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "Low to high reference level on rising edges"),
            new Measurement_Info(Measurement_ID.Fall_90_10, "Fall Time 90-10%", "Fall", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "High to low reference level on falling edges"),
            new Measurement_Info(Measurement_ID.Rise_20_80, "Rise Time 20-80%", "Rise2080", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "20% to 80% of amplitude on rising edges"),
            new Measurement_Info(Measurement_ID.Fall_80_20, "Fall Time 80-20%", "Fall8020", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, true, "80% to 20% of amplitude on falling edges"),
            new Measurement_Info(Measurement_ID.Slew_Rate_Rise, "Slew Rate +", "Slew+", Measurement_Group.Horizontal, Measurement_Unit_Kind.Vertical_per_Time, true, "(High - Low reference level) / rise time"),
            new Measurement_Info(Measurement_ID.Slew_Rate_Fall, "Slew Rate -", "Slew-", Measurement_Group.Horizontal, Measurement_Unit_Kind.Vertical_per_Time, true, "(Low - High reference level) / fall time"),
            new Measurement_Info(Measurement_ID.Delay, "Delay", "Delay", Measurement_Group.Horizontal, Measurement_Unit_Kind.Time, false, "Time from the trigger (t = 0) to the first mid-level crossing"),
            new Measurement_Info(Measurement_ID.Cycles, "Cycles", "Cycles", Measurement_Group.Horizontal, Measurement_Unit_Kind.Count, false, "Number of complete cycles in the record"),
            new Measurement_Info(Measurement_ID.Rising_Edges, "Rising Edges", "Edges+", Measurement_Group.Horizontal, Measurement_Unit_Kind.Count, false, "Number of rising mid-level crossings"),
            new Measurement_Info(Measurement_ID.Falling_Edges, "Falling Edges", "Edges-", Measurement_Group.Horizontal, Measurement_Unit_Kind.Count, false, "Number of falling mid-level crossings"),

            new Measurement_Info(Measurement_ID.Peak_Peak, "Peak to Peak", "Pk-Pk", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Maximum - Minimum"),
            new Measurement_Info(Measurement_ID.Amplitude, "Amplitude", "Ampl", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Top - Base"),
            new Measurement_Info(Measurement_ID.Top, "Top", "Top", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Most common level in the upper half of the signal (histogram)"),
            new Measurement_Info(Measurement_ID.Base, "Base", "Base", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Most common level in the lower half of the signal (histogram)"),
            new Measurement_Info(Measurement_ID.Maximum, "Maximum", "Max", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Highest sample"),
            new Measurement_Info(Measurement_ID.Minimum, "Minimum", "Min", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Lowest sample"),
            new Measurement_Info(Measurement_ID.Mean, "Mean", "Mean", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Average of all samples"),
            new Measurement_Info(Measurement_ID.Cyclic_Mean, "Cyclic Mean", "CycMean", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Average over a whole number of cycles"),
            new Measurement_Info(Measurement_ID.Median, "Median", "Median", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Middle sample value"),
            new Measurement_Info(Measurement_ID.RMS, "RMS", "RMS", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "Root mean square of all samples (DC + AC)"),
            new Measurement_Info(Measurement_ID.Cyclic_RMS, "Cyclic RMS", "CycRMS", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "RMS over a whole number of cycles"),
            new Measurement_Info(Measurement_ID.Std_Dev, "Standard Deviation", "Stdev", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "AC RMS of all samples"),
            new Measurement_Info(Measurement_ID.Cyclic_Std_Dev, "Cyclic Std Dev", "CycSdev", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical, false, "AC RMS over a whole number of cycles"),
            new Measurement_Info(Measurement_ID.Overshoot_Positive, "Overshoot +", "Ovs+", Measurement_Group.Vertical, Measurement_Unit_Kind.Percent, false, "(Maximum - Top) / Amplitude"),
            new Measurement_Info(Measurement_ID.Overshoot_Negative, "Overshoot -", "Ovs-", Measurement_Group.Vertical, Measurement_Unit_Kind.Percent, false, "(Base - Minimum) / Amplitude"),
            new Measurement_Info(Measurement_ID.Area, "Area", "Area", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical_Time, false, "Integral of the waveform over the record"),
            new Measurement_Info(Measurement_ID.Cyclic_Area, "Cyclic Area", "CycArea", Measurement_Group.Vertical, Measurement_Unit_Kind.Vertical_Time, false, "Integral over a whole number of cycles"),
            new Measurement_Info(Measurement_ID.Points, "Points", "Points", Measurement_Group.Vertical, Measurement_Unit_Kind.Count, false, "Number of samples in the record"),
        };

        private static readonly Dictionary<Measurement_ID, Measurement_Info> By_ID = Build();

        private static Dictionary<Measurement_ID, Measurement_Info> Build()
        {
            var d = new Dictionary<Measurement_ID, Measurement_Info>();
            foreach (var i in Items) d[i.ID] = i;
            return d;
        }

        public static IReadOnlyList<Measurement_Info> All => Items;

        public static Measurement_Info Get(Measurement_ID id) => By_ID[id];

        /// <summary>The measurements the statistics table always showed before; still the default selection.</summary>
        public static readonly Measurement_ID[] Default_Selection =
        {
            Measurement_ID.Frequency, Measurement_ID.Period, Measurement_ID.Peak_Peak, Measurement_ID.Mean,
            Measurement_ID.RMS, Measurement_ID.Minimum, Measurement_ID.Maximum, Measurement_ID.Std_Dev,
        };
    }
}
