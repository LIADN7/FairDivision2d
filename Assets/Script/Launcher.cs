
using UnityEngine;
using Photon.Pun;
using UnityEngine.UI;
using Photon.Realtime;
using TMPro;


public class Launcher : MonoBehaviourPunCallbacks
{
    public static Launcher LauncherInst;



    public GameObject loadingScreen;
    public GameObject menu;
    public TMP_Text loadingText;
    public Text playerName;
    public Text playerEmail;

    [SerializeField] public Text roomStatusText; // Lobby message shown when joining a room fails

    // Automatic matchmaking (Cut and Choose): waiting / timeout panel and how long one search may take.
    [SerializeField] private MatchmakingPanel matchmakingPanel;
    [SerializeField] private float matchmakingSeconds = (float)MatchmakingFlow.DefaultSearchSeconds;
    private MatchmakingFlow matchmaking;
    private int searchScenario = 1;

    private string[] sceneName = { "CutScene" };
    // private string sceneToLoad = "CutScene";
    private string sceneToLoad = "CutSceneAITutorial";
    // Round Robin / demo rooms only (their buttons are inactive in MainScene).
    private bool fixedRoomFlow;
    private string pendingFixedRoom;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private const string TestGameVersion = "uxtest"; // Photon AppVersion becomes "uxtest_<PUN version>"
#endif


    private void Awake()
    {
        /*            GameObject[] objs = GameObject.FindGameObjectsWithTag("Launcher");
                    if (objs.Length > 1)
                    {
                        Destroy(this.gameObject); // Destroy duplicate GameManager instances
                    }
                    DontDestroyOnLoad(this.gameObject); // Don't destroy this instance when loading new scenes*/

        LauncherInst = this;
        if (!PhotonNetwork.IsConnected)
            PhotonNetwork.AutomaticallySyncScene = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Test isolation: MainScene also loads while still connected (Home/Leave). Setting GameVersion
        // rewrites the AppVersion used for every later authentication, so keep the test pool here too.
        PhotonNetwork.GameVersion = TestGameVersion;
        Debug.Log("TEST MODE: Photon AppVersion = " + PhotonNetwork.AppVersion + " (lobby load, connected=" + PhotonNetwork.IsConnected + ")");
#else
        // C1: only before a connection. MainScene also loads while still connected (Home/exit, the connection notice's
        // return, EndGameFlow -> Home); setting GameVersion then would move the next master-server authentication to
        // "0.0.1_2.42", a separate matchmaking pool. IsConnected stays true while switching from the game server back to
        // the master server. A fresh start is unchanged: ConnectUsingSettings() in Connect overwrites this with the settings'
        // AppVersion, so the client connects as before (empty AppVersion -> "_2.42").
        if (!PhotonNetwork.IsConnected)
        {
            PhotonNetwork.GameVersion = "0.0.1";
        }
#endif




    }

    void Start()
    {
        // The lobby needs no Photon connection: the entry button connects (Connect below). A page that is only open in the
        // lobby, or came back here from a game, does not use one of the plan's concurrent connections.
        if (PhotonNetwork.IsConnected)
        {
            PhotonNetwork.Disconnect();
        }
        this.menu.SetActive(true);
        this.loadingScreen.SetActive(false);
        if (matchmakingPanel != null)
        {
            matchmakingPanel.Hide();
        }
        IdentityEntryGate.Begin(); // bounded identity recovery; a dialog only when the survey identifiers are missing
    }



    // Starts the connection of one search. Same App ID, region and AppVersion as before; only the moment changed (the entry
    // button instead of the page load). By then the entry identity check is decided, so the Photon user ID is final.
    private static bool Connect()
    {
        PhotonNetwork.AutomaticallySyncScene = true;
        PhotonNetwork.AuthValues = Config.inst != null && Config.inst.HasSurveyIds()
            ? new AuthenticationValues(MatchmakingFlow.PrivateUserId(Config.inst.surveyID, Config.inst.userID))
            : null; // regular play: Photon assigns a random user ID
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Test isolation: Editor and Development builds join a separate Photon matchmaking pool
        // (same App ID and region, different AppVersion) so tests never meet research participants.
        AppSettings testSettings = PhotonNetwork.PhotonServerSettings.AppSettings.CopyTo(new AppSettings());
        testSettings.AppVersion = TestGameVersion;
        bool started = PhotonNetwork.ConnectUsingSettings(testSettings);
        Debug.Log("TEST MODE: Photon AppVersion = " + PhotonNetwork.AppVersion);
        return started;
#else
        return PhotonNetwork.ConnectUsingSettings();
#endif
    }

