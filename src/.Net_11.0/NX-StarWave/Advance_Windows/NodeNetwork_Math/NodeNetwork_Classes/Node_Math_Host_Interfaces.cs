namespace NodeNetwork_Math
{
    /// <summary>A window that can receive custom math expression nodes from the Create Custom Math Expression window.</summary>
    public interface ICustom_Math_Expression_Node_Host
    {
        void Add_Custom_Math_Expression_Node_depending_on_Total_Inputs(Create_Custom_Math_Expression_Node.Custom_Math_Expression_Node_Data Custom_Math_Expression_Node);
    }

    /// <summary>Remote channel (5 to 12) settings edited by the Remote Channels Setup window.</summary>
    public interface IRemote_Channels_Host
    {
        bool Get_Remote_Channels_Data { get; set; }
        string Remote_Channels_FileName { get; }
        string Remote_CH_5_Name { get; set; }
        bool Remote_CH_5_Enable { get; set; }
        string Remote_CH_5_Color { get; set; }
        string Remote_CH_5_GetCounter_URL { get; set; }
        string Remote_CH_5_GetWaveform_URL { get; set; }
        string Remote_CH_6_Name { get; set; }
        bool Remote_CH_6_Enable { get; set; }
        string Remote_CH_6_Color { get; set; }
        string Remote_CH_6_GetCounter_URL { get; set; }
        string Remote_CH_6_GetWaveform_URL { get; set; }
        string Remote_CH_7_Name { get; set; }
        bool Remote_CH_7_Enable { get; set; }
        string Remote_CH_7_Color { get; set; }
        string Remote_CH_7_GetCounter_URL { get; set; }
        string Remote_CH_7_GetWaveform_URL { get; set; }
        string Remote_CH_8_Name { get; set; }
        bool Remote_CH_8_Enable { get; set; }
        string Remote_CH_8_Color { get; set; }
        string Remote_CH_8_GetCounter_URL { get; set; }
        string Remote_CH_8_GetWaveform_URL { get; set; }
        string Remote_CH_9_Name { get; set; }
        bool Remote_CH_9_Enable { get; set; }
        string Remote_CH_9_Color { get; set; }
        string Remote_CH_9_GetCounter_URL { get; set; }
        string Remote_CH_9_GetWaveform_URL { get; set; }
        string Remote_CH_10_Name { get; set; }
        bool Remote_CH_10_Enable { get; set; }
        string Remote_CH_10_Color { get; set; }
        string Remote_CH_10_GetCounter_URL { get; set; }
        string Remote_CH_10_GetWaveform_URL { get; set; }
        string Remote_CH_11_Name { get; set; }
        bool Remote_CH_11_Enable { get; set; }
        string Remote_CH_11_Color { get; set; }
        string Remote_CH_11_GetCounter_URL { get; set; }
        string Remote_CH_11_GetWaveform_URL { get; set; }
        string Remote_CH_12_Name { get; set; }
        bool Remote_CH_12_Enable { get; set; }
        string Remote_CH_12_Color { get; set; }
        string Remote_CH_12_GetCounter_URL { get; set; }
        string Remote_CH_12_GetWaveform_URL { get; set; }
    }
}
