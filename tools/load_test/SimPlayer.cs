using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ExitGames.Client.Photon;
using Photon.Realtime;

namespace FairDivision.LoadTest
{
    /// <summary>
    /// One lightweight participant. Connection and matchmaking are the game's own MatchmakingFlow on a real Photon client; the
    /// rounds are simulated messages (sizes and counts of the game's RPCs), and the records have the game's schema and size.
    /// It does not run the Unity game: no scenes, no drawing, no rules. Those are covered by the real game clients.
    /// All members are used by one pump thread; only the save tasks run elsewhere.
    /// </summary>
    public sealed class SimPlayer
    {
        private const byte Hello = 101, Traffic = 102, RoundDone = 103, Payment = 104, Leaving = 105;
        public const string RunKey = "ccRunId"; // same purpose as ExperimentRun's room property

        public readonly string Name;
        public readonly string SurveyId;
        public readonly string UserId;
        public readonly PhotonClient Client = new PhotonClient();
        public MatchmakingFlow Flow { get; private set; }

        /// <summary>The project's Realtime client; only where its debug messages go is different (outside Unity they are lost).</summary>
        public sealed class PhotonClient : LoadBalancingClient
        {
            public Action<string> Log;
            public PhotonClient() : base(ConnectionProtocol.Tcp) { }
            public override void DebugReturn(DebugLevel level, string message) => Log?.Invoke(level + ": " + message);
        }

        // Results
        public double BeganAt = -1, ConnectedAt = -1, StartedAt = -1, EndedAt = -1, DoneAt = -1;
        public int FlowsBegun, StartMatchCalls, StartCount, MaxPlayersSeen, ForeignMessages, Messages, DisconnectsInMatch;
        public string RunId = "", RoomName = "", Partner = "";
        public int Role;
        public bool PartnerLeft, PartnerLeftEarly, Completed, RoomClosedAtStart;
        public int PaymentIndex = -1;
        public readonly List<string> PhaseLog = new List<string>();
        public readonly List<MatchmakingFlow.Outcome> Outcomes = new List<MatchmakingFlow.Outcome>();
        public readonly List<Task<bool>> Saves = new List<Task<bool>>();
        public readonly Dictionary<string, object> Records = new Dictionary<string, object>();
        public Exception Error;

        // Set by the scenario
        public double SearchSeconds = MatchmakingFlow.DefaultSearchSeconds;
        public string PhotonUserId;            // null = anonymous (regular play)
        public int Rounds;                     // 0 = stay in the started room until told otherwise
        public double RoundSeconds = 3;
        public Func<SimPlayer, string, object, Task<bool>> Save; // null = no cloud records

        private readonly Func<double> clock;
        private readonly string appId, version;
        private readonly Random random;
        private readonly float[] results = new float[6];
        private int round = -1, partnerRound = -1, trafficSent;
        private double roundStartedAt;
        private bool helloReceived, finishing;

        public SimPlayer(string name, string surveyId, string userId, string appId, string version, Func<double> clock)
        {
            Name = name;
            SurveyId = surveyId;
            UserId = userId;
            this.appId = appId;
            this.version = version;
            this.clock = clock;
            random = new Random(name.GetHashCode() ^ Environment.TickCount);
            PhotonUserId = MatchmakingFlow.PrivateUserId(surveyId, userId);
            Client.EventReceived += OnEvent;
            Client.StateChanged += (from, to) =>
            {
                if (to == ClientState.ConnectedToMasterServer && ConnectedAt < 0) ConnectedAt = clock();
                if (to == ClientState.Disconnected && InMatch && !finishing) DisconnectsInMatch++;
            };
        }

        public bool InMatch => StartCount > 0 && !Completed;
        public bool Connected => Client.LoadBalancingPeer.PeerState != PeerStateValue.Disconnected;
        public bool Started => StartCount > 0;
        public bool SavesFinished => Saves.All(s => s.IsCompleted);

        /// <summary>The entry button (also "search again" after a timeout): the same steps as Launcher.StartSearch.</summary>
        public void Enter()
        {
            if (Flow != null && Flow.IsActive) return;
            Flow?.Dispose();
            if (BeganAt < 0) BeganAt = clock();
            FlowsBegun++;
            Flow = new MatchmakingFlow(Client, clock, Connect, () => new Hashtable { { RunKey, NewRunId() } }, StartMatch, SearchSeconds);
            Flow.PhaseChanged += OnPhase;
            Flow.Ended += o => { Outcomes.Add(o); EndedAt = clock(); };
            Flow.Begin();
        }

        private bool Connect()
        {
            Client.AppId = appId;
            Client.AppVersion = version;
            Client.AuthValues = PhotonUserId != null ? new AuthenticationValues(PhotonUserId) : new AuthenticationValues();
            Client.NickName = Name;
            return Client.ConnectToRegionMaster(Safety.Region);
        }

