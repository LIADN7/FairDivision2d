
using System;
using System.Linq.Expressions;
using System.Runtime.InteropServices;
using UnityEngine;

public class Config : MonoBehaviour
{
    public static Config inst;
    [SerializeField] protected bool chatEnable = false;
    [SerializeField] protected bool seeOtherEnable = false;
    [SerializeField] protected int timeForHelpPage = 10;

    // Survey identifiers of this participant, read from the game URL (Player.SetDataFromURL) and kept for the whole
    // session (Config is DontDestroyOnLoad). The defaults are placeholders, never valid survey identifiers: they stay in
    // the records when the URL carried no IDs (flagged by the export) and never reach the survey panel.
    public const string DefaultUserID = "defaultUserID";
    public const string DefaultSurveyID = "defaultSurveyID";
    private const string SurveyCompletionEndpoint = "https://www.panel4all.co.il/survey_runtime/external_survey_status.php";
    public string userID { get; set; } = DefaultUserID; // A User ID of the player
    public string surveyID { get; set; } = DefaultSurveyID; // A survey ID of the survey
    private int roundNumber = 0;
    private void Awake()
    {
        GameObject[] objs = GameObject.FindGameObjectsWithTag("Config");
        if (objs.Length > 1)
        {
            Destroy(this.gameObject); // Destroy duplicate GameManager instances
        }
        DontDestroyOnLoad(this.gameObject); // Don't destroy this instance when loading new scenes
    }

    void Start()
    {
        inst = this;
        // Earliest checkpoint of the session: read this browser's own survey identifiers before the lobby and every
        // round. The page URL and referrer exist from the moment the document is created (nothing in the browser fills
        // them in later), so this read normally decides; the later checkpoints (lobby join, practice, every round, end
        // screen, final save, redirect) only matter when the page itself changes or the first read was unusable.
        CaptureFromPage("startup");
    }

    public bool getChetEnable() { return chatEnable; }
    public bool getSeeOtherEnable() { return seeOtherEnable; }
    public int getTimeForHelpPage() { return timeForHelpPage; }
    public int getRoundNumber() { return this.roundNumber; }
    public void setChetEnable(bool chatEnable) { this.chatEnable = chatEnable; }
    public void setSeeOtherEnable(bool seeOtherEnable) { this.seeOtherEnable = seeOtherEnable; }
    public void setTimeForHelpPage(int timeForHelpPage) { this.timeForHelpPage = timeForHelpPage; }
    public int addRoundNumber()
    {
        return ++this.roundNumber;
    }


    /**
     * Create config by scenario number:
     * 1 - without chat and without see other heatmap
     * 2 - without chat and with see other heatmap
     * 3 - with chat and without see other heatmap
     * 4 - with chat and with see other heatmap
     */
    public void createConfig(int scenarioNumber, int roundNumberConfig)
    {
        bool isSeeOtherEnable = scenarioNumber == 2 || scenarioNumber == 4;
        bool isChetEnable = scenarioNumber == 3 || scenarioNumber == 4;
        int timer = -1;
        this.chatEnable = isChetEnable;
        this.seeOtherEnable = isSeeOtherEnable;
        this.timeForHelpPage = timer;
        this.roundNumber = roundNumberConfig;
    }

    public int getScenarioType()
    {
        if (!this.chatEnable && !this.seeOtherEnable)
        {
            return 1;
        }
        else if (!this.chatEnable && this.seeOtherEnable)
        {
            return 2;
        }
        else if (this.chatEnable && !this.seeOtherEnable)
        {
            return 3;
        }
        else if (this.chatEnable && this.seeOtherEnable)
        {
            return 4;
        }
        return -1;
    }

    public string getScenarioTypeName()
    {
        int typeNum = this.getScenarioType();
        //1 Normal, 2 Info, 3 Chat, 4 InfoAChat
        switch (typeNum)
        {
            case 2:
                // code block
                return "Info";
            case 3:
                // code block
                return "Chat";
            case 4:
                // code block
                return "InfoAChat";
            default:
                // code block
                return "Normal";
        }
        return "";
    }

