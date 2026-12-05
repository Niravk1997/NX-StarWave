using Node_Model_Classes;
using NodeNetwork_Math;
using System;
using System.Collections.Generic;

namespace NodifyMath
{
    public enum Graph_Kind
    {
        YT,
        FFT,
        Histogram,
        Histogram_2_Inputs,
        /// <summary>LeCroy WaveRunner-style display with four inputs (C1..C4) and dockable grids.</summary>
        Scope_Display,
    }

    /// <summary>
    /// Display node: forwards every new waveform on its inputs to its graph window
    /// (YT, FFT, histogram, a 2-input histogram, or the 4-input scope display).
    /// </summary>
    public sealed partial class Graph_Node : Waveform_Node
    {
        public override string Type_Key => "Graph";

        public Graph_Kind Kind { get; }

        public sealed class Input_Settings : Observable_Object
        {
            private string Color_ = "#0072BD";
            public string Color { get => Color_; set => Set(ref Color_, value); }

            private int Bucket_Count_ = 50;
            public int Bucket_Count { get => Bucket_Count_; set => Set(ref Bucket_Count_, Math.Max(1, value)); }
        }

        /// <summary>Per-input trace color and histogram bucket count.</summary>
        public Input_Settings[] Settings { get; }

        private readonly int[] Last_Keys;

        /// <summary>Latest waveform on each input (used to fill a newly opened window).</summary>
        public Node_Waveform_Model[] Latest_Inputs { get; }

        public Graph_Node(Graph_Kind kind, string background_Hex = "#FF7B68EE", string foreground_Hex = "#FFFFFFFF", string units = "V")
        {
            Kind = kind;
            Category = kind switch
            {
                Graph_Kind.YT or Graph_Kind.Scope_Display => NodeCategory.YT_Graphs,
                Graph_Kind.FFT => NodeCategory.FFT_Graphs,
                _ => NodeCategory.Histogram_Graphs,
            };
            int inputs = kind == Graph_Kind.Scope_Display ? 4 : kind == Graph_Kind.Histogram_2_Inputs ? 2 : 1;
            Title = inputs == 1 ? "1 Input" : inputs + " Inputs";
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Units = units;

            Settings = new Input_Settings[inputs];
            Last_Keys = new int[inputs];
            Latest_Inputs = new Node_Waveform_Model[inputs];
            for (int i = 0; i < inputs; i++)
            {
                Add_Input(kind == Graph_Kind.Scope_Display ? "C" + (i + 1) : "Input " + (i + 1));
                Settings[i] = new Input_Settings();
                Last_Keys[i] = -1;
            }
            if (kind == Graph_Kind.Scope_Display)
            {
                // WaveRunner channel colors: yellow, pink, cyan, green.
                string[] colors = { "#FFF2E600", "#FFFF5FA2", "#FF27C7FF", "#FF3DE05A" };
                for (int i = 0; i < inputs; i++) Settings[i].Color = colors[i];
            }
            if (kind == Graph_Kind.Histogram_2_Inputs)
            {
                Settings[0].Color = "#6E00C9FF";
                Settings[1].Color = "#6F00FF1A";
            }
        }

        protected internal override void On_Input(Flow_Port input)
        {
            int index = Inputs.IndexOf(input);
            var value = input.Value;
            if (index < 0 || value == null || value.Unique_ID == Last_Keys[index]) return;
            Last_Keys[index] = value.Unique_ID;
            Latest_Inputs[index] = value;
            Latest_Waveform = value;
            On_Display_Wpf(index, value);
        }

        /// <summary>Hook for the WPF part (sends the waveform to the open graph window).</summary>
        partial void On_Display_Wpf(int input_Index, Node_Waveform_Model value);

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Kind"] = Kind.ToString();
            for (int i = 0; i < Settings.Length; i++)
            {
                state["Input_" + (i + 1) + "_Name"] = Inputs[i].Name;
                state["Input_" + (i + 1) + "_Color"] = Settings[i].Color;
                state["Input_" + (i + 1) + "_Buckets"] = F(Settings[i].Bucket_Count);
            }
        }
    }
}
