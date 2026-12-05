using Node_Model_Classes;
using NodeNetwork_Math;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace NodifyMath
{
    /// <summary>X1 + X2, X1 - X2, X1 * X2 or X1 / X2.</summary>
    public sealed partial class Basic_Math_Node : Waveform_Math_Node
    {
        public override string Type_Key => "Basic_Math";

        public int Math_Type { get; }

        public Basic_Math_Node(int math_Type, string background_Hex = "#FF00B7F4", string foreground_Hex = "#FFFFFFFF", string units = "V")
        {
            Math_Type = Math.Clamp(math_Type, 0, 3);
            Title = new[] { "(X1 + X2)", "(X1 - X2)", "(X1 * X2)", "(X1 / X2)" }[Math_Type];
            Category = NodeCategory.Basic_Math;
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Units = units;
            Create_Ports(new[] { "X1", "X2" });
        }

        protected override double[] Compute(Node_Waveform_Model[] inputs)
        {
            double[] a = inputs[0].Y_Values, b = inputs[1].Y_Values;
            int n = inputs[0].Data_points;
            var r = new double[n];
            switch (Math_Type)
            {
                case 0: for (int i = 0; i < n; i++) r[i] = Check(a[i] + b[i]); break;
                case 1: for (int i = 0; i < n; i++) r[i] = Check(a[i] - b[i]); break;
                case 2: for (int i = 0; i < n; i++) r[i] = Check(a[i] * b[i]); break;
                default: for (int i = 0; i < n; i++) r[i] = Check(a[i] / b[i]); break;
            }
            return r;
        }

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Math_Type"] = F(Math_Type);
        }
    }

    /// <summary>X1 combined with a constant: X1 + V, X1 - V, V - X1, X1 * V, X1 / V, V / X1.</summary>
    public sealed partial class Value_Math_Node : Waveform_Math_Node
    {
        public override string Type_Key => "Value_Math";

        public static readonly string[] Operation_Names = { "X1 + Value", "X1 - Value", "Value - X1", "X1 * Value", "X1 / Value", "Value / X1" };

        private int Math_Type_;
        public int Math_Type
        {
            get => Math_Type_;
            set { if (Set(ref Math_Type_, Math.Clamp(value, 0, 5))) Update_Title(); }
        }

        private double Math_Value_;
        public double Math_Value
        {
            get => Math_Value_;
            set { if (Set(ref Math_Value_, value)) Update_Title(); }
        }

        public Value_Math_Node(int math_Type = 0, double math_Value = 0, string background_Hex = "#FF00B7F4", string foreground_Hex = "#FFFFFFFF", string units = "V")
        {
            Category = NodeCategory.Basic_Math;
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Units = units;
            Math_Type_ = Math.Clamp(math_Type, 0, 5);
            Math_Value_ = math_Value;
            Update_Title();
            Create_Ports(new[] { "X1" });
        }

        private void Update_Title()
        {
            string v = Math_Value.ToString(CultureInfo.InvariantCulture);
            Title = Math_Type switch
            {
                0 => $"(X1 + {v})",
                1 => $"(X1 - {v})",
                2 => $"({v} - X1)",
                3 => $"(X1 * {v})",
                4 => $"(X1 / {v})",
                _ => $"({v} / X1)",
            };
        }

        protected override double[] Compute(Node_Waveform_Model[] inputs)
        {
            double[] a = inputs[0].Y_Values;
            double v = Math_Value;
            int n = inputs[0].Data_points;
            var r = new double[n];
            switch (Math_Type)
            {
                case 0: for (int i = 0; i < n; i++) r[i] = Check(a[i] + v); break;
                case 1: for (int i = 0; i < n; i++) r[i] = Check(a[i] - v); break;
                case 2: for (int i = 0; i < n; i++) r[i] = Check(v - a[i]); break;
                case 3: for (int i = 0; i < n; i++) r[i] = Check(a[i] * v); break;
                case 4: for (int i = 0; i < n; i++) r[i] = Check(a[i] / v); break;
                default: for (int i = 0; i < n; i++) r[i] = Check(v / a[i]); break;
            }
            return r;
        }

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Math_Type"] = F(Math_Type);
            state["Math_Value"] = F(Math_Value);
        }
    }

    /// <summary>Rotates the waveform samples left or right (circular shift).</summary>
    public sealed partial class Waveform_Shift_Node : Waveform_Math_Node
    {
        public override string Type_Key => "Waveform_Shift";

        private int Direction_;
        /// <summary>0 = right, 1 = left.</summary>
        public int Direction
        {
            get => Direction_;
            set { if (Set(ref Direction_, value == 1 ? 1 : 0)) Update_Title(); }
        }

        private int Shift_Value_;
        public int Shift_Value
        {
            get => Shift_Value_;
            set { if (Set(ref Shift_Value_, Math.Max(0, value))) Update_Title(); }
        }

        public Waveform_Shift_Node(int direction = 0, int shift_Value = 0, string background_Hex = "#FF00B7F4", string foreground_Hex = "#FFFFFFFF", string units = "V")
        {
            Category = NodeCategory.Basic_Math;
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Units = units;
            Direction_ = direction == 1 ? 1 : 0;
            Shift_Value_ = Math.Max(0, shift_Value);
            Update_Title();
            Create_Ports(new[] { "X1" });
        }

        private void Update_Title() => Title = Direction == 0 ? $"Shift Right by {Shift_Value}" : $"Shift Left by {Shift_Value}";

        protected override double[] Compute(Node_Waveform_Model[] inputs)
        {
            var y = inputs[0].Y_Values;
            int n = inputs[0].Data_points;
            var r = new double[n];
            if (n == 0) return r;
            int d = Shift_Value % n;
            if (Direction == 0)
            {
                Array.Copy(y, 0, r, d, n - d);
                Array.Copy(y, n - d, r, 0, d);
            }
            else
            {
                Array.Copy(y, d, r, 0, n - d);
                Array.Copy(y, 0, r, n - d, d);
            }
            return r;
        }

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Direction"] = F(Direction);
            state["Shift_Value"] = F(Shift_Value);
        }
    }
}