    public override void OnConnectedToMaster()
    {
        if (this.pendingFixedRoom != null)
        {
            string room = this.pendingFixedRoom;
            this.pendingFixedRoom = null;
            PhotonNetwork.JoinOrCreateRoom(room, new RoomOptions { MaxPlayers = 2 }, null);
        }
    }

    public override void OnCreatedRoom()
    {
        if (!this.fixedRoomFlow)
        {
            return; // automatic matchmaking starts the scene only when both players are in the room (StartMatch)
        }
        this.loadingScreen.SetActive(false);
        PhotonNetwork.LoadLevel(this.sceneToLoad);
    }

    // =================================================
    //------------------- CUT AND CHOOSE: automatic matchmaking ----------------
    //=================================================

    // The lobby's entry button. One press = one search; the menu is hidden while it runs, and a second press is ignored.
    public void FindMatch()
    {
        StartSearch(1);
    }

    // Earlier fixed-room and test-scenario buttons (inactive in MainScene, still wired): the same automatic matchmaking.
    public void CreateAITutorialGame1(int roomIndex)
    {
        StartSearch(1);
    }

    public void CreateGame1(int roomIndex)
    {
        StartSearch(1);
    }

    public void CreateTetsGame1(int scenarioNumber)
    {
        StartSearch(scenarioNumber);
    }

    private void StartSearch(int scenarioNumber)
    {
        if (matchmaking != null && matchmaking.IsActive) return; // already searching or starting
        if (!IdentityEntryGate.MayJoinRoom()) return; // identity dialog awaiting a decision: no room is joined
        if (playerName.text == "") return;

        this.fixedRoomFlow = false;
        this.searchScenario = scenarioNumber;
        PlayerData.inst.SetPlayerData(this.playerName.text, this.playerEmail.text, "", "");
        PhotonNetwork.NickName = playerName.text;
        ResetExperimentSessionState();
        Config.inst.createConfig(scenarioNumber, 0);
        if (this.roomStatusText != null)
        {
            this.roomStatusText.text = "";
        }
        this.menu.SetActive(false);
        this.loadingScreen.SetActive(false);
        matchmakingPanel.ShowSearching(CancelSearch);

        if (matchmaking != null)
        {
            matchmaking.Dispose();
        }
        matchmaking = new MatchmakingFlow(PhotonNetwork.NetworkingClient, () => Time.realtimeSinceStartupAsDouble, Connect,
            ExperimentRun.NewRoomProperties, StartMatch, matchmakingSeconds);
        matchmaking.PhaseChanged += OnMatchmakingPhase;
        matchmaking.MatchFound += OnMatchFound;
        matchmaking.Ended += OnSearchEnded;
        matchmaking.Begin();
    }

    // Both players are in the room and nobody else can enter it.
    private void OnMatchFound()
    {
        // Early cache of the experiment's shared run ID (room property) and this client's role. The authoritative capture is
        // Player.InitDatabaseAsync at the start of every real round, before the first research save.
        ExperimentRun.CaptureFromRoom();
        matchmakingPanel.ShowMatchFound();
    }

    // Master client only, exactly once per match; the other player follows through Photon's scene synchronization.
    private void StartMatch()
    {
        PhotonNetwork.LoadLevel(this.sceneToLoad);
    }

    private void OnMatchmakingPhase(MatchmakingFlow.Phase phase)
    {
        // The first line of a wait and its end are enough in a participant's console; no names, survey or user IDs.
        Debug.Log("MATCH: " + phase + " (searches " + matchmaking.Searches + ", reconnects " + matchmaking.Reconnects
            + (matchmaking.LastProblem != "" ? ", last problem: " + matchmaking.LastProblem : "") + ")");
        if (phase == MatchmakingFlow.Phase.Searching)
        {
            matchmakingPanel.ShowSearching(CancelSearch); // also when a found partner left again before the start
        }
    }