    // A real survey identifier: present and not one of the placeholders.
    public static bool IsValidSurveyId(string value)
    {
        return !string.IsNullOrWhiteSpace(value) && value != DefaultSurveyID && value != DefaultUserID;
    }

    public bool HasSurveyIds()
    {
        return IsValidSurveyId(surveyID) && IsValidSurveyId(userID);
    }

    [Serializable]
    private class SurveyUrlParameters
    {
        public string surveyID;
        public string userID;
        public string fdSource; // set by the bridge: which document supplied the parameters (page, referrer, ...)
    }

    // Reads the JSON object the WebGL bridge (MasterURL.jslib GetCurrentUrl) returns. Missing, empty, malformed or
    // placeholder values come back as null; nothing is invented. Returns true when at least one parameter was read.
    public static bool TryParseSurveyIds(string json, out string parsedSurveyID, out string parsedUserID)
    {
        return TryParseSurveyIds(json, out parsedSurveyID, out parsedUserID, out _);
    }

    public static bool TryParseSurveyIds(string json, out string parsedSurveyID, out string parsedUserID, out string source)
    {
        parsedSurveyID = null;
        parsedUserID = null;
        source = "none";
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            return false;
        }
        try
        {
            SurveyUrlParameters parsed = JsonUtility.FromJson<SurveyUrlParameters>(json);
            if (parsed == null)
            {
                return false;
            }
            parsedSurveyID = IsValidSurveyId(parsed.surveyID) ? parsed.surveyID : null;
            parsedUserID = IsValidSurveyId(parsed.userID) ? parsed.userID : null;
            source = string.IsNullOrEmpty(parsed.fdSource) ? "unknown" : parsed.fdSource;
        }
        catch (Exception ex)
        {
            Debug.LogError("Survey identifiers could not be parsed from the page parameters: " + ex.Message);
            return false;
        }
        return parsedSurveyID != null || parsedUserID != null;
    }

    // Log-safe form of an identifier: the real value only in test mode (Editor and Development builds); in participant
    // builds only whether it is present and its length.
    public static string DescribeId(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "(none)";
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        return value;
#else
        return IsValidSurveyId(value) ? "(present, " + value.Length + " chars)" : "(placeholder)";
#endif
    }

    // ---- Capture of this participant's identifiers -------------------------------------------------------------
    // Rules (the identifiers belong to the participant whose browser this is; they are never read from, or sent to, any
    // other Photon player):
    //  * a valid value is never replaced - not by a placeholder, an empty value, a failed read or a different value;
    //  * a read that disagrees with an already captured value (a different valid survey or user ID) is ignored as a
    //    whole, so IDs of two different reads can never be mixed into one pair;
    //  * a missing field may be filled by a later read that does not disagree with the captured one.
    // Diagnostics (no identifier values): how many reads were made, where the pair was first completed, how many
    // reads were ignored as conflicting.
    public int CaptureAttempts { get; private set; }
    public int IgnoredConflicts { get; private set; }
    public string FirstCompleteCheckpoint { get; private set; } = "";
    public string CompleteSource { get; private set; } = "";
    private string lastDiagnosticKey = "";

    // Entry identity check (IdentityEntryGate): a visitor without survey identifiers may choose "regular play" and then
    // plays the same complete game. The choice is made once per page session, before any room is joined, and it freezes
    // the participant status: later reads of the page (round checkpoints, redirect) are ignored, so a visitor is never
    // silently turned into an identified survey participant halfway through the experiment, and nothing is invented or
    // substituted - the records keep the placeholders exactly as before.
    public bool RegularPlayChosen { get; private set; }

    // Only possible while the identifiers are incomplete; a complete pair is never overridden. Returns whether the
    // session is now in regular play.
    public bool ChooseRegularPlay()
    {
        if (HasSurveyIds())
        {
            return false;
        }
        if (!RegularPlayChosen)
        {
            RegularPlayChosen = true;
            Debug.Log("IDENTITY: regular play chosen at entry; held=" + Describe(IsValidSurveyId(surveyID), IsValidSurveyId(userID))
                + " - the participant status stays fixed for this session");
        }
        return true;
    }

    // Returns true when both identifiers are valid after the call. Values are kept exactly as received.
    public bool CaptureSurveyIds(string incomingSurveyID, string incomingUserID, string checkpoint = "unspecified", string source = "unspecified")
    {
        CaptureAttempts++;
        if (RegularPlayChosen)
        {
            // Status is frozen once the visitor chose regular play (see ChooseRegularPlay).
            string frozenKey = checkpoint + "|frozen";
            if (frozenKey != lastDiagnosticKey)
            {
                lastDiagnosticKey = frozenKey;
                Debug.Log("IDENTITY: checkpoint=" + checkpoint + " read ignored (regular play chosen) held="
                    + Describe(IsValidSurveyId(surveyID), IsValidSurveyId(userID)));
            }
            return HasSurveyIds();
        }
        bool incomingSurveyValid = IsValidSurveyId(incomingSurveyID);
        bool incomingUserValid = IsValidSurveyId(incomingUserID);
        bool wasComplete = HasSurveyIds();
        bool conflict = (incomingSurveyValid && IsValidSurveyId(surveyID) && incomingSurveyID != surveyID)
            || (incomingUserValid && IsValidSurveyId(userID) && incomingUserID != userID);
        string outcome;
        if (conflict)
        {
            IgnoredConflicts++;
            outcome = "ignored-conflict";
        }
        else
        {
            if (incomingSurveyValid && !IsValidSurveyId(surveyID))
            {
                surveyID = incomingSurveyID;
            }
            if (incomingUserValid && !IsValidSurveyId(userID))
            {
                userID = incomingUserID;
            }
            outcome = wasComplete ? "kept" : HasSurveyIds() ? "captured" : (incomingSurveyValid || incomingUserValid) ? "partial" : "missing";
        }
        if (!wasComplete && HasSurveyIds())
        {
            FirstCompleteCheckpoint = checkpoint;
            CompleteSource = source;
        }
        string key = checkpoint + "|" + outcome;
        if (key != lastDiagnosticKey) // the two Player objects of a client repeat the same checkpoint: log it once
        {
            lastDiagnosticKey = key;
            Debug.Log("IDENTITY: checkpoint=" + checkpoint + " source=" + source + " read=" + Describe(incomingSurveyValid, incomingUserValid)
                + " outcome=" + outcome + " held=" + Describe(IsValidSurveyId(surveyID), IsValidSurveyId(userID))
                + " reads=" + CaptureAttempts + " ignored=" + IgnoredConflicts
                + (FirstCompleteCheckpoint.Length > 0 ? " completedAt=" + FirstCompleteCheckpoint : "") + " instance=" + GetInstanceID());
        }
        return HasSurveyIds();
    }

    private static string Describe(bool surveyValid, bool userValid)
    {
        return "survey:" + (surveyValid ? "valid" : "none") + "/user:" + (userValid ? "valid" : "none");
    }

    // Capture from the bridge's JSON (also the entry point for tests that feed scripted page states).
    public bool CaptureFromJson(string json, string checkpoint)
    {
        TryParseSurveyIds(json, out string pageSurveyID, out string pageUserID, out string source);
        return CaptureSurveyIds(pageSurveyID, pageUserID, checkpoint, source);
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern System.IntPtr GetCurrentUrl();
#endif

    // Reads the survey identifiers from this client's own page (MasterURL.jslib GetCurrentUrl: the game URL, or the
    // embedding / opening page's URL) at a named checkpoint and keeps them with the rules above. Outside WebGL there is
    // no page URL: nothing is read and nothing is invented. The reads are event-driven (a few per session, none after
    // the redirect starts) - there is no polling. Returns true when both identifiers are valid afterwards.
#if UNITY_EDITOR
    // Editor workflow only (compiled out of every player): the Editor has no page URL, so Play Mode and tests can feed
    // the bridge's JSON here, e.g. {"surveyID":"TEST_s","userID":"TEST_u","fdSource":"page"}, to simulate IDs arriving.
    public static string EditorPageJsonOverride;
#endif

    public bool CaptureFromPage(string checkpoint = "unspecified")
    {
        string json = null;
#if UNITY_EDITOR
        json = EditorPageJsonOverride; // Editor only: a scripted page state ({"surveyID":..,"userID":..}); null = no page
#endif
#if UNITY_WEBGL && !UNITY_EDITOR
        try
        {
            json = Marshal.PtrToStringUTF8(GetCurrentUrl());
        }
        catch (Exception ex)
        {
            Debug.LogError("Error reading survey identifiers from the page: " + ex.Message);
        }
#endif
        return CaptureFromJson(json, checkpoint);
    }

    // Completion URL expected by the survey panel: surveyID, userID and status only (the panel accepts no winnings
    // parameter; the reward is delivered separately from the saved final records). Both IDs are URL-encoded.
    public string BuildSurveyRedirectUrl(bool isFinish = true)
    {
        string status = isFinish ? "finish" : "filterout";
        return SurveyCompletionEndpoint + "?surveyID=" + Uri.EscapeDataString(surveyID ?? "")
            + "&userID=" + Uri.EscapeDataString(userID ?? "") + "&status=" + status;
    }

#if UNITY_WEBGL && !UNITY_EDITOR && DEVELOPMENT_BUILD
    [DllImport("__Internal")]
    private static extern System.IntPtr FD_GetRedirectProbe();
#endif

    // TEST MODE ONLY (compiled out of Release): when the test page sets window.__fdRedirectProbe to a local
    // http://127.0.0.1 URL, the end screen's return button really calls Application.OpenURL, but towards that local
    // probe and never towards the survey panel, so the browser's navigation behaviour (user gesture, pop-up blocking,
    // iframe) can be checked with the exact query the panel would receive. Off unless the test page asks for it.
    public static bool RedirectProbeActive
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR && DEVELOPMENT_BUILD
            return !string.IsNullOrEmpty(Marshal.PtrToStringUTF8(FD_GetRedirectProbe()));
#else
            return false;
#endif
        }
    }

    // Opens the survey completion page. The winnings argument is kept for existing callers only: the reward is
    // calculated, shown and saved exactly as before, but it is no longer sent in the URL. Returns false, and opens
    // nothing, when the session has no valid survey identifiers (placeholders are never reported to the panel).
    public bool RedirectToSurvey(float winnings = 0f, bool isFinish = true)
    {
        string status = isFinish ? "finish" : "filterout";
        if (RegularPlayChosen)
        {
            Debug.Log("Survey redirect not sent: regular play (no survey participation).");
            return false;
        }
        if (!HasSurveyIds())
        {
            CaptureFromPage("redirect"); // last moment: a page that only now carries the IDs still counts
        }
        if (!HasSurveyIds())
        {
            Debug.LogWarning("Survey redirect not sent: the game URL carried no valid survey identifiers (status=" + status + ").");
            return false;
        }
        string url = BuildSurveyRedirectUrl(isFinish);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Test isolation: never report a test session to the survey panel. The would-be URL is logged for verification.
        Debug.Log("TEST MODE: survey redirect suppressed (status=" + status + "). Would open: " + url);
#if UNITY_WEBGL && !UNITY_EDITOR
        string probe = Marshal.PtrToStringUTF8(FD_GetRedirectProbe());
        if (!string.IsNullOrEmpty(probe))
        {
            Debug.Log("TEST MODE: opening the local redirect probe instead (same query).");
            Application.OpenURL(probe + url.Substring(url.IndexOf('?')));
        }
#endif
#else
        Debug.Log("Redirecting to survey URL: " + SurveyCompletionEndpoint + "?surveyID=" + DescribeId(surveyID) + "&userID=" + DescribeId(userID) + "&status=" + status);
        Application.OpenURL(url);
#endif
        return true;
    }

}
