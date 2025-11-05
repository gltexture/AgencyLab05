using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Agency05
{
    enum ModuleState { NotStarted, Ready, Running, Finished }

    class Module
    {
        public int Id { get; }
        public double Workload { get; }
        public List<int> Succ { get; } = new List<int>();
        public List<int> Pred { get; } = new List<int>();
        public ModuleState State { get; set; } = ModuleState.NotStarted;
        public double Remaining => Workload;

        public Module(int id, double workload)
        {
            this.Id = id;
            this.Workload = workload;
        }
    }

    class Agent
    {
        public int Id { get; }
        public HashSet<int> AssignedModules { get; } = new HashSet<int>();
        public Queue<int> Queue = new Queue<int>();
        public bool IsBusy { get; set; } = false;

        public double BusyTime { get; set; } = 0.0;

        public Agent(int id)
        {
            this.Id = id;
        }
    }

    enum EventType { LPFinish }

    class Event : IComparable<Event>
    {
        public double Time { get; }
        public EventType Type { get; }
        public int ModuleId { get; }
        public int AgentId { get; }

        public Event(double time, EventType type, int moduleId, int agentId)
        {
            this.Time = time;
            this.Type = type;
            this.ModuleId = moduleId;
            this.AgentId = agentId;
        }

        public int CompareTo(Event? other)
        {
            if (other == null)
            {
                return 1;
            }
            int c = this.Time.CompareTo(other.Time);
            if (c != 0)
            {
                return c;
            }
            c = this.Type.CompareTo(other.Type);
            if (c != 0)
            {
                return c;
            }
            c = this.ModuleId.CompareTo(other.ModuleId);
            if (c != 0)
            {
                return c;
            }
            return this.AgentId.CompareTo(other.AgentId);
        }
    }

    class Simulator
    {
        public double FailureProb = 0.05;
        public double TransferTime = 0.0;
        public Random Rnd;

        public Dictionary<int, Module> Modules = new Dictionary<int, Module>();
        public Dictionary<int, Agent> Agents = new Dictionary<int, Agent>();
        public HashSet<(int, int)> MacEdges = new HashSet<(int, int)>(); // GRAPH

        public Dictionary<int, int?> Mapping = new Dictionary<int, int?>();

        private SortedSet<Event> eventQueue = new SortedSet<Event>();

        public double T = 0.0;

        public double Makespan = 0.0;

        public Simulator(int seed = 123)
        {
            this.Rnd = new Random(seed);
        }

        public void AddModule(int id, double workload)
        {
            this.Modules[id] = new Module(id, workload);
            this.Mapping[id] = null;
        }

        public void AddEdgeModule(int from, int to)
        {
            this.Modules[from].Succ.Add(to);
            this.Modules[to].Pred.Add(from);
        }

        public void AddAgent(int id)
        {
            this.Agents[id] = new Agent(id);
        }

        public void AddMacEdge(int a, int b)
        {
            int x = Math.Min(a, b), y = Math.Max(a, b);
            this.MacEdges.Add((x, y));
        }

        public bool MacConnected(int a, int b)
        {
            int x = Math.Min(a, b), y = Math.Max(a, b);
            return this.MacEdges.Contains((x, y)) || a == b;
        }

        public List<int> GetInitialModules()
        {
            return this.Modules.Values.Where(m => m.Pred.Count == 0).Select(m => m.Id).ToList();
        }

        public List<int> GetReadyModules()
        {
            return this.Modules.Values.Where(m =>
                m.State == ModuleState.NotStarted &&
                m.Pred.All(id => this.Modules[id].State == ModuleState.Finished)
            ).Select(m => m.Id).ToList();
        }

        public void InitialDistribution()
        {
            var moduleList = this.Modules.Values.OrderByDescending(m => m.Workload).ToList();
            var loadPerAgent = this.Agents.ToDictionary(a => a.Key, a => 0.0);
            foreach (var m in moduleList)
            {
                int bestAgent = loadPerAgent.OrderBy(kv => kv.Value).First().Key;
                this.Mapping[m.Id] = bestAgent;
                this.Agents[bestAgent].AssignedModules.Add(m.Id);
                loadPerAgent[bestAgent] += m.Workload;
            }
        }

        public double AgentAvailableAt(int agentId)
        {
            return 0.0;
        }

        public void Redistribute()
        {
            var pending = this.Modules.Values.Where(m => m.State == ModuleState.NotStarted || m.State == ModuleState.Ready).ToList();
            if (!pending.Any())
            {
                return;
            }

            var agentLoad = this.Agents.ToDictionary(a => a.Key, a =>
            {
                double s = 0.0;
                foreach (var mid in a.Value.AssignedModules)
                {
                    if (Modules[mid].State != ModuleState.Finished)
                    {
                        s += Modules[mid].Workload;
                    }
                }
                return s;
            });

            foreach (var a in Agents.Values)
            {
                a.AssignedModules.Clear();
            }

            foreach (var m in pending.OrderByDescending(m => m.Workload))
            {
                int bestAgent = agentLoad.OrderBy(kv => kv.Value).First().Key;
                this.Agents[bestAgent].AssignedModules.Add(m.Id);
                agentLoad[bestAgent] += m.Workload;
                this.Mapping[m.Id] = bestAgent;
            }

            foreach (var m in pending)
            {
                if (m.State == ModuleState.NotStarted && m.Pred.All(p => this.Modules[p].State == ModuleState.Finished))
                {
                    m.State = ModuleState.Ready;
                }
            }
        }

        public double RunSimulation(bool verbose = true)
        {
            T = 0.0;
            this.eventQueue.Clear();
            foreach (var m in this.Modules.Values)
            {
                m.State = ModuleState.NotStarted;
            }
            foreach (var a in Agents.Values)
            {
                a.IsBusy = false;
                a.AssignedModules.Clear();
                a.Queue.Clear();
                a.BusyTime = 0.0;
            }

            this.InitialDistribution();
            if (verbose)
            {
                Console.WriteLine("Initial mapping (module -> agent):");
                foreach (var kv in this.Mapping.OrderBy(kv => kv.Key))
                {
                    Console.WriteLine($"  module {kv.Key} -> agent {kv.Value}");
                }
            }

            var initial = this.GetInitialModules();
            foreach (var id in initial)
            {
                this.Modules[id].State = ModuleState.Ready;
            }

            this.ScheduleReadyModulesAtCurrentTime();

            while (this.eventQueue.Count > 0)
            {
                var ev = this.eventQueue.Min;
                this.eventQueue.Remove(ev);
                T = ev.Time;

                if (ev.Type == EventType.LPFinish)
                {
                    int mid = ev.ModuleId;
                    int ag = ev.AgentId;
                    if (this.Modules[mid].State == ModuleState.Finished)
                    {
                        continue;
                    }
                    this.Modules[mid].State = ModuleState.Finished;
                    this.Agents[ag].IsBusy = false;
                    this.Agents[ag].BusyTime += this.Modules[mid].Workload;

                    if (verbose)
                    {
                        Console.WriteLine($"t={T:F3}: Module {mid} finished on agent {ag}");
                    }

                    var succs = this.Modules[mid].Succ;
                    foreach (var s in succs)
                    {
                        if (this.Modules[s].State == ModuleState.NotStarted && this.Modules[s].Pred.All(p => this.Modules[p].State == ModuleState.Finished))
                        {
                            this.Modules[s].State = ModuleState.Ready;
                        }
                    }

                    List<Event> sameTime = new List<Event>();
                    while (this.eventQueue.Count > 0)
                    {
                        var next = this.eventQueue.Min;
                        if (Math.Abs(next.Time - T) < 1e-9 && next.Type == EventType.LPFinish)
                        {
                            sameTime.Add(next);
                            this.eventQueue.Remove(next);
                            int mid2 = next.ModuleId;
                            int ag2 = next.AgentId;
                            if (this.Modules[mid2].State != ModuleState.Finished)
                            {
                                this.Modules[mid2].State = ModuleState.Finished;
                                this.Agents[ag2].IsBusy = false;
                                this.Agents[ag2].BusyTime += this.Modules[mid2].Workload;
                                if (verbose) Console.WriteLine($"t={T:F3}: Module {mid2} finished on agent {ag2}");
                                foreach (var s in this.Modules[mid2].Succ)
                                {
                                    if (this.Modules[s].State == ModuleState.NotStarted && this.Modules[s].Pred.All(p => this.Modules[p].State == ModuleState.Finished))
                                    {
                                        this.Modules[s].State = ModuleState.Ready;
                                    }
                                }
                            }
                        }
                        else break;
                    }

                    this.Redistribute();
                    if (verbose)
                    {
                        Console.WriteLine($"t={T:F3}: After redistribution mapping:");
                        foreach (var kv in this.Mapping.OrderBy(kv => kv.Key))
                        {
                            Console.WriteLine($"  module {kv.Key} -> agent {kv.Value}");
                        }
                    }

                    this.ScheduleReadyModulesAtCurrentTime();
                }
            }

            this.Makespan = T;
            if (verbose)
            {
                Console.WriteLine($"Simulation finished. Makespan = {this.Makespan:F3} s");
            }
            return this.Makespan;
        }

        private void ScheduleReadyModulesAtCurrentTime()
        {
            var ready = this.Modules.Values.Where(m => m.State == ModuleState.Ready).ToList();
            foreach (var m in ready.OrderByDescending(m => m.Workload))
            {
                int? ag = this.Mapping[m.Id];
                if (ag == null)
                {
                    continue;
                }
                var agent = this.Agents[ag.Value];
                if (!agent.IsBusy)
                {
                    this.StartModuleOnAgent(m.Id, agent.Id, T);
                }
            }
        }

        private void StartModuleOnAgent(int mid, int ag, double startTime)
        {
            this.Modules[mid].State = ModuleState.Running;
            this.Agents[ag].IsBusy = true;
            double execTime = this.Modules[mid].Workload;
            double r = this.Rnd.NextDouble();
            if (r < this.FailureProb)
            {
                double failAfter = this.Rnd.NextDouble() * execTime;
                double failTime = startTime + failAfter;

                this.Agents[ag].IsBusy = false;
                this.Modules[mid].State = ModuleState.NotStarted;
                if (this.Mapping[mid] != null)
                {
                    // ...........
                }

                if (true)
                {
                    if (true)
                    {
                        Console.WriteLine($"t={startTime + failAfter:F3}: FAIL on agent {ag}; module {mid}");
                    }
                    this.Redistribute();
                    this.ScheduleReadyModulesAtCurrentTime();
                }
            }
            else
            {
                // FIN
                double finishTime = startTime + execTime;
                var ev = new Event(finishTime, EventType.LPFinish, mid, ag);
                this.eventQueue.Add(ev);
                if (true)
                {
                    Console.WriteLine($"t={startTime:F3}: Start module {mid} on agent {ag}, fin at {finishTime:F3}");
                }
            }
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            // ТEST
            Test1();
            Console.WriteLine("\n========================================\n");
            Test2();
            Console.WriteLine("\n========================================\n");
            Test3();
        }

        // 4 mod, 2 ag (con)
        static void Test1()
        {
            Console.WriteLine("Test 1");
            var sim = new Simulator(seed: 42);
            sim.FailureProb = 0.05;
            sim.TransferTime = 0.0;

            sim.AddModule(1, 1.0);
            sim.AddModule(2, 2.0);
            sim.AddModule(3, 1.5);
            sim.AddModule(4, 2.5);
            // edges: 1->2->3->4
            sim.AddEdgeModule(1, 2);
            sim.AddEdgeModule(2, 3);
            sim.AddEdgeModule(3, 4);

            sim.AddAgent(1);
            sim.AddAgent(2);
            sim.AddMacEdge(1, 2);

            double makespan = sim.RunSimulation(verbose: true);
            Console.WriteLine($"Test1 makespan = {makespan:F3}");
        }

        // 3 ag
        static void Test2()
        {
            Console.WriteLine("Test 2");
            var sim = new Simulator(seed: 123);
            sim.FailureProb = 0.05;

            // 1 -> {2,3} -> 4
            sim.AddModule(1, 0.5);
            sim.AddModule(2, 3.0);
            sim.AddModule(3, 2.5);
            sim.AddModule(4, 1.0);
            sim.AddEdgeModule(1, 2);
            sim.AddEdgeModule(1, 3);
            sim.AddEdgeModule(2, 4);
            sim.AddEdgeModule(3, 4);

            sim.AddAgent(1);
            sim.AddAgent(2);
            sim.AddAgent(3);
            sim.AddMacEdge(1, 2);
            sim.AddMacEdge(2, 3);

            double makespan = sim.RunSimulation(verbose: true);
            Console.WriteLine($"Test2 makespan = {makespan:F3}");
        }

        // 4 ag
        static void Test3()
        {
            Console.WriteLine("Test 3");
            var sim = new Simulator(seed: 7);
            sim.FailureProb = 0.05;

            sim.AddModule(1, 0.8);
            sim.AddModule(2, 1.2);
            sim.AddModule(3, 2.5);
            sim.AddModule(4, 1.0);
            sim.AddModule(5, 3.0);
            sim.AddModule(6, 0.7);
            sim.AddModule(7, 2.2);

            sim.AddEdgeModule(1, 2);
            sim.AddEdgeModule(1, 3);
            sim.AddEdgeModule(2, 4);
            sim.AddEdgeModule(3, 5);
            sim.AddEdgeModule(4, 6);
            sim.AddEdgeModule(5, 6);
            sim.AddEdgeModule(6, 7);

            // ag
            for (int i = 1; i <= 4; i++)
            {
                sim.AddAgent(i);
            }
            for (int i = 1; i <= 4; i++)
            {
                for (int j = i + 1; j <= 4; j++)
                {
                    sim.AddMacEdge(i, j);
                }
            }

            double makespan = sim.RunSimulation(verbose: true);
            Console.WriteLine($"Test3 makespan = {makespan:F3}");
        }
    }
}
