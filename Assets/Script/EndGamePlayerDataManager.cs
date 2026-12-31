using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EndGamePlayerDataManager : MonoBehaviour
{
    public InputField nameInput;
    public InputField emailInput;
    public InputField phoneInput;
    public InputField idInput;
    public Text winningsText;
    public  TextMeshProUGUI     winningsTextRTL   ;
    // Display only (UX-010): how the reward was chosen, and which round when that round's result is really in RandArrays.
    public TextMeshProUGUI rewardInfoRTL;
    // Display only (game-feel Stage 4): optional highlighted line for the selected round. When assigned, the round
    // sentence moves here (same text) and rewardInfoRTL keeps the explanation; when not assigned, both stay in rewardInfoRTL.
    public TextMeshProUGUI selectedRoundRTL;
    public GameObject selectedRoundPlate;
    // Presentation only: switches the reward amount on the end screen on or off. The reward, the payment round, the saved
    // records and the survey return are identical in both settings. When hidden, the amount card is switched off (it carries
    // no logic) and the groups above and below it move together to close the gap.
    [Header("Reward amount")]
    [SerializeField] private bool showRewardAmount = false;
    [SerializeField] private GameObject rewardAmountCard;
    [SerializeField] private RectTransform[] aboveRewardCard;
    [SerializeField] private RectTransform[] belowRewardCard;
    [SerializeField] private float hiddenAmountShift = 64f;
    [Header("Buttons and save status")]
    public Button submit;
    public TMP_Text errorText;
    // Two-step completion (Cloud Save & data integrity batch, owner-approved). Step A: the existing Submit button saves
    // the final record and waits for every research record of the run. Step B: after a confirmed save, a separate,
    // user-initiated button returns to the survey. Nothing navigates automatically.
    public TextMeshProUGUI saveStatusRTL;  // saving / saved / failed line under the buttons (no raycast target)
    public Button returnToSurveyButton;    // hidden until the save is confirmed; never saves anything
    [SerializeField] private Color saveStatusColor = Color.white;
    [SerializeField] private Color saveSucceededColor = Color.white;
    [SerializeField] private Color saveFailedColor = new Color(1f, 0.72f, 0.66f, 1f);

    private const string savingRTL = "שומרים את הנתונים...";
    private const string savedRTL = "הנתונים נשמרו בהצלחה.";
    private const string saveFailedRTL = "השמירה נכשלה. בדקו את החיבור לאינטרנט ולחצו שוב על \"שלח\".";
    // Shown instead when a round record was never collected (or conflicted): pressing Save again cannot repair it.
    private const string saveIncompleteRTL = "חסרים נתונים מאחד הסבבים ולא ניתן להשלים את השמירה. אנא פנו לצוות המחקר.";
    // Final readiness batch: shown after a confirmed save when the game URL carried no valid survey identifiers. The
    // return button then stays hidden, so placeholder IDs are never reported to the survey panel.
    private const string regularPlayEndRTL = "המשחק הסתיים כמשחק רגיל, ללא שיוך לסקר וללא מעבר חזרה אליו.";
    // Regular play (independent visitor, chose it at the entry check): the same screen and the same numbers, with neutral
    // result wording instead of the research payment wording. Survey participants keep the original texts untouched.
    private const string regularRewardTitleRTL = "התוצאה שלכם";
    private const string regularRewardInfoRTL = "התוצאה חושבה לפי סבב אחד שנבחר באקראי.";
    private const string regularRoundLineFormatRTL = "סבב {0} נבחר לחישוב התוצאה.";
    private const string surveyIdsMissingRTL = "לא התקבלו פרטי הזיהוי מהסקר, ולכן לא ניתן לחזור לסקר מכאן. אנא פנו לצוות המחקר.";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private const string returnUnavailableTestRTL = "מצב בדיקה: המעבר לסקר אינו זמין.";
#endif

    private bool saveInProgress = false;
    private bool saveSucceeded = false;
    private bool returnStarted = false;

    private void Start()
    {
        // The game is over and both players have left the room: release the Photon connection, so a tab that stays open on
        // this screen does not use one of the plan's concurrent connections. Saving uses Unity Cloud Save, not Photon.
        if (PhotonNetwork.IsConnected)
        {
            PhotonNetwork.Disconnect();
        }
        ApplyRewardAmountVisibility();
        if (errorText != null) errorText.text = "";
        if (saveStatusRTL != null)
        {
            saveStatusRTL.raycastTarget = false;
            saveStatusRTL.text = "";
        }
        if (returnToSurveyButton != null)
        {
            returnToSurveyButton.gameObject.SetActive(false);
        }
        if (Config.inst != null)
        {
            Config.inst.CaptureFromPage("end-screen"); // survey identifiers: checkpoint before the final flow (capture-once)
        }
        LoadPlayerData();
        ApplyRegularPlayWording();
    }

    private void ApplyRewardAmountVisibility()
    {
        if (showRewardAmount || rewardAmountCard == null)
        {
            return; // the scene as laid out
        }
        rewardAmountCard.SetActive(false);
        MoveVertically(aboveRewardCard, -hiddenAmountShift);
        MoveVertically(belowRewardCard, hiddenAmountShift);
    }

    private static void MoveVertically(RectTransform[] group, float offset)
    {
        foreach (RectTransform rect in group)
        {
            if (rect != null)
            {
                rect.anchoredPosition += new Vector2(0f, offset);
            }
        }
    }

    // Display only. True when the participant chose regular play at the entry check (Config.RegularPlayChosen is set
    // only when the survey identifiers are incomplete, so an identified survey participant can never be here).
    private static bool IsRegularPlay()
    {
        return Config.inst != null && Config.inst.RegularPlayChosen;
    }

    // The static scene texts are found by object name (no scene edit): the card title and the four-line instruction.
    // Calculations, stored values and the displayed amount are not touched.
    private void ApplyRegularPlayWording()
    {
        if (!IsRegularPlay())
        {
            return;
        }
        foreach (TMP_Text text in FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (text.gameObject.name == "RewardTitleRTL")
            {
                text.text = regularRewardTitleRTL;
            }
            else if (text.gameObject.name == "Explation")
            {
                // Drop only the line that promises the payment ("ולקבל את התגמול שלכם."); the other lines stay verbatim.
                string[] lines = text.text.Split('\n');
                System.Collections.Generic.List<string> kept = new System.Collections.Generic.List<string>();
                foreach (string line in lines)
                {
                    if (!line.Contains("התגמול"))
                    {
                        kept.Add(line);
                    }
                }
                text.text = string.Join("\n", kept);
            }
        }
    }

    private void LoadPlayerData()
    {
        if (PlayerData.inst != null)
        {
            // Old personal info loading (kept in comment for future reference):
            if (nameInput != null) nameInput.text = PlayerData.inst.Name;
            // if (emailInput != null) emailInput.text = PlayerData.inst.Email;
            // if (phoneInput != null) phoneInput.text = PlayerData.inst.PhoneNumber;
            // if (idInput != null) idInput.text = PlayerData.inst.ID;

            this.SetWinnings(PlayerData.inst.GetNormalizeWinning(), PlayerData.inst.GetRandIndex());
        }
        else
        {
            Debug.LogError("PlayerData instance not found!");
        }
    }

    public void SetWinnings(float amount, int roundIndex = 0)
    {
        if (winningsText != null)
        {
            winningsText.text = $"You won: {amount} ₪ from round " + (roundIndex + 1);
        }
        // Display only: the stored and redirected amount stays the unrounded PlayerData value.
        if (winningsTextRTL != null)
        {
            winningsTextRTL.text = Manager.PrepareRtlNote(FormatRewardAmount(amount) + " ₪");
        }
        if (rewardInfoRTL != null)
        {
            bool regular = IsRegularPlay();
            string info = regular ? regularRewardInfoRTL : "התגמול חושב לפי סבב אחד שנבחר באקראי.";
            // roundIndex is the 0-based RandArrays index drawn by the master (0-5 = real rounds 1-6; practice is never added).
            bool roundIsKnown = RandArrays.inst != null && roundIndex >= 0 && roundIndex < RandArrays.inst.GetSize();
            string roundLine = regular ? string.Format(regularRoundLineFormatRTL, roundIndex + 1) : "סבב " + (roundIndex + 1) + " נבחר לחישוב התגמול.";
            if (selectedRoundRTL != null)
            {
                selectedRoundRTL.text = roundIsKnown ? Manager.PrepareRtlNote(roundLine) : "";
                if (selectedRoundPlate != null)
                {
                    selectedRoundPlate.SetActive(roundIsKnown);
                }
            }
            else if (roundIsKnown)
            {
                info += "\n" + roundLine;
            }
            rewardInfoRTL.text = Manager.PrepareRtlNote(info);
        }
    }

    // Display only: at most two decimals ("30", "37.50", "41.12"); the value itself is not changed.
    private static string FormatRewardAmount(float amount)
    {
        string text = amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        return text.EndsWith(".00") ? text.Substring(0, text.Length - 3) : text;
    }

    // Step A - Save (button OnClick -> HideInputFields, keyboard Submit, direct calls). One submission at a time (A1
    // guard extended): while saving, and after a confirmed save, further presses are ignored. On failure the button is
    // enabled again for a manual retry, which reuses the same final record (same reward, same payment round) and retries
    // only the records that are not yet confirmed. No redirect here.
    public void OnFinishButtonClicked()
    {
        if (saveInProgress || saveSucceeded)
        {
            return;
        }
        _ = SaveAndShowResultAsync();
    }

    private async Task SaveAndShowResultAsync()
    {
        saveInProgress = true;
        if (submit != null)
        {
            submit.interactable = false; // existing disabled look while saving
        }
        SetSaveStatus(savingRTL, saveStatusColor);
        if (Config.inst != null)
        {
            Config.inst.CaptureFromPage("final-save"); // before the final record is built: it carries the survey IDs
        }

        bool saved = false;
        try
        {
            if (PlayerData.inst != null)
            {
                saved = await PlayerData.inst.SaveFinalRecordAsync();
            }
            else
            {
                Debug.LogError("PlayerData instance not found - nothing to save");
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError("SAVE: final submission failed: " + ex.Message);
            saved = false;
        }
        saveInProgress = false;
        if (this == null)
        {
            return; // the scene was left while saving; the queue keeps the records' state
        }

        if (saved)
        {
            saveSucceeded = true;
            ShowSaved();
        }
        else
        {
            // Same failure state as before (no success, no return button, Save enabled for a manual retry, which still
            // saves any record that is not confirmed yet). Only the explanation differs when rounds are missing.
            SetSaveStatus(ExperimentRun.RoundsComplete ? saveFailedRTL : saveIncompleteRTL, saveFailedColor);
            if (submit != null)
            {
                submit.interactable = true; // manual retry
            }
        }
    }

    private void ShowSaved()
    {
        if (submit != null)
        {
            submit.gameObject.SetActive(false);
        }
        string status = savedRTL;
        if (Config.inst != null && !Config.inst.HasSurveyIds())
        {
            Config.inst.CaptureFromPage("save-confirmed"); // last chance before the return button is decided
        }
        bool hasSurveyIds = Config.inst != null && Config.inst.HasSurveyIds();
        if (!hasSurveyIds)
        {
            // No valid survey identifiers: no return button (the data is saved; the research team matches the run by
            // its saved records). Same behaviour in test mode and in participant builds.
            if (returnToSurveyButton != null)
            {
                returnToSurveyButton.gameObject.SetActive(false);
            }
            status += "\n" + (Config.inst != null && Config.inst.RegularPlayChosen ? regularPlayEndRTL : surveyIdsMissingRTL);
        }
        else if (returnToSurveyButton != null)
        {
            returnToSurveyButton.gameObject.SetActive(true);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Test mode never reports to the survey panel (Config.RedirectToSurvey is suppressed): shown as unavailable.
            // The suppressed redirect still logs the would-be completion URL once, for verification.
            if (Config.RedirectProbeActive)
            {
                // Test page asked for the local redirect probe: the button stays usable, so that a real click (a user
                // gesture) exercises the browser's navigation path; the probe is local, never the survey panel.
                returnToSurveyButton.interactable = true;
            }
            else
            {
                returnToSurveyButton.interactable = false;
                status += "\n" + returnUnavailableTestRTL;
                Config.inst.RedirectToSurvey(PlayerData.inst != null ? PlayerData.inst.GetNormalizeWinning() : 0f);
            }
#endif
        }
        SetSaveStatus(status, saveSucceededColor);
    }

    // Step B - return to the survey: a separate click, only after a confirmed save, at most once per EndGameFlow visit.
    // Uses Config.RedirectToSurvey (surveyID, userID and status only; suppressed in test mode; refused without valid
    // survey identifiers). It never triggers a Cloud Save write.
    public void OnReturnToSurveyClicked()
    {
        if (!saveSucceeded || returnStarted)
        {
            return;
        }
        returnStarted = true;
        if (returnToSurveyButton != null)
        {
            returnToSurveyButton.interactable = false;
        }
        float winnings = PlayerData.inst != null ? PlayerData.inst.GetNormalizeWinning() : 0f;
        if (Config.inst != null)
        {
            if (!Config.inst.RedirectToSurvey(winnings))
            {
                SetSaveStatus(savedRTL + "\n" + surveyIdsMissingRTL, saveSucceededColor);
            }
        }
        else
        {
            Debug.LogError("Config instance not found for redirect!");
        }
    }

    private void SetSaveStatus(string text, Color color)
    {
        if (saveStatusRTL == null)
        {
            return;
        }
        saveStatusRTL.text = Manager.PrepareRtlNote(text);
        saveStatusRTL.color = color;
    }

    // Maintained for backward compatibility if wired up to UI Button in scene Inspector
    public void HideInputFields()
    {
        OnFinishButtonClicked();
    }

    /*
    // Legacy validation & saving logic kept in comments for potential future use:
    
    public void OldHideInputFieldsValidation()
    {
        string name = nameInput != null ? nameInput.text.Trim() : "";
        string email = emailInput != null ? emailInput.text.Trim() : "";
        string phone = phoneInput != null ? phoneInput.text.Trim() : "";
        string id = idInput != null ? idInput.text.Trim() : "";

        if (string.IsNullOrEmpty(name))
        {
            ShowError("Please enter your full name.");
            return;
        }

        if (!IsValidEmail(email))
        {
            ShowError("Invalid email format.");
            return;
        }

        if (!IsValidPhone(phone))
        {
            ShowError("Phone must start with 05 and contain exactly 10 digits.");
            return;
        }

        if (!IsValidID(id))
        {
            ShowError("ID must be exactly 9 digits.");
            return;
        }

        if (PlayerData.inst != null)
        {
            PlayerData.inst.Name = name;
            PlayerData.inst.Email = email;
            PlayerData.inst.PhoneNumber = phone;
            PlayerData.inst.ID = id;
            PlayerData.inst.SaveDatabaseAsync();
        }
    }

    private void ShowError(string message)
    {
        if (errorText != null)
        {
            errorText.text = message;
            errorText.color = Color.red;
            StartCoroutine(ClearErrorAfterDelay(3f));
        }
    }

    private IEnumerator ClearErrorAfterDelay(float seconds)
    {
        yield return new WaitForSeconds(seconds);
        if (errorText != null) errorText.text = "";
    }

    private bool IsValidEmail(string email)
    {
        return email.Contains("@") && email.Contains(".") && email.IndexOf("@") < email.LastIndexOf(".");
    }

    private bool IsValidPhone(string phone)
    {
        return phone.Length == 10 && phone.StartsWith("05") && long.TryParse(phone, out _);
    }

    private bool IsValidID(string id)
    {
        return id.Length == 9 && long.TryParse(id, out _);
    }
    */
}
