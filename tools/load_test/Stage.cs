using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace FairDivision.LoadTest
{
    /// <summary>One load stage: N lightweight participants enter, are matched, play six simulated rounds together and save.</summary>
    public static class Stage
    {
        private sealed class Sent { public string PlayerId { get; set; } public string RunId { get; set; } public int Role { get; set; } public bool Completed { get; set; } public Dictionary<string, string> Records { get; set; } }

        public static async Task<bool> Run(string state, int clients, string arrival, double roundSeconds, bool save, string pool)
        {
            Safety.CheckClients(clients);
            List<Ugs.Identity> identities = save ? Ugs.Load(state) : null;
            if (save && (identities.Count < clients || identities.Take(clients).Any(i => i.Expires < DateTime.UtcNow.AddMinutes(8))))
            {
                throw new InvalidOperationException("create or renew the test identities first (loadtest identities)");
            }
            string run = DateTime.Now.ToString("HHmmss") + "_" + clients + "_" + arrival, appId = Safety.PhotonAppId(), version = Safety.PhotonVersion(pool);
            var pump = new Pump();
            var random = new Random(clients);
            const double begin = 1;
            for (int i = 0; i < clients; i++)
            {
                double enterAt = begin + (arrival == "burst" ? random.NextDouble() * 0.2 : arrival == "waves" ? 6 * (i * 4 / clients) + random.NextDouble() * 0.5 : arrival == "gradual" ? 20.0 * i / clients
                    : throw new InvalidOperationException("unknown arrival " + arrival));
                var p = new SimPlayer("SYN_" + run + "_" + i, "SYNLOAD_test", "SYNLOAD_" + run + "_" + i, appId, version, () => pump.Now) { Rounds = 6, RoundSeconds = roundSeconds };
                if (save)
                {
                    Ugs.Identity id = identities[i];
                    p.Save = (_, key, record) => Task.Run(() => Ugs.Write(id, key, record));
                }
                pump.Add(p, (t => t >= enterAt, p.Enter));
            }
            SimPlayer[] all = pump.Players.ToArray();
            TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
            long peakMemory = 0;
            double duration = pump.Run(() => all.All(p => p.Completed || p.Outcomes.Count > 0 || p.PartnerLeft || (p.DoneAt > 0)), 60 + 6 * roundSeconds + 60, t =>
            {
                peakMemory = Math.Max(peakMemory, Process.GetCurrentProcess().WorkingSet64);
                Console.WriteLine($"  {t:0} s ({DateTime.UtcNow:HH:mm:ss} UTC): connected {all.Count(p => p.Client.IsConnected)}, started {all.Count(p => p.Started)}, completed {all.Count(p => p.Completed)}");
            });
            cpu = Process.GetCurrentProcess().TotalProcessorTime - cpu;

            List<string> violations = Checks.Violations(all);
            int matches = Checks.Matches(all), completed = all.Count(p => p.Completed), expectedRecords = save ? completed * 7 : 0;
            int accepted = all.Sum(p => p.Saves.Count(s => s.IsCompletedSuccessfully && s.Result));
            var report = new Dictionary<string, object>
            {
                { "run", run }, { "arrival", arrival }, { "requested clients", clients }, { "connected clients (reached the master server)", all.Count(p => p.ConnectedAt >= 0) },
                { "peak simultaneous connections", pump.PeakConnected }, { "peak in rooms", pump.PeakInRooms }, { "peak reported by the Photon server", pump.ServerReportedPeak },
                { "matches", matches }, { "expected matches", clients / 2 }, { "unmatched", all.Count(p => !p.Started) }, { "completed players", completed },
                { "connect seconds", Checks.Distribution(all.Where(p => p.ConnectedAt >= 0).Select(p => p.ConnectedAt - p.BeganAt)) },
                { "entry to match seconds", Checks.Distribution(all.Where(p => p.Started).Select(p => p.StartedAt - p.BeganAt)) },
                { "searches / search-again / reconnects", all.Sum(p => p.Flow.Searches) + " / " + all.Sum(p => p.Flow.SearchAgainCount) + " / " + all.Sum(p => p.Flow.Reconnects) },
                { "problems during matchmaking", all.Where(p => p.Flow.LastProblem != "").GroupBy(p => p.Flow.LastProblem).ToDictionary(g => g.Key, g => g.Count()) },
                { "disconnects during matches", all.Sum(p => p.DisconnectsInMatch) }, { "messages received", all.Sum(p => (long)p.Messages) },
                { "round-trip ms", Checks.Distribution(all.Select(p => (double)p.Client.LoadBalancingPeer.RoundTripTime)) },
                { "rule violations", violations },
                { "records expected / accepted by Cloud Save", expectedRecords + " / " + accepted }, { "write requests / retries / 429", Ugs.WriteRequests + " / " + Ugs.Retries + " / " + Ugs.RateLimited },
                { "write answers", new Dictionary<string, int>(Ugs.Answers) }, { "write seconds", Checks.Distribution(Ugs.WriteSeconds) }, { "bytes written", Ugs.BytesWritten },
                { "connections left open", pump.StillConnected }, { "duration s", Math.Round(duration, 1) },
                { "tool CPU s / peak memory MB", Math.Round(cpu.TotalSeconds, 1) + " / " + peakMemory / 1048576 }, { "aborted", pump.AbortReason ?? "no" }
            };
            string text = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            Console.WriteLine(text);
            string folder = Path.Combine(state, run);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.json"), text);
            File.WriteAllLines(Path.Combine(folder, "phases.txt"), all.Select(p => p.Name + ": " + string.Join(" > ", p.PhaseLog) + (p.Flow.LastProblem != "" ? " [" + p.Flow.LastProblem + "]" : "")));
            if (save)
            {
                File.WriteAllText(Path.Combine(folder, "sent.json"), JsonSerializer.Serialize(all.Select((p, i) => new Sent { PlayerId = identities[i].PlayerId, RunId = p.RunId, Role = p.Role, Completed = p.Completed,
                    Records = p.Records.ToDictionary(r => r.Key, r => JsonSerializer.Serialize(r.Value)) })));
            }
            bool passed = violations.Count == 0 && matches == clients / 2 && completed == clients / 2 * 2 && accepted == expectedRecords && pump.StillConnected == 0 && pump.AbortReason == null
                && all.Sum(p => p.DisconnectsInMatch) == 0;
            Console.WriteLine((passed ? "STAGE PASSED" : "STAGE FAILED") + "  " + run);
            await Task.CompletedTask;
            return passed;
        }

        /// <summary>Reads what Cloud Save really holds and compares every record with what was sent.</summary>
        public static async Task<bool> ReadBack(string state, string run)
        {
            string folder = Path.Combine(state, run);
            var sent = JsonSerializer.Deserialize<List<Sent>>(File.ReadAllText(Path.Combine(folder, "sent.json")));
            Dictionary<string, Ugs.Identity> ids = Ugs.Load(state).ToDictionary(i => i.PlayerId);
            string raw = Path.Combine(folder, "raw");
            Directory.CreateDirectory(raw);
            int rounds = 0, finals = 0, missing = 0, different = 0, unexpected = 0;
            var gate = new System.Threading.SemaphoreSlim(16);
            await Task.WhenAll(sent.Where(s => s.RunId != "").Select(async s =>
            {
                await gate.WaitAsync();
                try
                {
                    Ugs.Identity id = ids[s.PlayerId];
                    string[] stored = (await Ugs.Read(id, "keys")).Select(k => (string)k["key"]).Where(k => k.Contains(s.RunId)).ToArray();
                    List<JsonNode> items = stored.Length == 0 ? new List<JsonNode>() : await Ugs.Read(id, "items", stored);
                    foreach (JsonNode item in items)
                    {
                        string key = (string)item["key"];
                        if (!s.Records.TryGetValue(key, out string expected)) System.Threading.Interlocked.Increment(ref unexpected);
                        else if (!JsonNode.DeepEquals(JsonNode.Parse(expected), item["value"])) System.Threading.Interlocked.Increment(ref different);
                        if (key.StartsWith("PlayerData_")) System.Threading.Interlocked.Increment(ref finals); else System.Threading.Interlocked.Increment(ref rounds);
                    }
                    System.Threading.Interlocked.Add(ref missing, s.Records.Keys.Except(items.Select(i => (string)i["key"])).Count());
                    File.WriteAllText(Path.Combine(raw, s.PlayerId + ".json"), new JsonObject { ["results"] = new JsonArray(items.Select(i => i.DeepClone()).ToArray()) }.ToJsonString());
                }
                finally { gate.Release(); }
            }));
            int completed = sent.Count(s => s.Completed);
            bool ok = rounds == completed * 6 && finals == completed && missing == 0 && different == 0 && unexpected == 0;
            Console.WriteLine($"{(ok ? "RECONCILED" : "NOT RECONCILED")} {run}: completed players {completed}; round records {rounds} (expected {completed * 6}); final records {finals} (expected {completed}); missing {missing}; different content {different}; unexpected {unexpected}; read requests {Ugs.ReadRequests}");
            return ok;
        }
    }
}
