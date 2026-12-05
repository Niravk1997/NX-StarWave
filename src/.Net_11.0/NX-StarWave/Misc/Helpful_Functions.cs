namespace NX_StarWave.Misc
{
    public class Helpful_Functions
    {
        //converts a string into a number
        internal (bool, double) Text_Num(string text, bool allowNegative, bool isInteger)
        {
            if (isInteger == true)
            {
                bool isValid = int.TryParse(text, out int value);
                if (isValid == true)
                {
                    if (allowNegative == false)
                    {
                        if (value < 0)
                        {
                            return (false, 0);
                        }
                        else
                        {
                            return (true, value);
                        }
                    }
                    else
                    {
                        return (true, value);
                    }
                }
                else
                {
                    return (false, 0);
                }
            }
            else
            {
                bool isValid = double.TryParse(text, out double value);
                if (isValid == true)
                {
                    if (allowNegative == false)
                    {
                        if (value < 0)
                        {
                            return (false, 0);
                        }
                        else
                        {
                            return (true, value);
                        }
                    }
                    else
                    {
                        return (true, value);
                    }
                }
                else
                {
                    return (false, 0);
                }
            }
        }

        internal double[] Copy_Array(double[] Old_Array, int Length)
        {
            double[] New_Array = new double[Length];
            System.Array.Copy(Old_Array, New_Array, Length);
            return New_Array;
        }

        /// <summary>
        /// Sample times of a record stored as Start_Time / Stop_Time / Data_Points, where Stop_Time = Start_Time + N * dt
        /// (that is how the scope data is captured: Total_Time = NR_PT * XINCR). Linspace(Start, Stop, N) spaces the
        /// points (Stop - Start) / (N - 1) apart instead, which stretched every reloaded record by N / (N - 1) and made
        /// period/frequency read 0.2% off on a 500-point record.
        /// </summary>
        internal double[] Sample_Times(double Start_Time, double Stop_Time, int Length)
        {
            double[] Array = new double[Length];
            if (Length <= 0) return Array;
            double Step = (Stop_Time - Start_Time) / Length;
            for (int i = 0; i < Length; i++)
            {
                Array[i] = Start_Time + Step * i;
            }
            return Array;
        }

        internal double[] Linspace(double Start_Value, double Stop_Value, int Length)
        {
            double Step = (Stop_Value - Start_Value) / (Length - 1.00);
            double[] Array = new double[Length];
            for (int i = 0; i < Length; i++)
            {
                Array[i] = Start_Value + Step * i;
            }
            return Array;
        }
    }
}
