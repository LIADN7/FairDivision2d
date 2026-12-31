using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace FairDivision.LoadTest
{
    public static class Program
    {
        private const string Usage = @"Fair Division 2D load test (test pools only; at most 200 clients)
  loadtest check                                    offline checks of the safety rules
  loadtest functional [--case ID]                   functional matchmaking cases on the real Photon service (about 80 s)
  loadtest trace [--pool game] [--seconds N]        one client with its connection states (diagnosis, or a partner for one real client)
  loadtest identities --state DIR --count N         creates anonymous test players in the UGS 'development' environment
  loadtest stage --clients N [--arrival gradual|burst|waves] [--round-seconds S] [--save] [--pool game] --state DIR
  loadtest readback --state DIR --run NAME          downloads the records of one stage and compares them with what was sent";

        public static async Task<int> Main(string[] args)
        {
            var o = new Dictionary<string, string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--")) { Console.WriteLine(Usage); return 2; }
                string name = args[i].Substring(2);
                o[name] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            }
            string Get(string name, string fallback) => o.TryGetValue(name, out string v) ? v : fallback;
            try
            {
                switch (args.Length > 0 ? args[0] : "")
                {
                    case "check": return SelfCheck.Run() ? 0 : 1;
                    case "functional": return SelfCheck.Run() && new Functional(Safety.PhotonAppId()).Run(Get("case", null)) ? 0 : 1;
                    case "trace": return Trace(Get("pool", "trace"), int.Parse(Get("seconds", "15")));
                    case "identities": return await Ugs.CreateIdentities(Safety.StateDirectory(Get("state", null)), int.Parse(Get("count", "2"))) ? 0 : 1;
                    case "stage": return SelfCheck.Run() && await Stage.Run(Safety.StateDirectory(Get("state", null)), int.Parse(Get("clients", "2")), Get("arrival", "gradual"),
                        double.Parse(Get("round-seconds", "6"), System.Globalization.CultureInfo.InvariantCulture), Get("save", "") == "true", Get("pool", "")) ? 0 : 1;
                    case "readback": return await Stage.ReadBack(Safety.StateDirectory(Get("state", null)), Get("run", "")) ? 0 : 1;
                    default: Console.WriteLine(Usage); return 2;
                }
            }
            catch (InvalidOperationException e) { Console.WriteLine("STOPPED: " + e.Message); return 2; }
        }

        private static int Trace(string pool, int seconds)
        {
            var pump = new Pump();
            var p = new SimPlayer("SYN_trace", "SYN_test", "SYN_trace", Safety.PhotonAppId(), Safety.PhotonVersion(pool), () => pump.Now);
            p.Client.StateChanged += (a, b) => Console.WriteLine($"{pump.Now:0.00} {a} -> {b}");
            p.Client.LoadBalancingPeer.DebugOut = ExitGames.Client.Photon.DebugLevel.INFO;
            p.Client.Log = m => Console.WriteLine($"{pump.Now:0.00}   {m.Replace(Safety.PhotonAppId(), "<app id>")}");
            pump.Add(p, (_ => true, p.Enter));
            pump.Run(() => p.PartnerLeft, seconds);
            Console.WriteLine("phases: " + string.Join(" > ", p.PhaseLog) + "; last problem: " + p.Flow.LastProblem + "; disconnect cause: " + p.Client.DisconnectedCause + "; partner left: " + p.PartnerLeft + "; error: " + p.Error);
            return p.ConnectedAt >= 0 ? 0 : 1;
        }
    }

    /// <summary>Offline checks, run before every live command.</summary>
    public static class SelfCheck
    {
        public static bool Run()
        {
            bool ok = true;
            void Expect(bool condition, string what) { if (!condition) { ok = false; Console.WriteLine("SAFETY CHECK FAILED: " + what); } }
            bool Refused(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
            Expect(Safety.PhotonVersion("") == "uxload_2.42" && Safety.PhotonVersion("game") == "uxtest_2.42", "test AppVersions");
            Expect(Safety.PhotonVersion("x") != "_2.42" && Refused(() => Safety.PhotonVersion("a b")), "AppVersion rules");
            Expect(Refused(() => Safety.CheckClients(201)) && Refused(() => Safety.CheckClients(0)) && !Refused(() => Safety.CheckClients(200)), "client limit");
            Expect(Refused(() => Safety.StateDirectory(Safety.RepositoryRoot())), "state folder inside the repository");
            Expect(Safety.UgsEnvironment == "development", "UGS environment");
            string a = MatchmakingFlow.PrivateUserId("S1", "U1");
            Expect(a.Length == 32 && a == MatchmakingFlow.PrivateUserId("S1", "U1") && a != MatchmakingFlow.PrivateUserId("S1", "U2")
                && MatchmakingFlow.PrivateUserId("S", "1U") != MatchmakingFlow.PrivateUserId("S1", "U") && !a.Contains("U1"), "private Photon user ID");
            Console.WriteLine("safety checks: " + (ok ? "passed" : "FAILED"));
            return ok;
        }
    }
}
