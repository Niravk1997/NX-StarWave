using Node_Model_Classes;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodifyMath
{
    public enum Node_Status
    {
        Success,
        Warning,
        Error,
        Data_Point_Total_Time_Mismatch,
        Failed,
    }

    /// <summary>Base for nodes that work on waveforms: status light, units, settings panel.</summary>
    public abstract partial class Waveform_Node : Flow_Node
    {
        private Node_Status Status_ = Node_Status.Success;
        public Node_Status Status
        {
            get => Status_;
            set => Set(ref Status_, value);
        }

        private string Units_ = "V";
        public string Units
        {
            get => Units_;
            set => Set(ref Units_, value);
        }

        private bool Show_Settings_;
        /// <summary>Shows the node's settings panel (name, units, options).</summary>
        public bool Show_Settings
        {
            get => Show_Settings_;
            set => Set(ref Show_Settings_, value);
        }

        /// <summary>Latest waveform this node produced or displayed (used to fill a newly opened graph window).</summary>
        public Node_Waveform_Model Latest_Waveform { get; protected set; }

        public override void Save_State(IDictionary<string, string> state)
        {
            state["Units"] = Units;
        }
    }

    /// <summary>
    /// Base for math nodes: N waveform inputs, one waveform output.
    ///
    /// Same rules as NodeMath: a result is computed when every input holds a waveform, all inputs have the same
    /// number of points and total time, and every input has new data since the last result (or any input, when
    /// "update when some inputs update" is on). NaN, infinite and out-of-range results are replaced by 0 and counted.
    /// </summary>
    public abstract partial class Waveform_Math_Node : Waveform_Node
    {
        public Flow_Port Output { get; private set; }

        private int[] Last_Keys = Array.Empty<int>();

        private int Primary_Input_ = 1;
        /// <summary>1-based input whose time axis (X values) the result uses.</summary>
        public int Primary_Input
        {
            get => Primary_Input_;
            set => Set(ref Primary_Input_, Math.Clamp(value, 1, Math.Max(1, Inputs.Count)));
        }

        private int Error_Count_Infinity_;
        public int Error_Count_Infinity { get => Error_Count_Infinity_; private set => Set(ref Error_Count_Infinity_, value); }

        private int Error_Count_NAN_;
        public int Error_Count_NAN { get => Error_Count_NAN_; private set => Set(ref Error_Count_NAN_, value); }

        private int Error_Count_Min_;
        public int Error_Count_Min { get => Error_Count_Min_; private set => Set(ref Error_Count_Min_, value); }

        private int Error_Count_Max_;
        public int Error_Count_Max { get => Error_Count_Max_; private set => Set(ref Error_Count_Max_, value); }

        //Counted during a computation, published once at the end
        private int Count_Infinity, Count_NAN, Count_Min, Count_Max;
        private double Max_Allowed = 1E+9, Min_Allowed = -1E+9;

        protected void Create_Ports(IEnumerable<string> input_Names, string output_Name = "Output")
        {
            foreach (var name in input_Names) Add_Input(name);
            Output = Add_Output(output_Name);
            Last_Keys = Enumerable.Repeat(-1, Inputs.Count).ToArray();
        }

        /// <summary>Single-input nodes skip the "same length" check (there is nothing to compare).</summary>
        protected virtual bool Requires_Matching_Inputs => Inputs.Count > 1;

        protected internal override void On_Input(Flow_Port input)
        {
            int n = Inputs.Count;
            var values = new Node_Waveform_Model[n];
            for (int i = 0; i < n; i++)
            {
                values[i] = Inputs[i].Value;
                if (values[i] == null) return; //wait until every input has data (keep the previous result)
            }

            if (Requires_Matching_Inputs)
            {
                for (int i = 1; i < n; i++)
                {
                    if (values[i].Data_points != values[0].Data_points || values[i].Total_Time != values[0].Total_Time)
                    {
                        Status = Node_Status.Data_Point_Total_Time_Mismatch;
                        return;
                    }
                }
            }

            bool all_New = true, any_New = false;
            for (int i = 0; i < n; i++)
            {
                bool is_New = values[i].Unique_ID != Last_Keys[i];
                all_New &= is_New;
                any_New |= is_New;
            }
            if (!(all_New || (any_New && Graph != null && Graph.Update_When_Some_Inputs_Update))) return;
            for (int i = 0; i < n; i++) Last_Keys[i] = values[i].Unique_ID;

            Count_Infinity = Count_NAN = Count_Min = Count_Max = 0;
            if (Graph != null) { Max_Allowed = Graph.Max_Value_Allowed; Min_Allowed = Graph.Min_Value_Allowed; }

            double[] results;
            try
            {
                results = Compute(values);
            }
            catch (Exception ex)
            {
                Status = Node_Status.Failed;
                Log(Title + ": " + ex.Message, 1);
                return;
            }
            if (results == null)
            {
                Status = Node_Status.Failed;
                return;
            }

            Error_Count_Infinity = Count_Infinity;
            Error_Count_NAN = Count_NAN;
            Error_Count_Min = Count_Min;
            Error_Count_Max = Count_Max;
            Status = (Count_Infinity | Count_NAN | Count_Min | Count_Max) != 0 ? Node_Status.Error : Node_Status.Success;

            var primary = values[Math.Clamp(Primary_Input, 1, n) - 1];
            var result = new Node_Waveform_Model(primary.Unique_ID, primary.Data_points, primary.Total_Time, primary.Start_Time, primary.Stop_Time, primary.X_Values, results, Units);
            Latest_Waveform = result;
            On_Result(result);
            Publish(Output, result);
        }

        /// <summary>Computes the output samples. Return null if the operation failed.</summary>
        protected abstract double[] Compute(Node_Waveform_Model[] inputs);

        /// <summary>Replaces NaN, infinite and out-of-range values with 0 and counts them (call for every result sample).</summary>
        protected double Check(double value)
        {
            if (double.IsNaN(value)) { Count_NAN++; return 0; }
            if (double.IsInfinity(value)) { Count_Infinity++; return 0; }
            if (value >= Max_Allowed) { Count_Max++; return 0; }
            if (value <= Min_Allowed) { Count_Min++; return 0; }
            return value;
        }

        /// <summary>Adds errors counted elsewhere (for example by an expression parser) to this computation's counters.</summary>
        protected void Add_Error_Counts(int infinity, int nan, int min, int max)
        {
            Count_Infinity += infinity;
            Count_NAN += nan;
            Count_Min += min;
            Count_Max += max;
        }

        protected double Max_Value_Allowed => Max_Allowed;
        protected double Min_Value_Allowed => Min_Allowed;

        /// <summary>Hook for the WPF part (feeds the node's open graph windows).</summary>
        partial void On_Result_Wpf(Node_Waveform_Model result);

        private void On_Result(Node_Waveform_Model result) => On_Result_Wpf(result);

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Primary_Input"] = F(Primary_Input);
        }
    }
}
