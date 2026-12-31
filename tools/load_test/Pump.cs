using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace FairDivision.LoadTest
{
    /// <summary>Runs many SimPlayers on a few threads (each player always on the same one) and samples the concurrency.</summary>
    public sealed class Pump
    {
        private sealed class Actor
        {
            public SimPlayer Player;
            public readonly Queue<(Func<double, bool> When, Action Do)> Script = new Queue<(Func<double, bool>, Action)>();
        }

        private readonly List<Actor> actors = new List<Actor>();
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private volatile bool stop;
        public int PeakConnected, PeakInRooms, ServerReportedPeak;
        public string AbortReason;

        public double Now => watch.Elapsed.TotalSeconds;
        public IEnumerable<SimPlayer> Players => actors.Select(a => a.Player);

        public void Add(SimPlayer player, params (Func<double, bool> When, Action Do)[] script)
        {
            var a = new Actor { Player = player };
            foreach (var s in script) a.Script.Enqueue(s);
            actors.Add(a);
            Safety.CheckClients(actors.Count);
        }

        public void Keep(IEnumerable<SimPlayer> players)
        {
            var keep = new HashSet<SimPlayer>(players);
            actors.RemoveAll(a => !keep.Contains(a.Player));
        }

        /// <summary>Runs until finished() or the time limit; afterwards every remaining connection is released.</summary>
        public double Run(Func<bool> finished, double limitSeconds, Action<double> progress = null)
        {
            const int threads = 4;
            double begin = Now, nextProgress = begin + 10;
            var workers = Enumerable.Range(0, threads).Select(n => new Thread(() =>
            {
                Actor[] mine = actors.Where((_, i) => i % threads == n).ToArray();
                while (!stop)
                {
                    foreach (Actor a in mine)
                    {
                        while (a.Script.Count > 0 && a.Script.Peek().When(Now)) a.Script.Dequeue().Do();
                        a.Player.Step();
                    }
                    Thread.Sleep(5);
                }
            }) { IsBackground = true }).ToArray();
            foreach (Thread w in workers) w.Start();
            while (Now - begin < limitSeconds && !finished() && AbortReason == null)
            {
                Sample();
                if (Now > nextProgress) { nextProgress += 10; progress?.Invoke(Now - begin); }
                Thread.Sleep(50);
            }
            stop = true;
            foreach (Thread w in workers) w.Join();
            double duration = Now - begin;
            foreach (SimPlayer p in Players) p.Leave();
            for (int i = 0; i < 300 && Players.Any(p => p.Connected); i++)
            {
                foreach (SimPlayer p in Players) p.Client.Service();
                Thread.Sleep(10);
            }
            return duration;
        }

        public int StillConnected => Players.Count(p => p.Connected);

        private void Sample()
        {
            PeakConnected = Math.Max(PeakConnected, Players.Count(p => p.Client.IsConnected));
            PeakInRooms = Math.Max(PeakInRooms, Players.Count(p => p.Client.InRoom));
            foreach (SimPlayer p in Players)
            {
                ServerReportedPeak = Math.Max(ServerReportedPeak, p.Client.PlayersInRoomsCount + p.Client.PlayersOnMasterCount);
                if (p.Outcomes.Contains(MatchmakingFlow.Outcome.ServerFull)) AbortReason = "the service refused a client: concurrent user limit reached";
            }
        }
    }
}