        private string NewRunId()
        {
            return DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        // The game's master calls PhotonNetwork.LoadLevel here; what the partner receives is PUN's scene property.
        private void StartMatch()
        {
            StartMatchCalls++;
            Client.CurrentRoom.SetCustomProperties(new Hashtable { { MatchmakingFlow.ScenePropertyKey, "CutSceneAITutorial" } });
        }

        private void OnPhase(MatchmakingFlow.Phase phase)
        {
            PhaseLog.Add((clock() - BeganAt).ToString("0.00") + " " + phase);
            if (phase != MatchmakingFlow.Phase.Starting) return;
            StartCount++;
            StartedAt = clock();
            Room room = Client.CurrentRoom;
            RoomName = room.Name;
            RunId = room.CustomProperties[RunKey] as string ?? "";
            Role = Client.LocalPlayer.IsMasterClient ? 1 : 2;
            RoomClosedAtStart = !room.IsOpen && !room.IsVisible;
            Partner = string.Join(",", room.Players.Values.Where(p => !p.IsLocal).Select(p => p.NickName));
        }

        public void Step()
        {
            try
            {
                Client.Service();
                Flow?.Tick();
                Room room = Client.CurrentRoom;
                if (Client.InRoom && room != null) MaxPlayersSeen = Math.Max(MaxPlayersSeen, room.PlayerCount);
                if (Started && Rounds > 0 && !Completed && !PartnerLeft) StepMatch(room);
            }
            catch (Exception e)
            {
                Error ??= e;
            }
        }

        private void StepMatch(Room room)
        {
            double now = clock();
            if (finishing)
            {
                if (SavesFinished && now > roundStartedAt + 1) Finish();
                return;
            }
            if (round < 0)
            {
                // Say hello until the partner answers (its scene, here its Starting phase, may begin a moment later).
                if (now - roundStartedAt > 0.5) { roundStartedAt = now; Send(Hello, null); }
                if (helloReceived) { Send(Hello, null); BeginRound(0); }
                return;
            }
            // About 20 messages per player and round, one of them with the 474-cell cut, spread over the round.
            double share = (now - roundStartedAt) / RoundSeconds;
            while (trafficSent < 20 && share * 20 > trafficSent)
            {
                Send(Traffic, trafficSent == 6 ? new byte[2400] : new byte[60 + random.Next(80)]);
                trafficSent++;
            }
            if (share >= 1 && trafficSent == 20)
            {
                trafficSent++;
                SaveRound(room);
                Send(RoundDone, round); // both players finish a round together: their saves hit the service at the same time
            }
            if (trafficSent > 20 && partnerRound >= round)
            {
                if (round + 1 < Rounds) { BeginRound(round + 1); }
                else if (Role == 1 && PaymentIndex < 0)
                {
                    PaymentIndex = random.Next(0, Rounds); // drawn once by Player 1, then shared (as SetRandomPaymentRound)
                    Send(Payment, PaymentIndex);
                }
                if (PaymentIndex >= 0) SaveFinal();
            }
        }

        private void BeginRound(int index)
        {
            round = index;
            trafficSent = 0;
            roundStartedAt = clock();
        }

        private void SaveRound(Room room)
        {
            var record = SampleRecords.Round(this, round, out float result);
            results[round] = result;
            Store("CutAChoose_" + round + "_" + SampleRecords.Condition(RunId, round) + "_" + RunId + "_P" + Role, record);
        }

        private void SaveFinal()
        {
            finishing = true;
            roundStartedAt = clock();
            Store("PlayerData_" + RunId + "_P" + Role, SampleRecords.Final(this, results[PaymentIndex], Records.Keys.ToList()));
        }

        private void Store(string key, object record)
        {
            Records[key] = record;
            if (Save != null) Saves.Add(Save(this, key, record));
        }

        private void Finish()
        {
            Completed = Saves.All(s => s.Result);
            DoneAt = clock();
            Send(Leaving, null);
            Client.LoadBalancingPeer.SendOutgoingCommands();
            Leave();
        }

        /// <summary>Clean end: Photon connection released (the game does this on the end screen).</summary>
        public void Leave()
        {
            finishing = true;
            Flow?.Dispose();
            Client.Disconnect();
        }

        /// <summary>The tab is closed or the network is gone: no message to the server.</summary>
        public void Vanish()
        {
            finishing = true;
            Flow?.Dispose();
            Client.LoadBalancingPeer.StopThread();
        }

        private void Send(byte code, object content)
        {
            Client.OpRaiseEvent(code, new object[] { RunId, Name, content }, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        }

        private void OnEvent(EventData e)
        {
            if (e.Code == EventCode.Leave && Started && !finishing)
            {
                PartnerLeft = true;
                PartnerLeftEarly = !Completed;
            }
            if (e.Code < Hello || e.Code > Leaving) return;
            Messages++;
            var data = (object[])e.CustomData;
            string run = (string)data[0], sender = (string)data[1];
            if (!Started) return; // hello of a partner whose start signal is processed first
            if (run != RunId || sender != Partner) { ForeignMessages++; return; }
            if (e.Code == Hello) helloReceived = true;
            else if (e.Code == RoundDone) partnerRound = (int)data[2];
            else if (e.Code == Payment) PaymentIndex = (int)data[2];
        }
    }
}
