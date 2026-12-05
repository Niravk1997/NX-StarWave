using Axis_Scale_Config;
using Node_Model_Classes;
using NodeNetwork_Math;
using System.Collections.Generic;

namespace NodifyMath
{
    /// <summary>
    /// Source node: the waveform of an oscilloscope channel (1 to 4) or a remote channel (5 to 12).
    /// Every node of the same channel receives each acquisition.
    /// </summary>
    public sealed partial class Channel_Node : Flow_Node
    {
        public override string Type_Key => "Channel";

        public int Channel_Number { get; }
        public Flow_Port Output { get; }

        private string Data_Points_String_ = "0";
        public string Data_Points_String { get => Data_Points_String_; private set => Set(ref Data_Points_String_, value); }

        private string Total_Time_String_ = "0";
        public string Total_Time_String { get => Total_Time_String_; private set => Set(ref Total_Time_String_, value); }

        private string Start_Time_String_ = "0";
        public string Start_Time_String { get => Start_Time_String_; private set => Set(ref Start_Time_String_, value); }

        private string Stop_Time_String_ = "0";
        public string Stop_Time_String { get => Stop_Time_String_; private set => Set(ref Stop_Time_String_, value); }

        private readonly Axis_Config Axis_Config = new Axis_Config();

        public Channel_Node(int channel_Number, string title, string background_Hex, string foreground_Hex = "#FFFFFFFF")
        {
            Channel_Number = channel_Number;
            Title = title;
            Category = NodeCategory.Oscilloscope_Channels;
            Background_Hex = background_Hex;
            Foreground_Hex = foreground_Hex;
            Output = Add_Output("Output");
        }

        public Node_Waveform_Model Latest_Waveform { get; private set; }

        /// <summary>Engine thread: a new acquisition for this channel.</summary>
        internal void Receive(Node_Waveform_Model waveform)
        {
            Latest_Waveform = waveform;
            Data_Points_String = waveform.Data_points.ToString();
            Total_Time_String = Axis_Config.Value_SI_Prefix(waveform.Total_Time, 4) + "s";
            Start_Time_String = Axis_Config.Value_SI_Prefix(waveform.Start_Time, 4) + "s";
            Stop_Time_String = Axis_Config.Value_SI_Prefix(waveform.Stop_Time, 4) + "s";
            Publish(Output, waveform);
        }

        public override void Save_State(IDictionary<string, string> state)
        {
            state["Channel"] = F(Channel_Number);
        }
    }
}
