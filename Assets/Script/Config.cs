
using System;
using System.Linq.Expressions;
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

    // Capture-once: each identifier is set from the first valid value read during the session and is never replaced
    // afterwards (a later failed or partial read cannot turn a valid ID back into a placeholder). Values are kept
    // exactly as received. Returns true when both identifiers are valid after the call.
    public bool CaptureSurveyIds(string incomingSurveyID, string incomingUserID)
    {
        if (!IsValidSurveyId(surveyID) && IsValidSurveyId(incomingSurveyID))
        {
            surveyID = incomingSurveyID;
        }
        if (!IsValidSurveyId(userID) && IsValidSurveyId(incomingUserID))
        {
            userID = incomingUserID;
        }
        return HasSurveyIds();
    }

    // Completion URL expected by the survey panel: surveyID, userID and status only (the panel accepts no winnings
    // parameter; the reward is delivered separately from the saved final records). Both IDs are URL-encoded.
    public string BuildSurveyRedirectUrl(bool isFinish = true)
    {
        string status = isFinish ? "finish" : "filterout";
        return SurveyCompletionEndpoint + "?surveyID=" + Uri.EscapeDataString(surveyID ?? "")
            + "&userID=" + Uri.EscapeDataString(userID ?? "") + "&status=" + status;
    }

    // Opens the survey completion page. The winnings argument is kept for existing callers only: the reward is
    // calculated, shown and saved exactly as before, but it is no longer sent in the URL. Returns false, and opens
    // nothing, when the session has no valid survey identifiers (placeholders are never reported to the panel).
    public bool RedirectToSurvey(float winnings = 0f, bool isFinish = true)
    {
        string status = isFinish ? "finish" : "filterout";
        if (!HasSurveyIds())
        {
            Debug.LogWarning("Survey redirect not sent: the game URL carried no valid survey identifiers (status=" + status + ").");
            return false;
        }
        string url = BuildSurveyRedirectUrl(isFinish);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Test isolation: never report a test session to the survey panel. The would-be URL is logged for verification.
        Debug.Log("TEST MODE: survey redirect suppressed (status=" + status + "). Would open: " + url);
#else
        Debug.Log("Redirecting to survey URL: " + url);
        Application.OpenURL(url);
#endif
        return true;
    }

}
