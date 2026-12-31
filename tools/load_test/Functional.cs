using System;
using System.Collections.Generic;
using System.Linq;
using Photon.Realtime;

namespace FairDivision.LoadTest
{
    /// <summary>
    /// Functional matchmaking cases on the real Photon service. Every case has its own AppVersion pool, so all cases run at the
    /// same time without meeting each other.
    /// </summary>
    public sealed class Functional
    {
        private readonly string appId;
        private readonly string stamp = Guid.NewGuid().ToString("N").Substring(0, 6);
        private readonly Pump pump = new Pump();
        private readonly List<(string Id, string Title, string Expected, List<SimPlayer> Players, Func<(bool Ok, string Observed)> Evaluate)> cases =
            new List<(string, string, string, List<SimPlayer>, Func<(bool, string)>)>();
        private int number;

        public Functional(string appId) { this.appId = appId; }

        private SimPlayer New(string pool, double search = 60, string user = null, bool gameVersion = false)
        {
            string name = "SYN_" + stamp + "_" + (++number);
            return new SimPlayer(name, "SYN_test", user ?? name, appId, Safety.PhotonVersion(pool + stamp), () => pump.Now) { SearchSeconds = search };
        }

        private static Func<double, bool> At(double t) => now => now >= t;

        private void Case(string id, string title, string expected, IEnumerable<SimPlayer> players, Func<(bool, string)> evaluate)
        {
            cases.Add((id, title, expected, players.ToList(), evaluate));
        }

        private static string Say(params SimPlayer[] p) => string.Join("; ", p.Select(x => x.Started ? "started as P" + x.Role : x.Outcomes.Count > 0 ? x.Outcomes.Last().ToString() : x.Flow == null ? "idle" : x.Flow.CurrentPhase.ToString()));

        public bool Run(string only)
        {
            Build();
            if (only != null)
            {
                cases.RemoveAll(c => c.Id != only);
                pump.Keep(cases.SelectMany(c => c.Players));
            }
            double limit = only == null ? 75 : only == "S" ? 13 : 45;
            pump.Run(() => pump.Now > limit, limit + 5);
            bool all = true;
            foreach (var c in cases)
            {
                (bool ok, string observed) = c.Evaluate();
                List<string> broken = Checks.Violations(c.Players.Where(p => !skipPairRule.Contains(p)).ToList());
                // A case where nothing happened proves nothing: everybody who entered must have reached the service.
                broken.AddRange(c.Players.Where(p => p.FlowsBegun > 0 && p.ConnectedAt < 0).Select(p => p.Name + ": never reached the master server"));
                if (broken.Count > 0) { ok = false; observed += " | " + string.Join(" | ", broken); }
                all &= ok;
                Console.WriteLine((ok ? "PASS " : "FAIL ") + c.Id + "  " + c.Title + "\n      expected: " + c.Expected + "\n      observed: " + observed);
                if (!ok || only != null) foreach (SimPlayer p in c.Players.Take(only != null ? 40 : 6)) Console.WriteLine("        " + p.Name + ": " + string.Join(" > ", p.PhaseLog) + " [" + p.Flow?.LastProblem + "]");
            }
            Console.WriteLine("clients " + pump.Players.Count() + ", peak connected " + pump.PeakConnected + ", still connected at the end " + pump.StillConnected
                + (pump.AbortReason != null ? ", ABORTED: " + pump.AbortReason : ""));
            return all && pump.AbortReason == null && pump.StillConnected == 0;
        }

        // Players whose partner disappears on purpose while the match starts: "exactly two started" cannot hold for them.
        private readonly HashSet<SimPlayer> skipPairRule = new HashSet<SimPlayer>();