    private void OnSearchEnded(MatchmakingFlow.Outcome outcome)
    {
        if (outcome == MatchmakingFlow.Outcome.Cancelled)
        {
            ReturnToMenu();
        }
        else
        {
            matchmakingPanel.ShowEnded(outcome, RetrySearch, ReturnToMenu);
        }
    }

    private void CancelSearch()
    {
        if (matchmaking != null)
        {
            matchmaking.Cancel();
        }
    }

    private void RetrySearch()
    {
        StartSearch(this.searchScenario);
    }

    private void ReturnToMenu()
    {
        matchmakingPanel.Hide();
        this.menu.SetActive(true);
    }

    private void OnDestroy()
    {
        if (matchmaking != null)
        {
            matchmaking.Dispose(); // the lobby is unloaded: later Photon events belong to the game scenes
            matchmaking = null;
        }
    }

    // Batch 6 (owner-approved): the new-experiment boundary on this client. StartSearch (every Cut-and-Choose entry)
    // calls this before createConfig(..., 0) re-initialises the condition and round counter. Here the client is in the
    // lobby: not in a room, no map cells loaded, no round message pending, and the previous session's EndGameFlow
    // (Finish/save) is gone. Session-local state then starts exactly as after a page load: map-cell keys from 0 (the Cut
    // RPC carries them; both clients must count from the same start) and an empty result list for the round-6 payment
    // draw. Rounds within the experiment are untouched.
    private static void ResetExperimentSessionState()
    {
        int previousKeys = PointOfState.ResetKeyCounter();
        int previousPracticeKeys = PointOfStateAITutorial.ResetKeyCounter();
        int previousResults = RandArrays.inst != null ? RandArrays.inst.Clear() : 0;
        ExperimentRun.BeginNewExperiment(); // Cloud Save batch: the next room provides a new shared run ID
        if (Config.inst != null)
        {
            Config.inst.CaptureFromPage("lobby-join"); // survey identifiers: checkpoint before practice (capture-once)
        }
        Debug.Log("SESSION-RESET: new experiment; cell key counter " + previousKeys + " -> 0, practice key counter "
            + previousPracticeKeys + " -> 0, results cleared " + previousResults);
    }

    //=================================================
    //------------------- GAME 2 - RR ----------------
    //=================================================
    public void CreateGame2(int scenarioNumber)
    {
        if (playerName.text != "")
        {


            PhotonNetwork.NickName = playerName.text;

            Config.inst.createConfig(scenarioNumber, 0);
            this.sceneToLoad = "DemoScene";
            JoinFixedRoom("DemoScene");
        }


    }

    //=================================================
    //------------------- DEMO GAME ----------------
    //=================================================
    public void CreateDemoGame(int scenarioNumber)
    {
        if (playerName.text != "")
        {


            PhotonNetwork.NickName = playerName.text;

            Config.inst.createConfig(scenarioNumber, 0);
            this.sceneToLoad = "RRScene";
            // this.sceneToLoad = "RRTestScene";
            JoinFixedRoom(this.sceneToLoad);
        }


    }

    // Round Robin / demo: one fixed room per scene, as before; connects first because the lobby itself is not connected.
    private void JoinFixedRoom(string roomName)
    {
        this.menu.SetActive(false);
        this.loadingScreen.SetActive(true);
        this.loadingText.text = "Joining the room...";
        this.fixedRoomFlow = true;
        this.pendingFixedRoom = roomName;
        Connect();
    }


    public override void OnJoinRoomFailed(short returnCode, string message)
    {
        if (!this.fixedRoomFlow)
        {
            return; // automatic matchmaking handles it (MatchmakingFlow)
        }

        // Display a message to the user indicating that the room is full
        Debug.Log("Room is full. Cannot join.");
        this.menu.SetActive(true);
        this.loadingScreen.SetActive(false);
        if (this.roomStatusText != null)
        {
            this.roomStatusText.text = "This room is full or unavailable.\nPlease choose another room.";
        }


    }



    // Update is called once per frame
    void Update()
    {
        if (matchmaking != null)
        {
            matchmaking.Tick();
        }
    }



}