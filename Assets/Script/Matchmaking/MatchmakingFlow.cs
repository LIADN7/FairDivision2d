using System;
using System.Text;
using ExitGames.Client.Photon;
using Photon.Realtime;

// Automatic two-player matchmaking for one participant: connect, search, wait, pair, and hand over to the game exactly once.
//
// Uses only the Photon Realtime client (PhotonNetwork.NetworkingClient in the game) and no Unity API, so the load-test tool
// (tools/load_test) compiles and runs this same file against the real Photon service.
//
// One instance = one press of the entry button. Launcher creates it, calls Tick() every frame and disposes it when the lobby
// scene is unloaded. An ended or disposed instance ignores every later callback, so a late answer to a cancelled search can
// never start a game.
//
// How two players meet:
//   * OpJoinRandomOrCreateRoom: join a waiting player's room, or create one and wait in it. Photon generates the unique room
//     name. Only rooms with this protocol's lobby-visible property are considered (CompatibilityKey), so a client never enters
//     a fixed-name room of an older build.
//   * Players who search at the same moment can each create a room, because a new room is not listed immediately. A player who
//     waits alone therefore leaves and searches again after a random delay (SearchAgainDelay).
//   * "Close, then decide": before the waiting player starts the game, searches again or gives up, it closes the room and waits
//     for the server's confirmation. The server handles the room's messages in order, so after the confirmation nobody else can
//     enter and the player count is final: two players -> the game starts, one player -> it leaves. This settles a partner who
//     arrives in the same moment as the timeout, and it keeps a third player or a late replacement out of a started match.
//   * Only the player who waited (the room's master client, Player 1) starts the scene; the partner follows Photon's scene sync.
public sealed class MatchmakingFlow : IConnectionCallbacks, IMatchmakingCallbacks, IInRoomCallbacks, IDisposable
{
    public enum Phase
    {
        Idle,
        Connecting, // no usable connection yet
        Searching,  // on the master server, or on the way into or out of a room
        Waiting,    // alone in an open room
        Closing,    // the room is being closed; the player count decides what happens next
        Paired,     // joined a waiting player; that player starts the scene
        Starting,   // the scene start was handed over to the game: this instance does nothing any more
        Ended       // see Result
    }

    public enum Outcome { None, TimedOut, Cancelled, ConnectionFailed, ServerFull }

    private enum CloseReason { PartnerArrived, SearchAgain, TimeIsUp }

    public const int PlayersPerMatch = 2;
    // Lobby-visible room property: the version of this matchmaking protocol. Change the value whenever clients of two builds
    // must not play together.
    public const string CompatibilityKey = "ccMm";
    public const string CompatibilityValue = "1";
    // PUN's room property for the synchronized scene (PhotonNetwork.CurrentSceneProperty, internal): the master's start signal.
    public const string ScenePropertyKey = "curScn";
    public const double DefaultSearchSeconds = 180;

    private const int MaxReconnects = 5;        // per search
    private const int MaxSearchFailures = 8;    // in a row
    private const double CloseAckSeconds = 3;   // no confirmation: decide with what is known
    private const double PartnerStartSeconds = 20;
    private const double PendingSearchSeconds = 20;
    private const double JoinGraceSeconds = 10; // a room entry that is under way when the time is up may still finish

    private readonly LoadBalancingClient client;
    private readonly Func<double> clock;                // seconds, monotonic
    private readonly Func<bool> connect;                // starts a connection; false = could not even start
    private readonly Func<Hashtable> newRoomProperties; // properties of a room this client creates (run ID); may be null
    private readonly Action startMatch;                 // master only, called at most once
    private readonly double searchSeconds;
    private readonly Random random = new Random(Guid.NewGuid().GetHashCode()); // never the game's random sequence

    private double deadline;
    private double nextConnectAt;
    private double nextSearchAt;
    private double searchSentAt;
    private double nextSearchAgainAt;
    private double closeSentAt;
    private double pairedAt;
    private CloseReason closeReason;
    private bool connectIssued;
    private bool searchPending;
    private bool reachedMaster;
    private bool createOnly;
    private int searchFailures;

    public Phase CurrentPhase { get; private set; } = Phase.Idle;
    public Outcome Result { get; private set; } = Outcome.None;
    public bool IsActive => CurrentPhase != Phase.Idle && CurrentPhase != Phase.Ended;
    // Counters for logs and tests.
    public int Searches { get; private set; }
    public int SearchAgainCount { get; private set; }
    public int Reconnects { get; private set; }
    public string LastProblem { get; private set; } = "";

