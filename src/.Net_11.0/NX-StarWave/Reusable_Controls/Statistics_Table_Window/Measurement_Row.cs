using Auto_Measurements;
using Measurement_Plot;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Statistics_Table
{
    /// <summary>
    /// One line of the statistics table. Value is the latest record; Mean/Min/Max/Stdev/Count accumulate every cycle
    /// (for per-cycle measurements such as Period) or every record (for the others), the way a scope's statistics do.
    /// Values/Date_Times keep one value per record for the Plot and Save buttons.
    /// </summary>
    public sealed class Measurement_Row : INotifyPropertyChanged
    {
        internal readonly object Lock = new object();
        internal readonly Running_Statistics Stats = new Running_Statistics();
        internal readonly List<double> Values = new List<double>();
        internal readonly List<double> Date_Times = new List<double>();
        internal Measurement_Plot_Window Plot_Window;

        public Measurement_Info Info { get; }
        public string Label => Info.Short_Name + ":";
        public string Tooltip => Info.Name + " - " + Info.Description;

        internal Measurement_Row(Measurement_Info info)
        {
            Info = info;
        }

        private string value_ = "---", mean_ = "---", min_ = "---", max_ = "---", stdev_ = "---", count_ = "0";
        public string Value { get => value_; private set => Set(ref value_, value); }
        public string Mean { get => mean_; private set => Set(ref mean_, value); }
        public string Min { get => min_; private set => Set(ref min_, value); }
        public string Max { get => max_; private set => Set(ref max_, value); }
        public string Stdev { get => stdev_; private set => Set(ref stdev_, value); }
        public string Count { get => count_; private set => Set(ref count_, value); }

        /// <summary>Formats and publishes the current numbers. Call with Lock held.</summary>
        internal void Refresh_Display(double latest, string y_unit)
        {
            Value = Format(latest, y_unit);
            Mean = Format(Stats.Mean, y_unit);
            Min = Format(Stats.Min, y_unit);
            Max = Format(Stats.Max, y_unit);
            Stdev = Format(Stats.Std_Dev, y_unit);
            Count = Stats.Count.ToString(CultureInfo.CurrentCulture);
        }

        internal void Clear_Display()
        {
            Value = Mean = Min = Max = Stdev = "---";
            Count = "0";
        }

        private static readonly Axis_Scale_Config.Axis_Config Scale = new Axis_Scale_Config.Axis_Config();

        internal string Format(double v, string y_unit)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "---";
            switch (Info.Unit_Kind)
            {
                case Measurement_Unit_Kind.Percent:
                    return v.ToString("0.000", CultureInfo.CurrentCulture) + " %";
                case Measurement_Unit_Kind.Count:
                    return v.ToString(v == System.Math.Floor(v) ? "0" : "0.###", CultureInfo.CurrentCulture);
                default:
                    return Scale.Value_SI_Prefix(v, 4) + Info.Unit(y_unit);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Set(ref string field, string value, [CallerMemberName] string name = null)
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
