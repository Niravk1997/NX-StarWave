using Node_Model_Classes;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;

namespace NodifyMath
{
    /// <summary>A wire from an output to an input.</summary>
    public sealed partial class Flow_Connection : Observable_Object
    {
        public Flow_Connection(Flow_Port output, Flow_Port input)
        {
            Output = output;
            Input = input;
        }

        public Flow_Port Output { get; }
        public Flow_Port Input { get; }
    }

    /// <summary>
    /// The node network: nodes, connections and the data-flow engine.
    ///
    /// Structure (adding/removing nodes and wires) is changed on the UI thread. All waveform processing runs
    /// on one dedicated engine thread, in the order the work was posted, so node code never runs concurrently
    /// and needs no locks. Port target lists are copy-on-write, so the engine can follow wires while the UI
    /// edits them.
    /// </summary>
    public sealed class Flow_Graph : IDisposable
    {
        public ObservableCollection<Flow_Node> Nodes { get; } = new ObservableCollection<Flow_Node>();
        public ObservableCollection<Flow_Connection> Connections { get; } = new ObservableCollection<Flow_Connection>();

        /// <summary>Output log: (message, level) with 0 = info, 1 = error, 2 = warning, 3 = note.</summary>
        public Action<string, int> Log { get; set; }

        /// <summary>Recompute multi-input nodes when any input changes (otherwise: when all inputs have new data).</summary>
        public bool Update_When_Some_Inputs_Update { get; set; } = false;

        public double Max_Value_Allowed { get; set; } = 1E+9;
        public double Min_Value_Allowed { get; set; } = -1E+9;

        private readonly BlockingCollection<Action> Work = new BlockingCollection<Action>();
        private readonly Thread Engine_Thread;
        private readonly bool Synchronous;
        private int Unique_ID_Counter;
        private Channel_Node[] Channel_Nodes = Array.Empty<Channel_Node>();

        /// <param name="synchronous">Run work immediately on the calling thread (unit tests).</param>
        public Flow_Graph(bool synchronous = false)
        {
            Synchronous = synchronous;
            if (!synchronous)
            {
                Engine_Thread = new Thread(Engine_Loop) { IsBackground = true, Name = "NodifyMath engine" };
                Engine_Thread.Start();
            }
        }

        private void Engine_Loop()
        {
            foreach (var job in Work.GetConsumingEnumerable())
            {
                try { job(); }
                catch (Exception ex) { Log?.Invoke("Node engine: " + ex.Message, 1); }
            }
        }

        /// <summary>Queues work for the engine thread.</summary>
        public void Post(Action job)
        {
            if (Synchronous) { job(); return; }
            if (!Work.IsAddingCompleted) Work.Add(job);
        }

        /// <summary>Blocks until all queued work has run (used before saving and in tests).</summary>
        public void Wait_Until_Idle(int timeout_ms = 5000)
        {
            if (Synchronous) return;
            using var done = new ManualResetEventSlim();
            Post(() => done.Set());
            done.Wait(timeout_ms);
        }

        public int Next_Unique_ID()
        {
            int id = Interlocked.Increment(ref Unique_ID_Counter);
            if (id > 1_000_000_000) Interlocked.Exchange(ref Unique_ID_Counter, 0);
            return id;
        }

        //---------------------------------------------------------------- structure (UI thread)

        public void Add_Node(Flow_Node node)
        {
            node.Graph = this;
            Nodes.Add(node);
            if (node is Channel_Node) Channel_Nodes = Nodes.OfType<Channel_Node>().ToArray();
        }

        public void Remove_Node(Flow_Node node)
        {
            foreach (var port in node.Inputs.Concat(node.Outputs).ToArray()) Disconnect_Port(port);
            Nodes.Remove(node);
            if (node is Channel_Node) Channel_Nodes = Nodes.OfType<Channel_Node>().ToArray();
            node.On_Removed();
            node.Graph = null;
        }

        public void Clear()
        {
            foreach (var node in Nodes.ToArray()) Remove_Node(node);
        }

        /// <summary>One output and one input, on different nodes, without creating a loop.</summary>
        public bool Can_Connect(Flow_Port a, Flow_Port b)
        {
            if (a == null || b == null || a == b || a.Node == b.Node || a.Is_Input == b.Is_Input) return false;
            var output = a.Is_Input ? b : a;
            var input = a.Is_Input ? a : b;
            //A wire output -> input creates a loop if the output's node can already be reached from the input's node
            return !Reaches(input.Node, output.Node);
        }

        private bool Reaches(Flow_Node from, Flow_Node target)
        {
            var seen = new HashSet<Flow_Node>();
            var stack = new Stack<Flow_Node>();
            stack.Push(from);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n == target) return true;
                if (!seen.Add(n)) continue;
                foreach (var output in n.Outputs)
                    foreach (var t in output.Targets) stack.Push(t.Node);
            }
            return false;
        }

        public Flow_Connection Connect(Flow_Port a, Flow_Port b)
        {
            if (!Can_Connect(a, b)) return null;
            var output = a.Is_Input ? b : a;
            var input = a.Is_Input ? a : b;

            //An input takes one wire: replace the existing one
            var existing = Connections.FirstOrDefault(c => c.Input == input);
            if (existing != null) Disconnect(existing);

            var connection = new Flow_Connection(output, input);
            output.Targets = output.Targets.Append(input).ToArray();
            input.Source = output;
            output.Is_Connected = true;
            input.Is_Connected = true;
            Connections.Add(connection);

            //Like NodeNetwork: a new wire immediately delivers the output's current waveform
            Post(() =>
            {
                if (input.Source == output && output.Value != null)
                {
                    input.Value = output.Value;
                    Run_Node(input);
                }
            });
            return connection;
        }

        public void Disconnect(Flow_Connection connection)
        {
            if (connection == null || !Connections.Contains(connection)) return;
            var output = connection.Output;
            var input = connection.Input;
            output.Targets = output.Targets.Where(t => t != input).ToArray();
            if (input.Source == output) input.Source = null;
            output.Is_Connected = output.Targets.Length > 0;
            input.Is_Connected = false;
            Connections.Remove(connection);
            Post(() =>
            {
                if (input.Source == null)
                {
                    input.Value = null;
                    Run_Node(input);
                }
            });
        }

        public void Disconnect_Port(Flow_Port port)
        {
            foreach (var c in Connections.Where(c => c.Input == port || c.Output == port).ToArray()) Disconnect(c);
        }

        //---------------------------------------------------------------- data flow (engine thread)

        internal void Publish(Flow_Port output, Node_Waveform_Model value)
        {
            output.Value = value;
            foreach (var input in output.Targets)
            {
                input.Value = value;
                Run_Node(input);
            }
        }

        private void Run_Node(Flow_Port input)
        {
            try
            {
                input.Node.On_Input(input);
            }
            catch (Exception ex)
            {
                if (input.Node is Waveform_Node w) w.Status = Node_Status.Failed;
                Log?.Invoke(input.Node.Title + ": " + ex.Message, 1);
            }
        }

        /// <summary>Delivers an acquisition to every node of that channel (1 to 4 local, 5 to 12 remote).</summary>
        public void Push_Channel(int channel, Node_Waveform_Model waveform)
        {
            Post(() =>
            {
                foreach (var node in Channel_Nodes)
                {
                    if (node.Channel_Number == channel) node.Receive(waveform);
                }
            });
        }

        public void Dispose()
        {
            Work.CompleteAdding();
        }
    }
}