    public event Action<Phase> PhaseChanged;
    public event Action MatchFound;     // both players, before the scene starts
    public event Action<Outcome> Ended; // this client is disconnected (or disconnecting) from Photon

    public MatchmakingFlow(LoadBalancingClient client, Func<double> clock, Func<bool> connect, Func<Hashtable> newRoomProperties,
        Action startMatch, double searchSeconds = DefaultSearchSeconds)
    {
        this.client = client;
        this.clock = clock;
        this.connect = connect;
        this.newRoomProperties = newRoomProperties;
        this.startMatch = startMatch;
        this.searchSeconds = searchSeconds;
    }

    // A stable, one-way Photon user ID for an identified participant. Photon does not put two clients with one user ID into the
    // same room, so a participant who opens the link twice is never matched with themselves. Only this hash reaches Photon,
    // and it is not published to other players (RoomOptions.PublishUserId stays off).
    public static string PrivateUserId(string surveyId, string userId)
    {
        using (var sha = new System.Security.Cryptography.SHA256Managed())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes("ccMm|" + surveyId.Length + "|" + surveyId + "|" + userId));
            var text = new StringBuilder(32);
            for (int i = 0; i < 16; i++)
            {
                text.Append(hash[i].ToString("x2"));
            }
            return text.ToString();
        }
    }

    public void Begin()
    {
        if (CurrentPhase != Phase.Idle)
        {
            return;
        }
        client.AddCallbackTarget(this);
        deadline = clock() + searchSeconds;
        nextConnectAt = nextSearchAt = clock();
        SetPhase(Phase.Connecting);
        Tick();
    }

    // The participant gave up. Once the scene start was handed over there is nothing left to cancel.
    public void Cancel()
    {
        if (IsActive && CurrentPhase != Phase.Starting)
        {
            End(Outcome.Cancelled);
        }
    }

    public void Dispose()
    {
        client.RemoveCallbackTarget(this);
        if (CurrentPhase != Phase.Ended)
        {
            CurrentPhase = Phase.Ended;
        }
    }

    public void Tick()
    {
        double now = clock();
        switch (CurrentPhase)
        {
            case Phase.Connecting:
                if (ReadyToSearch)
                {
                    reachedMaster = true;
                    nextSearchAt = now;
                    SetPhase(Phase.Searching);
                    TickSearching(now);
                }
                else if (now >= deadline)
                {
                    End(reachedMaster ? Outcome.TimedOut : Outcome.ConnectionFailed);
                }
                else if (!connectIssued && now >= nextConnectAt && IsDisconnected)
                {
                    connectIssued = true;
                    if (!connect())
                    {
                        ConnectionLost("connect could not start");
                    }
                }
                break;

            case Phase.Searching:
                TickSearching(now);
                break;

            case Phase.Waiting:
                if (now >= deadline)
                {
                    CloseRoom(CloseReason.TimeIsUp);
                }
                else if (now >= nextSearchAgainAt)
                {
                    CloseRoom(CloseReason.SearchAgain);
                }
                break;

            case Phase.Closing:
                if (now >= closeSentAt + CloseAckSeconds)
                {
                    LastProblem = "room close not confirmed";
                    DecideAfterClose();
                }
                break;

            case Phase.Paired:
                if (now >= pairedAt + PartnerStartSeconds)
                {
                    LeaveAndSearch("the other player did not start the game");
                }
                break;
        }
    }

    private void TickSearching(double now)
    {
        if (searchPending)
        {
            if (now >= deadline + JoinGraceSeconds)
            {
                End(Outcome.TimedOut);
            }
            else if (now >= searchSentAt + PendingSearchSeconds)
            {
                searchPending = false;
                LastProblem = "no answer to the search";
                client.Disconnect(); // OnDisconnected reconnects, within the limits
            }
            return;
        }
        if (now >= deadline)
        {
            End(Outcome.TimedOut);
        }
        else if (now >= nextSearchAt && ReadyToSearch)
        {
            SendSearch(now);
        }
    }

    private bool ReadyToSearch => client.Server == ServerConnection.MasterServer
        && (client.State == ClientState.ConnectedToMasterServer || client.State == ClientState.JoinedLobby);

    private bool IsDisconnected => (client.State == ClientState.Disconnected || client.State == ClientState.PeerCreated)
        && client.LoadBalancingPeer.PeerState == PeerStateValue.Disconnected;

    private void SendSearch(double now)
    {
        Hashtable properties = (newRoomProperties != null ? newRoomProperties() : null) ?? new Hashtable();
        properties[CompatibilityKey] = CompatibilityValue;
        var createParams = new EnterRoomParams
        {
            RoomOptions = new RoomOptions
            {
                MaxPlayers = PlayersPerMatch,
                CustomRoomProperties = properties,
                CustomRoomPropertiesForLobby = new[] { CompatibilityKey } // the run ID stays visible inside the room only
            }
        };
        bool sent;
        if (createOnly)
        {
            sent = client.OpCreateRoom(createParams);
        }
        else
        {
            sent = client.OpJoinRandomOrCreateRoom(new OpJoinRandomRoomParams
            {
                ExpectedCustomRoomProperties = new Hashtable { { CompatibilityKey, CompatibilityValue } },
                ExpectedMaxPlayers = PlayersPerMatch,
                MatchingType = MatchmakingMode.FillRoom
            }, createParams);
        }
        Searches++;
        if (sent)
        {
            searchPending = true;
            searchSentAt = now;
        }
        else
        {
            SearchFailed(0, "the search could not be sent");
        }
    }

    private void SearchFailed(short code, string message)
    {
        searchPending = false;
        searchFailures++;
        LastProblem = "search failed (" + code + "): " + message;
        // Photon offered the room in which this same participant already waits (second tab): open an own room instead.
        createOnly = code == ErrorCode.JoinFailedFoundActiveJoiner;
        if (searchFailures > MaxSearchFailures)
        {
            End(Outcome.ConnectionFailed);
            return;
        }
        nextSearchAt = clock() + Between(0.2, 0.8) * Math.Min(searchFailures, 5);
    }

    private void CloseRoom(CloseReason reason)
    {
        Room room = client.CurrentRoom;
        if (room == null)
        {
            LeaveAndSearch("no room to close");
            return;
        }
        closeReason = reason;
        closeSentAt = clock();
        SetPhase(Phase.Closing);
        room.IsVisible = false;
        room.IsOpen = false; // sent last: its confirmation covers both
    }

    private void DecideAfterClose()
    {
        Room room = client.CurrentRoom;
        if (room != null && room.PlayerCount >= PlayersPerMatch)
        {
            if (client.LocalPlayer.IsMasterClient)
            {
                SetPhase(Phase.Starting);
                MatchFound?.Invoke();
                startMatch();
            }
            else
            {
                BecomePaired();
            }
            return;
        }
        switch (closeReason)
        {
            case CloseReason.TimeIsUp:
                End(Outcome.TimedOut);
                break;
            case CloseReason.SearchAgain:
                SearchAgainCount++;
                LeaveAndSearch(null);
                break;
            default:
                LeaveAndSearch("the other player left before the start");
                break;
        }
    }

    private void BecomePaired()
    {
        pairedAt = clock();
        SetPhase(Phase.Paired);
        MatchFound?.Invoke();
    }

    private void LeaveAndSearch(string problem)
    {
        if (problem != null)
        {
            LastProblem = problem;
        }
        searchPending = false;
        nextSearchAt = clock();
        SetPhase(Phase.Searching);
        if (client.InRoom)
        {
            client.OpLeaveRoom(false);
        }
    }

    private void ConnectionLost(string problem)
    {
        LastProblem = problem;
        searchPending = false;
        connectIssued = false;
        Reconnects++;
        if (Reconnects > MaxReconnects)
        {
            End(Outcome.ConnectionFailed);
            return;
        }
        nextConnectAt = clock() + Between(0.5, 1.5) * Math.Min(Reconnects, 4);
        SetPhase(Phase.Connecting);
    }

    // Ends the search and releases the Photon connection, so a participant who is not playing does not use the capacity.
    private void End(Outcome outcome)
    {
        Result = outcome;
        SetPhase(Phase.Ended);
        client.RemoveCallbackTarget(this);
        if (!IsDisconnected)
        {
            client.Disconnect();
        }
        Ended?.Invoke(outcome);
    }

    private void SetPhase(Phase phase)
    {
        if (CurrentPhase == phase)
        {
            return;
        }
        CurrentPhase = phase;
        PhaseChanged?.Invoke(phase);
    }

    private double Between(double min, double max) => min + random.NextDouble() * (max - min);

    // Waiting time before searching again: 3-13 s for the first three times, then 6-26 s. The range must be wide compared with
    // the 1-3 s that leaving and searching takes: two players who searched at the same moment meet only when one of them is
    // waiting while the other searches. Later arrivals find this room by themselves.
    private double SearchAgainDelay() => Between(3, 13) * (SearchAgainCount < 3 ? 1 : 2);

    // ---------------------------------------------------------------------------------------------- Photon callbacks

    public void OnConnectedToMaster()
    {
        Tick();
    }

    public void OnDisconnected(DisconnectCause cause)
    {
        if (!IsActive || CurrentPhase == Phase.Starting)
        {
            return;
        }
        if (CurrentPhase == Phase.Connecting && !connectIssued)
        {
            return; // the end of an earlier connection
        }
        if (cause == DisconnectCause.MaxCcuReached)
        {
            LastProblem = "connection limit of the game server reached";
            End(Outcome.ServerFull);
        }
        else if (cause == DisconnectCause.InvalidAuthentication || cause == DisconnectCause.CustomAuthenticationFailed
            || cause == DisconnectCause.InvalidRegion)
        {
            LastProblem = "refused: " + cause;
            End(Outcome.ConnectionFailed);
        }
        else
        {
            ConnectionLost("disconnected: " + cause);
        }
    }

    public void OnJoinedRoom()
    {
        if (CurrentPhase != Phase.Searching)
        {
            return;
        }
        searchPending = false;
        searchFailures = 0;
        createOnly = false;
        Room room = client.CurrentRoom;
        if (room.PlayerCount >= PlayersPerMatch)
        {
            BecomePaired();
        }
        else if (!room.IsOpen || !room.IsVisible)
        {
            LeaveAndSearch("the room was already closed"); // its player left while this client was on the way in
        }
        else
        {
            nextSearchAgainAt = clock() + SearchAgainDelay();
            SetPhase(Phase.Waiting);
        }
    }

    public void OnPlayerEnteredRoom(Photon.Realtime.Player newPlayer)
    {
        if (CurrentPhase == Phase.Waiting)
        {
            CloseRoom(CloseReason.PartnerArrived);
        }
    }

    public void OnPlayerLeftRoom(Photon.Realtime.Player otherPlayer)
    {
        if (CurrentPhase == Phase.Paired)
        {
            LeaveAndSearch("the other player left before the start");
        }
    }

    public void OnRoomPropertiesUpdate(Hashtable changed)
    {
        if (CurrentPhase == Phase.Closing && changed.ContainsKey(GamePropertyKey.IsOpen))
        {
            DecideAfterClose();
        }
        else if (CurrentPhase == Phase.Paired && changed.ContainsKey(ScenePropertyKey))
        {
            SetPhase(Phase.Starting); // PUN loads the scene now
        }
    }

    public void OnJoinRandomFailed(short returnCode, string message)
    {
        EnterRoomFailed(returnCode, message);
    }

    public void OnJoinRoomFailed(short returnCode, string message)
    {
        EnterRoomFailed(returnCode, message);
    }

    public void OnCreateRoomFailed(short returnCode, string message)
    {
        EnterRoomFailed(returnCode, message);
    }

    private void EnterRoomFailed(short returnCode, string message)
    {
        if (CurrentPhase == Phase.Searching && searchPending)
        {
            SearchFailed(returnCode, message);
        }
    }

    public void OnConnected() { }
    public void OnRegionListReceived(RegionHandler regionHandler) { }
    public void OnCustomAuthenticationResponse(System.Collections.Generic.Dictionary<string, object> data) { }
    public void OnCustomAuthenticationFailed(string debugMessage) { }
    public void OnFriendListUpdate(System.Collections.Generic.List<FriendInfo> friendList) { }
    public void OnCreatedRoom() { }
    public void OnLeftRoom() { }
    public void OnPlayerLeftRoom() { } // extra member of this project's IInRoomCallbacks copy; Photon never calls it
    public void OnPlayerPropertiesUpdate(Photon.Realtime.Player targetPlayer, Hashtable changedProps) { }
    public void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) { }
}
