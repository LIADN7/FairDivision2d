using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Entry identity check (owner-approved behaviour, 2026-12-17). It is always the same complete game: survey participants
// and independent visitors both play the practice, all six real rounds and the results flow. This component only
// decides, once per page session and before any research room is joined, whether the client is an identified survey
// participant (both surveyID and userID valid) or a visitor who must choose.
//
//  * Both identifiers valid (the normal survey case): nothing is shown, nothing changes.
//  * One or both missing: after a short bounded recovery (re-reads of the page at 0 / 0.5 / 1.5 / 3 s, via the existing
//    Config.CaptureFromPage) a small Hebrew dialog explains the two ways forward:
//      - "המשך למשחק רגיל": Config.ChooseRegularPlay(). The complete game follows, with no survey return and no survey
//        payment promise; the status is frozen for the session (later page reads are ignored).
//      - "בדיקה חוזרת של פרטי ההשתתפות": one more existing capture. Both identifiers found -> the dialog closes and the
//        survey flow is unchanged; otherwise the dialog stays (with a short note).
//  * No identifier is ever generated or substituted, and identifiers of two players are never combined (the existing
//    Config.CaptureSurveyIds rules apply). No Photon room is joined while the dialog waits: it is a modal overlay and
//    Launcher.Create*Game1 also ask MayJoinRoom() first.
// The dialog is built at runtime on its own overlay canvas (no scene or prefab edit); the Hebrew font is the one the
// lobby already uses (found among the loaded TMP texts). Text is one single-line object per sentence, because TMP's
// right-to-left mode reverses a whole string and would scramble wrapped lines.
public class IdentityEntryGate : MonoBehaviour
{
    private static IdentityEntryGate inst;

    // Recovery schedule (seconds after the lobby starts). Bounded: four reads, then the dialog decides.
    private static readonly float[] RecoveryReads = { 0f, 0.5f, 1.5f, 3f };

    private const string TitleRTL = "לא התקבלו פרטי השתתפות בסקר";
    private const string Line1RTL = "אם הגעתם מהסקר, פתחו שוב את המשחק דרך הקישור האישי שקיבלתם.";
    private const string Line2RTL = "אם אתם מבקרים עצמאיים, אפשר להמשיך ולשחק את המשחק המלא.";
    private const string Line3RTL = "במשחק רגיל אין שיוך לסקר ואין מעבר חזרה אליו.";
    private const string RetryFailedRTL = "עדיין לא התקבלו פרטי השתתפות.";
    private const string ContinueLabelRTL = "המשך למשחק רגיל";
    private const string RetryLabelRTL = "בדיקה חוזרת של פרטי ההשתתפות";

    private GameObject root;
    private TextMeshProUGUI feedback;
    private bool dialogOpen;
    private bool recoveryDone;
    private Coroutine recovery;

    // True while the dialog waits for the player's decision: no room may be joined.
    public static bool IsAwaitingDecision => inst != null && inst.dialogOpen;

    // Called by Launcher.Start (MainScene). Safe to call on every lobby load: a decided session is left alone.
    public static void Begin()
    {
        // Config may not have run its own Start yet (script order differs between the Editor and the player): the
        // recovery coroutine waits for it, so "no Config yet" is not "no decision needed".
        if (Config.inst != null && !NeedsDecision())
        {
            return;
        }
        if (inst == null)
        {
            inst = new GameObject("IdentityEntryGate").AddComponent<IdentityEntryGate>();
        }
        inst.StartRecovery();
    }

    // Launcher.Create*Game1 ask before joining a room. False = a decision is still needed (the dialog is opened).
    public static bool MayJoinRoom()
    {
        if (!NeedsDecision())
        {
            return true;
        }
        if (inst == null)
        {
            inst = new GameObject("IdentityEntryGate").AddComponent<IdentityEntryGate>();
        }
        inst.OpenDialogNow();
        return false;
    }

    private static bool NeedsDecision()
    {
        Config config = Config.inst;
        if (config == null)
        {
            return false; // no identity infrastructure in this scene setup: behave as before
        }
        return !config.HasSurveyIds() && !config.RegularPlayChosen;
    }

    private void OnDestroy()
    {
        if (inst == this)
        {
            inst = null;
        }
    }

    private void StartRecovery()
    {
        if (recovery != null || recoveryDone || dialogOpen)
        {
            return;
        }
        recovery = StartCoroutine(RecoverThenDecide());
    }

    private IEnumerator RecoverThenDecide()
    {
        float waited = 0f;
        while (Config.inst == null && waited < 5f)
        {
            yield return null; // Config.Start has not run yet
            waited += Time.unscaledDeltaTime;
        }
        float elapsed = 0f;
        for (int i = 0; i < RecoveryReads.Length; i++)
        {
            float wait = RecoveryReads[i] - elapsed;
            if (wait > 0f)
            {
                yield return new WaitForSecondsRealtime(wait);
                elapsed = RecoveryReads[i];
            }
            if (!NeedsDecision())
            {
                break;
            }
            Config.inst.CaptureFromPage("entry-gate");
            if (!NeedsDecision())
            {
                break;
            }
        }
        recoveryDone = true;
        recovery = null;
        if (NeedsDecision())
        {
            Debug.Log("IDENTITY GATE: identifiers missing after the bounded recovery - dialog shown (no room joined)");
            OpenDialogNow();
        }
        else
        {
            Debug.Log("IDENTITY GATE: no dialog needed (identifiers complete or regular play already chosen)");
        }
    }