        private void Build()
        {
            {
                SimPlayer a = New("A"), b = New("A");
                pump.Add(a, (At(1), a.Enter)); pump.Add(b, (At(3), b.Enter));
                Case("A", "two participants enter", "one match, both start once", new[] { a, b }, () => (a.Started && b.Started && Checks.Matches(new[] { a, b }) == 1, Say(a, b)));
            }
            {
                SimPlayer a = New("B", 300);
                bool waiting = false;
                pump.Add(a, (At(1), a.Enter), (At(71), () => waiting = a.Flow.IsActive && !a.Started && a.Outcomes.Count == 0));
                Case("B", "one participant waits 70 s", "keeps waiting, no start, no error, room open to others", new[] { a },
                    () => (waiting, "still waiting after 70 s: " + waiting + ", searched again " + a.Flow.SearchAgainCount + " times"));
            }
            {
                var all = new List<SimPlayer>(); var pairs = new List<SimPlayer[]>();
                for (int i = 0; i < 8; i++)
                {
                    var p = new[] { New("C" + i), New("C" + i) }; pairs.Add(p); all.AddRange(p);
                    foreach (var x in p) pump.Add(x, (At(2), x.Enter));
                }
                Case("C", "two participants enter at the same moment (8 separate pairs)", "8 matches", all,
                    () => (pairs.All(p => p[0].Started && p[1].Started), pairs.Count(p => p[0].Started && p[1].Started) + " matches; time to start: " + Checks.Distribution(all.Where(x => x.Started).Select(x => x.StartedAt - x.BeganAt)) + " s"));
            }
            {
                var all = Enumerable.Range(0, 20).Select(_ => New("D")).ToList();
                foreach (var x in all) pump.Add(x, (At(2), x.Enter));
                Case("D", "20 participants enter at the same moment", "10 separate matches", all,
                    () => (Checks.Matches(all) == 10 && all.All(x => x.Started), Checks.Matches(all) + " matches; time to start: " + Checks.Distribution(all.Where(x => x.Started).Select(x => x.StartedAt - x.BeganAt)) + " s"));
            }
            {
                var all = Enumerable.Range(0, 7).Select(_ => New("E", 50)).ToList();
                foreach (var x in all) pump.Add(x, (At(2), x.Enter));
                Case("E", "odd number (7) enters, time limit 50 s", "3 matches; the seventh times out without a start", all,
                    () => (Checks.Matches(all) == 3 && all.Count(x => x.Outcomes.Contains(MatchmakingFlow.Outcome.TimedOut)) == 1, Checks.Matches(all) + " matches, " + all.Count(x => x.Outcomes.Contains(MatchmakingFlow.Outcome.TimedOut)) + " timed out"));
            }
            {
                SimPlayer a = New("F"), b = New("F"), c = New("F");
                bool released = false;
                pump.Add(a, (At(1), a.Enter), (At(6), () => a.Flow.Cancel()), (At(8), () => released = !a.Connected));
                pump.Add(b, (At(9), b.Enter)); pump.Add(c, (At(12), c.Enter));
                Case("F", "a waiting participant cancels; two others enter later", "the cancelled one never starts and is disconnected; the others are matched", new[] { a, b, c },
                    () => (!a.Started && a.Outcomes.Single() == MatchmakingFlow.Outcome.Cancelled && released && b.Started && c.Started, Say(a, b, c) + ", connection released: " + released));
            }
            {
                SimPlayer a = New("G", 10), b = New("G");
                pump.Add(a, (At(1), a.Enter), (t => a.Outcomes.Count == 1 && t > a.EndedAt + 3, a.Enter)); pump.Add(b, (At(17), b.Enter));
                Case("G", "time limit reached, then search again", "first search ends as TimedOut, the second search is matched", new[] { a, b },
                    () => (a.Outcomes.Count == 1 && a.Outcomes[0] == MatchmakingFlow.Outcome.TimedOut && a.FlowsBegun == 2 && a.Started && b.Started, "first search " + a.Outcomes[0] + " after " + (a.EndedAt - a.BeganAt).ToString("0.0") + " s; then " + Say(a, b)));
            }
            {
                SimPlayer a = New("H"), b = New("H");
                Action many = () => { for (int i = 0; i < 5; i++) { a.Enter(); a.Flow.Begin(); } };
                pump.Add(a, (At(1), many), (At(1.05), many), (At(1.5), many)); pump.Add(b, (At(3), b.Enter));
                Case("H", "the entry button is pressed 15 times", "one search, one room, one start", new[] { a, b },
                    () => (a.FlowsBegun == 1 && a.Started && b.Started && a.StartCount == 1, a.FlowsBegun + " search started; " + Say(a, b)));
            }
            {
                SimPlayer a = New("I"), b = New("I"), c = New("I");
                pump.Add(a, (At(1), a.Enter), (At(5), a.Vanish)); // connection cut without a goodbye: the server notices after ~10 s
                pump.Add(b, (At(7), b.Enter)); pump.Add(c, (At(11), c.Enter));
                Case("I", "a waiting participant's connection dies; two others enter", "the others find each other", new[] { b, c },
                    () => (!a.Started && b.Started && c.Started, Say(b, c) + "; time to start " + (Math.Max(b.StartedAt, c.StartedAt) - c.BeganAt).ToString("0.0") + " s"));
            }
            {
                SimPlayer a = New("I2"), b = New("I2"), c = New("I2");
                foreach (var x in new[] { a, b }) skipPairRule.Add(x);
                pump.Add(a, (At(1), a.Enter));
                pump.Add(b, (At(5), b.Enter), (_ => b.Client.InRoom, b.Vanish)); // lost in the moment it joined
                pump.Add(c, (At(6), c.Enter));
                Case("I2", "the partner's connection dies while the match is being made", "no third player joins the started match; its remaining player is told that the partner left", new[] { a, b, c },
                    () => (a.Started ? a.PartnerLeft && !c.Started : a.Outcomes.Count == 0 && c.Outcomes.Count == 0, Say(a, b, c) + ", partner reported as left: " + a.PartnerLeft));
            }
            {
                SimPlayer a = New("J"), b = New("J"), c = New("J");
                pump.Add(a, (At(1), a.Enter)); pump.Add(b, (At(3), b.Enter), (t => b.Started && t > b.StartedAt + 3, b.Leave));
                pump.Add(c, (At(12), c.Enter));
                Case("J", "a player leaves after the start; a new participant enters", "the partner sees the departure; nobody replaces the player", new[] { a, b, c },
                    () => (a.Started && b.Started && a.PartnerLeft && !c.Started && a.MaxPlayersSeen == 2, Say(a, b, c) + ", partner reported as left: " + a.PartnerLeft));
            }
            {
                SimPlayer a = New("K", 60, "same"), b = New("K", 60, "same"), c = New("K");
                pump.Add(a, (At(1), a.Enter)); pump.Add(b, (At(3), b.Enter)); pump.Add(c, (At(25), c.Enter));
                Case("K", "one participant ID in two tabs; another participant enters 22 s later", "never matched with themselves; one of the two tabs is matched with the other participant", new[] { a, b, c },
                    () => (c.Started && a.Started != b.Started, Say(a, b, c)));
            }
            {
                // An older game build: fixed room names, no compatibility property, PUN's plain JoinOrCreateRoom.
                SimPlayer a = New("M"), old = New("M"), other = New("M"), foreign = New("M");
                pump.Add(a, (At(6), a.Enter));
                var client = old.Client; bool oldJoined = false, foreignMatched = false;
                pump.Add(old, (At(1), () => ConnectRaw(old, "M")), (_ => client.IsConnectedAndReady && client.Server == ServerConnection.MasterServer,
                    () => client.OpJoinOrCreateRoom(new EnterRoomParams { RoomName = "Room_1", RoomOptions = new RoomOptions { MaxPlayers = 2 } })), (_ => client.InRoom, () => oldJoined = true));
                pump.Add(foreign, (At(8), () => ConnectRaw(foreign, "M")), (_ => foreign.Client.IsConnectedAndReady && foreign.Client.Server == ServerConnection.MasterServer,
                    () => foreign.Client.OpJoinRandomRoom(new OpJoinRandomRoomParams { ExpectedCustomRoomProperties = new ExitGames.Client.Photon.Hashtable { { MatchmakingFlow.CompatibilityKey, "0" } } })),
                    (_ => foreign.Client.InRoom, () => foreignMatched = true));
                pump.Add(other, (At(30), other.Enter));
                Case("M", "an older build waits in Room_1; a build with another matchmaking version searches", "neither is ever in a room with the current build; two current clients are matched", new[] { a, other },
                    () => (oldJoined && !foreignMatched && old.MaxPlayersSeen == 1 && a.Started && other.Started, "old build alone in its room: " + (old.MaxPlayersSeen == 1) + "; other version matched: " + foreignMatched + "; " + Say(a, other)));
            }
            {
                SimPlayer a = New("N1"), b = New("N2");
                pump.Add(a, (At(1), a.Enter)); pump.Add(b, (At(3), b.Enter));
                Case("M2", "two different Photon AppVersions (test build and participants' build)", "never matched", new[] { a, b }, () => (!a.Started && !b.Started && a.Flow.SearchAgainCount > 0 && b.Flow.SearchAgainCount > 0, Say(a, b) + ", searched again " + a.Flow.SearchAgainCount + " and " + b.Flow.SearchAgainCount + " times"));
            }
            {
                // The end of every game: both players leave together. The second one leaves 0-120 ms after the first.
                var all = new List<SimPlayer>();
                for (int i = 0; i < 30; i++)
                {
                    SimPlayer a = New("S" + i), b = New("S" + i); all.Add(a); all.Add(b);
                    double leave = 10 + i * 0.05, apart = i * 0.004;
                    pump.Add(a, (At(1), a.Enter), (At(leave), a.Leave)); pump.Add(b, (At(3), b.Enter), (At(leave + apart), b.Leave));
                }
                Case("S", "both players of a match leave at the same moment (30 pairs)", "every match had started; no exception", all,
                    () => (all.All(p => p.Started), all.Count(p => p.Started) + " of 60 players started and left"));
            }
            {
                // The partner arrives around the waiting player's time limit: 24 pairs, arrival spread over the critical second.
                var all = new List<SimPlayer>(); var pairs = new List<SimPlayer[]>();
                for (int i = 0; i < 24; i++)
                {
                    var p = new[] { New("R" + i, 12), New("R" + i, 12) }; pairs.Add(p); all.AddRange(p);
                    double arrive = 11.1 + i * 0.07; // it needs about 1.2 s to get into the room
                    pump.Add(p[0], (At(1), p[0].Enter)); pump.Add(p[1], (At(arrive), p[1].Enter));
                }
                Case("R", "the partner arrives in the moment of the time limit (24 pairs, 70 ms apart)", "every pair either starts together or not at all", all,
                    () => (pairs.All(p => p[0].Started == p[1].Started) && pairs.Any(p => p[0].Started) && pairs.Any(p => !p[0].Started), pairs.Count(p => p[0].Started) + " pairs started, " + pairs.Count(p => !p[0].Started && !p[1].Started) + " did not, " + pairs.Count(p => p[0].Started != p[1].Started) + " one-sided"));
            }
        }

        private void ConnectRaw(SimPlayer p, string pool)
        {
            p.Client.AppId = appId;
            p.Client.AppVersion = Safety.PhotonVersion(pool + stamp);
            p.Client.AuthValues = new AuthenticationValues(p.Name);
            p.Client.NickName = p.Name;
            p.Client.ConnectToRegionMaster(Safety.Region);
        }
    }
}
