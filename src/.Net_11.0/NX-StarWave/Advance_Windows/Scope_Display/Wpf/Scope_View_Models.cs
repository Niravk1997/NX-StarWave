using Auto_Measurements;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Scope_Display
{
    public abstract class Scope_Notify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Channel descriptor box at the bottom of the window (C1..C4).</summary>
    public sealed class Channel_Descriptor : Scope_Notify
    {
        public int Index { get; }
        public string Label => "C" + (Index + 1);

        public Channel_Descriptor(int index) { Index = index; }

        private string name_ = "", vdiv_ = "", offset_ = "", points_ = "", units_ = "V";
        private Brush color_ = Brushes.White;
        private bool visible_ = true, has_data_;

        public string Name { get => name_; set => Set(ref name_, value); }
        public Brush Color { get => color_; set => Set(ref color_, value); }
        public string Volts_Per_Div { get => vdiv_; set => Set(ref vdiv_, value); }
        public string Offset { get => offset_; set => Set(ref offset_, value); }
        public string Points { get => points_; set => Set(ref points_, value); }
        public string Units { get => units_; set => Set(ref units_, value); }
        public bool Visible { get => visible_; set => Set(ref visible_, value); }
        public bool Has_Data { get => has_data_; set => Set(ref has_data_, value); }
    }

    /// <summary>Timebase descriptor box: the active grid's horizontal setup and the record's sample rate.</summary>
    public sealed class Timebase_Descriptor : Scope_Notify
    {
        private string grid_ = "", delay_ = "", tdiv_ = "", samples_ = "", mode_ = "";
        public string Grid { get => grid_; set => Set(ref grid_, value); }
        public string Delay { get => delay_; set => Set(ref delay_, value); }
        public string Time_Per_Div { get => tdiv_; set => Set(ref tdiv_, value); }
        public string Samples { get => samples_; set => Set(ref samples_, value); }
        public string Mode { get => mode_; set => Set(ref mode_, value); }
    }

    /// <summary>One column (P1..P8) of the measurement table: value of the last acquisition plus statistics.</summary>
    public sealed class Parameter_Column : Scope_Notify
    {
        public int Index { get; }
        public Parameter_Settings Settings { get; }
        internal readonly Running_Statistics Stats = new Running_Statistics();

        public Parameter_Column(int index, Parameter_Settings settings)
        {
            Index = index;
            Settings = settings;
            Clear();
        }

        private string header_ = "", value_ = "", mean_ = "", min_ = "", max_ = "", sdev_ = "", num_ = "", status_ = "";
        private Brush color_ = Brushes.Gray;

        public string Header { get => header_; set => Set(ref header_, value); }
        public Brush Color { get => color_; set => Set(ref color_, value); }
        public string Value { get => value_; set => Set(ref value_, value); }
        public string Mean { get => mean_; set => Set(ref mean_, value); }
        public string Min { get => min_; set => Set(ref min_, value); }
        public string Max { get => max_; set => Set(ref max_, value); }
        public string Sdev { get => sdev_; set => Set(ref sdev_, value); }
        public string Num { get => num_; set => Set(ref num_, value); }
        public string Status { get => status_; set => Set(ref status_, value); }

        public void Clear()
        {
            Stats.Reset();
            Value = Mean = Min = Max = Sdev = "---";
            Num = "0";
            Status = "";
        }

        /// <summary>Adds one acquisition's result and refreshes the cells.</summary>
        public void Add(Measurement_Result result, string unit)
        {
            var info = Measurement_Catalog.Get(Settings.Measurement);
            if (result.Is_Valid) Stats.Add(result.Value);
            Value = Format(info, result.Is_Valid ? result.Value : double.NaN, unit);
            Mean = Format(info, Stats.Mean, unit);
            Min = Format(info, Stats.Min, unit);
            Max = Format(info, Stats.Max, unit);
            Sdev = Format(info, Stats.Std_Dev, unit);
            Num = Stats.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Status = result.Is_Valid ? "✓" : "⚠";
        }

        internal static string Format(Measurement_Info info, double v, string y_unit)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "---";
            switch (info.Unit_Kind)
            {
                case Measurement_Unit_Kind.Percent: return v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " %";
                case Measurement_Unit_Kind.Count: return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                default: return Scope_Math.Format(v, info.Unit(y_unit), 5);
            }
        }
    }
}
