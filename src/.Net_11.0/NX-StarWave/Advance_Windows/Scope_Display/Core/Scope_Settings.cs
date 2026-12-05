using Auto_Measurements;
using System;
using System.Collections.Generic;

namespace Scope_Display
{
    public enum Grid_Style { Dots, Lines, Axes_Only, Off }
    public enum Trace_Interpolation { Linear, Sinc }
    public enum Grid_Preset { Single, Dual, Quad, Tabs }

    /// <summary>Vertical setup of one input (C1..C4). Displayed position in divisions = (value + Offset) / Volts_Per_Div.</summary>
    public sealed class Channel_Settings
    {
        public string Name { get; set; } = "C1";
        public string Color { get; set; } = "#FFF2E600";
        public bool Visible { get; set; } = true;
        public double Volts_Per_Div { get; set; } = 0.1;
        public double Offset { get; set; }
        /// <summary>Rescale from the next waveform (set at start and by Auto Setup).</summary>
        public bool Auto_Pending { get; set; } = true;
    }

    /// <summary>One docked grid: which inputs it shows and its own horizontal view.</summary>
    public sealed class Grid_Settings
    {
        public int Id { get; set; }
        public string Title { get; set; } = "Grid 1";
        public bool[] Channels { get; set; } = { true, true, true, true };
        /// <summary>NaN = auto (the whole record fills the 10 divisions).</summary>
        public double Time_Per_Div { get; set; } = double.NaN;
        /// <summary>Time at the center of the grid; NaN = auto (record center).</summary>
        public double Center_Time { get; set; } = double.NaN;
    }

    /// <summary>One measurement slot (P1..P8) of the parameter table.</summary>
    public sealed class Parameter_Settings
    {
        public bool Enabled { get; set; } = true;
        public int Source { get; set; } // 0..3 = C1..C4
        public Measurement_ID Measurement { get; set; } = Measurement_ID.Frequency;
    }

    /// <summary>Everything the window saves: the AvalonDock layout plus the settings it can't hold.</summary>
    public sealed class Scope_Layout_File
    {
        public int Version { get; set; } = 1;
        public string Dock_Layout_Xml { get; set; }
        public List<Channel_Settings> Channels { get; set; } = new List<Channel_Settings>();
        public List<Grid_Settings> Grids { get; set; } = new List<Grid_Settings>();
        public List<Parameter_Settings> Parameters { get; set; } = new List<Parameter_Settings>();
        public Grid_Style Grid_Style { get; set; } = Grid_Style.Dots;
        public Trace_Interpolation Interpolation { get; set; } = Trace_Interpolation.Sinc;
        public double Trace_Thickness { get; set; } = 1.2;
    }

    public static class Scope_Defaults
    {
        /// <summary>WaveRunner-like channel colors: C1 yellow, C2 pink, C3 cyan, C4 green.</summary>
        public static readonly string[] Colors = { "#FFF2E600", "#FFFF5FA2", "#FF27C7FF", "#FF3DE05A" };

        public static List<Parameter_Settings> Parameters()
        {
            var list = new List<Parameter_Settings>();
            for (int c = 0; c < 4; c++)
            {
                list.Add(new Parameter_Settings { Source = c, Measurement = Measurement_ID.Frequency });
                list.Add(new Parameter_Settings { Source = c, Measurement = Measurement_ID.Peak_Peak });
            }
            return list;
        }

        /// <summary>Picks V/div and offset so the waveform fills about 6 of the 8 divisions, centered.</summary>
        public static void Auto_Scale(Channel_Settings ch, double min, double max)
        {
            if (double.IsNaN(min) || double.IsNaN(max)) return;
            double span = max - min;
            if (!(span > 0)) span = Math.Max(Math.Abs(max), 1e-3) * 0.5;
            ch.Volts_Per_Div = Scope_Math.Step_At_Least(span / 6.0);
            ch.Offset = -(max + min) / 2.0;
            ch.Auto_Pending = false;
        }
    }
}
