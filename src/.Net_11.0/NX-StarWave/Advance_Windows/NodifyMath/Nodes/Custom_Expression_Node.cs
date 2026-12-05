using Create_Custom_Math_Expression_Node;
using Custom_Math_Expression_Class;
using Node_Model_Classes;
using NodeNetwork_Math;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NodifyMath
{
    /// <summary>
    /// User-defined math expression with 1 to 7 inputs, evaluated per sample with mXparser ("Slow")
    /// or MathNet.Symbolics ("Fast", 1 to 4 inputs). Same expression files and parsers as NodeMath.
    /// </summary>
    public sealed partial class Custom_Expression_Node : Waveform_Math_Node
    {
        public override string Type_Key => "Custom_Expression";

        public string Expression { get; }
        public string Library_Speed { get; }
        public string Output_Name { get; }
        public string[] Input_Names { get; }

        private readonly Custom_Math_Expression_Parse Parser;

        public Custom_Expression_Node(string name, NodeCategory category, string background_Hex, string foreground_Hex, string units,
                                      string library_Speed, string expression, string output_Name, IReadOnlyList<string> input_Names)
        {
            if (input_Names == null || input_Names.Count < 1 || input_Names.Count > 7)
                throw new ArgumentException("Custom expressions take 1 to 7 inputs.");

            Title = name;
            Category = category;
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Units = units;
            Expression = expression;
            Output_Name = output_Name;
            Input_Names = input_Names.ToArray();

            bool fast = string.Equals(library_Speed, "Fast", StringComparison.OrdinalIgnoreCase) && Input_Names.Length <= 4;
            Library_Speed = fast ? "Fast" : "Slow";
            Parser = fast ? Create_Fast_Parser() : Create_Slow_Parser();

            Create_Ports(Input_Names, output_Name);
        }

        /// <summary>Builds a node from an entry of the Create Custom Math Expression window or an expression file.</summary>
        public static Custom_Expression_Node From_Data(Custom_Math_Expression_Node_Data data)
        {
            var names = new[] { data.X1, data.X2, data.X3, data.X4, data.X5, data.X6, data.X7 }.Take(data.Total_Inputs + 1).ToArray();
            return new Custom_Expression_Node(data.Expression_Name, (NodeCategory)data.Category, data.Background, data.Foreground, data.Units,
                                              data.Using_Fast_Expression_Parsing_Library ? "Fast" : "Slow", data.Expression, data.Output, names);
        }

        private Custom_Math_Expression_Parse Create_Slow_Parser()
        {
            var x = Input_Names;
            return x.Length switch
            {
                1 => new mXparser_Expression_Parser(Expression, Output_Name, x[0]),
                2 => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1]),
                3 => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2]),
                4 => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2], x[3]),
                5 => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2], x[3], x[4]),
                6 => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2], x[3], x[4], x[5]),
                _ => new mXparser_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2], x[3], x[4], x[5], x[6]),
            };
        }

        private Custom_Math_Expression_Parse Create_Fast_Parser()
        {
            var x = Input_Names;
            return x.Length switch
            {
                1 => new MathNET_Symbolics_Expression_Parser(Expression, Output_Name, x[0]),
                2 => new MathNET_Symbolics_Expression_Parser(Expression, Output_Name, x[0], x[1]),
                3 => new MathNET_Symbolics_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2]),
                _ => new MathNET_Symbolics_Expression_Parser(Expression, Output_Name, x[0], x[1], x[2], x[3]),
            };
        }

        protected override double[] Compute(Node_Waveform_Model[] i)
        {
            Parser.Max_Value_Allowed = Max_Value_Allowed;
            Parser.Min_Value_Allowed = Min_Value_Allowed;
            var r = i.Length switch
            {
                1 => Parser.Compute_Expression(i[0]),
                2 => Parser.Compute_Expression(i[0], i[1]),
                3 => Parser.Compute_Expression(i[0], i[1], i[2]),
                4 => Parser.Compute_Expression(i[0], i[1], i[2], i[3]),
                5 => Parser.Compute_Expression(i[0], i[1], i[2], i[3], i[4]),
                6 => Parser.Compute_Expression(i[0], i[1], i[2], i[3], i[4], i[5]),
                _ => Parser.Compute_Expression(i[0], i[1], i[2], i[3], i[4], i[5], i[6]),
            };
            if (!r.isValid)
            {
                Log(Title + ": " + r.Message, 1);
                return null;
            }
            Add_Error_Counts(r.Infinity_Count, r.NAN_Count, r.Min_Count, r.Max_Count);
            return r.Results;
        }

        public override void Save_State(IDictionary<string, string> state)
        {
            base.Save_State(state);
            state["Expression"] = Expression;
            state["Library"] = Library_Speed;
            state["Output_Name"] = Output_Name;
            state["Inputs"] = string.Join("\u001F", Input_Names); //unit separator: names may contain commas
            state["Category"] = F((int)Category);
        }
    }
}