    private void OpenDialogNow()
    {
        if (dialogOpen)
        {
            return;
        }
        if (recovery != null)
        {
            StopCoroutine(recovery);
            recovery = null;
        }
        if (root == null)
        {
            BuildDialog();
        }
        if (feedback != null)
        {
            feedback.text = "";
        }
        root.SetActive(true);
        dialogOpen = true;
    }

    private void CloseDialog()
    {
        dialogOpen = false;
        if (root != null)
        {
            root.SetActive(false);
        }
    }

    private void OnContinueRegular()
    {
        if (Config.inst != null)
        {
            Config.inst.ChooseRegularPlay();
        }
        if (Config.inst != null && Config.inst.HasSurveyIds())
        {
            // Identifiers arrived in the meantime: the participant stays a survey participant.
            Debug.Log("IDENTITY GATE: identifiers became complete - survey flow, no regular play");
        }
        CloseDialog();
    }

    private void OnRetry()
    {
        bool complete = Config.inst != null && Config.inst.CaptureFromPage("entry-retry");
        if (complete)
        {
            Debug.Log("IDENTITY GATE: retry recovered both identifiers - survey flow");
            CloseDialog();
        }
        else
        {
            Debug.Log("IDENTITY GATE: retry found no complete identifiers - dialog stays");
            if (feedback != null)
            {
                feedback.text = RetryFailedRTL;
            }
        }
    }

    // ------------------------------------------------------------------------------------------ UI (runtime built)

    private static TMP_FontAsset FindHebrewFont()
    {
        if (GameSessionDialogs.Instance != null)
        {
            foreach (TMP_Text text in GameSessionDialogs.Instance.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.font != null && text.font.HasCharacter('א'))
                {
                    return text.font;
                }
            }
        }
        foreach (TMP_Text text in Resources.FindObjectsOfTypeAll<TMP_Text>())
        {
            if (text.font != null && text.font.HasCharacter('א'))
            {
                return text.font;
            }
        }
        Debug.LogWarning("IDENTITY GATE: no Hebrew font found among the loaded texts; using the default font");
        return TMP_Settings.defaultFontAsset;
    }

    private void BuildDialog()
    {
        TMP_FontAsset font = FindHebrewFont();
        Material white = null;
        if (font != null && font.material != null)
        {
            // The shared Hebrew material has a green face colour that tints every colour (PROJECT_CONTEXT 17): a runtime
            // copy with a white face shows the colours as set. No asset is changed.
            white = new Material(font.material);
            white.SetColor(ShaderUtilities.ID_FaceColor, Color.white);
        }

        root = new GameObject("IdentityEntryDialog", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500; // above the lobby and the loading screen
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // Full-screen dim: also blocks every click behind the dialog (modal).
        RectTransform dim = NewRect("Dim", root.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image dimImage = dim.gameObject.AddComponent<Image>();
        dimImage.color = new Color(0f, 0f, 0f, 0.6f);
        dimImage.raycastTarget = true;

        RectTransform panel = NewRect("Panel", dim, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 560f));
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0.10f, 0.13f, 0.18f, 0.98f);

        float width = 980f;
        AddText(panel, "Title", TitleRTL, font, white, 50f, new Vector2(0f, 210f), new Vector2(width, 70f), Color.white, FontStyles.Bold);
        AddText(panel, "Line1", Line1RTL, font, white, 32f, new Vector2(0f, 120f), new Vector2(width, 50f), new Color(0.92f, 0.94f, 0.97f));
        AddText(panel, "Line2", Line2RTL, font, white, 32f, new Vector2(0f, 62f), new Vector2(width, 50f), new Color(0.92f, 0.94f, 0.97f));
        AddText(panel, "Line3", Line3RTL, font, white, 28f, new Vector2(0f, 8f), new Vector2(width, 44f), new Color(0.70f, 0.76f, 0.84f));
        feedback = AddText(panel, "Feedback", "", font, white, 28f, new Vector2(0f, -45f), new Vector2(width, 44f), new Color(1f, 0.75f, 0.35f));

        AddButton(panel, "ContinueButton", ContinueLabelRTL, font, white, new Vector2(0f, -120f), new Vector2(700f, 76f),
            new Color(0.20f, 0.62f, 0.78f), OnContinueRegular);
        AddButton(panel, "RetryButton", RetryLabelRTL, font, white, new Vector2(0f, -212f), new Vector2(700f, 66f),
            new Color(0.27f, 0.32f, 0.40f), OnRetry);
        root.SetActive(false);
    }

    private static RectTransform NewRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPosition, Vector2 sizeDelta)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = sizeDelta;
        return rect;
    }

    private static TextMeshProUGUI AddText(Transform parent, string name, string text, TMP_FontAsset font, Material material, float size,
        Vector2 position, Vector2 box, Color color, FontStyles style = FontStyles.Normal)
    {
        RectTransform rect = NewRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, box);
        TextMeshProUGUI tmp = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        if (material != null) tmp.fontSharedMaterial = material;
        tmp.isRightToLeftText = true;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.enableAutoSizing = true; // never wraps: a longer line shrinks instead
        tmp.fontSizeMin = 18f;
        tmp.fontSizeMax = size;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void AddButton(Transform parent, string name, string label, TMP_FontAsset font, Material material, Vector2 position,
        Vector2 size, Color color, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = NewRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        button.colors = colors;
        button.onClick.AddListener(onClick);
        AddText(rect, "Label", label, font, material, 34f, Vector2.zero, size - new Vector2(40f, 10f), Color.white, FontStyles.Bold);
    }
}
