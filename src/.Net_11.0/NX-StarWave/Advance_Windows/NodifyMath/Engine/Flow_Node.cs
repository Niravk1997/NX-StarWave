using Node_Model_Classes;
using NodeNetwork_Math;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace NodifyMath
{
    /// <summary>
    /// Base class of every NodifyMath node. This part has no WPF dependencies (the window-specific parts,
    /// such as the canvas location and graph windows, live in *.Wpf.cs partial files).
    /// </summary>
    public abstract partial class Flow_Node : Observable_Object
    {
        /// <summary>Identifies the node type in saved layouts.</summary>
        public abstract string Type_Key { get; }

        public ObservableCollection<Flow_Port> Inputs { get; } = new ObservableCollection<Flow_Port>();
        public ObservableCollection<Flow_Port> Outputs { get; } = new ObservableCollection<Flow_Port>();

        public Flow_Graph Graph { get; internal set; }

        private string Title_ = "";
        public string Title
        {
            get => Title_;
            set => Set(ref Title_, value);
        }

        public NodeCategory Category { get; set; }

        private string Background_Hex_ = "#FF00B7F4";
        public string Background_Hex
        {
            get => Background_Hex_;
            set => Set(ref Background_Hex_, value);
        }

        private string Foreground_Hex_ = "#FFFFFFFF";
        public string Foreground_Hex
        {
            get => Foreground_Hex_;
            set => Set(ref Foreground_Hex_, value);
        }

        private bool Is_Collapsed_ = true;
        /// <summary>Collapsed nodes hide their details (status counters, buttons, settings).</summary>
        public bool Is_Collapsed
        {
            get => Is_Collapsed_;
            set => Set(ref Is_Collapsed_, value);
        }

        private double X_;
        public double X
        {
            get => X_;
            set { if (Set(ref X_, value)) On_Position_Changed(); }
        }

        private double Y_;
        public double Y
        {
            get => Y_;
            set { if (Set(ref Y_, value)) On_Position_Changed(); }
        }

        partial void On_Position_Changed();

        protected Flow_Port Add_Input(string name)
        {
            var port = new Flow_Port(this, name, true);
            Inputs.Add(port);
            return port;
        }

        protected Flow_Port Add_Output(string name)
        {
            var port = new Flow_Port(this, name, false);
            Outputs.Add(port);
            return port;
        }

        /// <summary>Called on the engine thread whenever an input receives a waveform (or loses its connection).</summary>
        protected internal virtual void On_Input(Flow_Port input) { }

        /// <summary>Called when the node is removed from the graph (close windows, stop timers...).</summary>
        protected internal virtual void On_Removed() { }

        /// <summary>Sends a waveform out of an output to every connected input.</summary>
        protected void Publish(Flow_Port output, Node_Waveform_Model value)
        {
            if (Graph != null) Graph.Publish(output, value);
            else output.Value = value;
        }

        protected void Log(string message, int level) => Graph?.Log?.Invoke(message, level);

        /// <summary>Node-specific settings written to saved layouts (in addition to type, title, position, colors).</summary>
        public virtual void Save_State(IDictionary<string, string> state) { }

        //Helpers for Save_State / Node_Factory
        protected static string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        protected static string F(int value) => value.ToString(CultureInfo.InvariantCulture);

        public override string ToString() => Title;
    }
}
