using Node_Model_Classes;
using System;

namespace NodifyMath
{
    /// <summary>
    /// An input or output connector of a node. Outputs push waveforms to every input connected to them.
    /// </summary>
    public sealed partial class Flow_Port : Observable_Object
    {
        public Flow_Port(Flow_Node node, string name, bool is_Input)
        {
            Node = node;
            Name_ = name;
            Is_Input = is_Input;
        }

        public Flow_Node Node { get; }
        public bool Is_Input { get; }

        private string Name_;
        public string Name
        {
            get => Name_;
            set => Set(ref Name_, value);
        }

        private bool Is_Connected_;
        public bool Is_Connected
        {
            get => Is_Connected_;
            internal set => Set(ref Is_Connected_, value);
        }

        /// <summary>Latest waveform on this port (null until something arrives).</summary>
        public Node_Waveform_Model Value { get; internal set; }

        //Inputs connected to this output. Copy-on-write so the engine thread can iterate without locks.
        internal Flow_Port[] Targets = Array.Empty<Flow_Port>();

        //Output connected to this input (inputs take a single connection)
        internal Flow_Port Source;

        public int Index => Is_Input ? Node.Inputs.IndexOf(this) : Node.Outputs.IndexOf(this);
    }
}
