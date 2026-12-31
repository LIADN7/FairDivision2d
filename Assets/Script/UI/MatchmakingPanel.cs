using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Display only: the lobby's waiting card. Shows that another player is being searched for (with a cancel button), that one
// was found, or that the search ended without a match (with retry and exit). Launcher decides what is shown and what the
// buttons do. Every text is one right-to-left line per object, because TMP's right-to-left mode cannot wrap safely.
public class MatchmakingPanel : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI titleRTL;
    [SerializeField] private TextMeshProUGUI line1RTL;
    [SerializeField] private TextMeshProUGUI line2RTL;
    [SerializeField] private GameObject loadingDots;
    [SerializeField] private Button primaryButton;   // retry (right)
    [SerializeField] private TextMeshProUGUI primaryLabelRTL;
    [SerializeField] private Button secondaryButton; // cancel (centred) or exit (left)
    [SerializeField] private TextMeshProUGUI secondaryLabelRTL;
    [SerializeField] private float secondaryOffsetX = -110f; // position of the exit button when both buttons are shown

    private const string SearchingTitle = "מחפשים עבורכם שחקן נוסף";
    private const string SearchingLine1 = "המשחק יתחיל אוטומטית כשיימצא שחקן.";
    private const string SearchingLine2 = "השאירו את החלון הזה פתוח וגלוי על המסך.";
    private const string CancelLabel = "ביטול";
    private const string FoundTitle = "נמצא שחקן נוסף!";
    private const string FoundLine1 = "המשחק מתחיל...";
    private const string NotStartedLine1 = "המשחק עדיין לא התחיל.";
    private const string TimedOutTitle = "לא נמצא כרגע שחקן נוסף";
    private const string TimedOutLine2 = "אפשר להמשיך לחפש או לצאת למסך הראשי.";
    private const string FailedTitle = "לא הצלחנו להתחבר לשרת המשחק";
    private const string FailedLine2 = "בדקו את החיבור לאינטרנט ונסו שוב.";
    private const string ServerFullTitle = "שרת המשחק עמוס כרגע";
    private const string ServerFullLine2 = "נסו שוב בעוד כמה דקות.";
    private const string SearchAgainLabel = "חיפוש נוסף";
    private const string TryAgainLabel = "ניסיון נוסף";
    private const string ExitLabel = "יציאה";

    private Action onPrimary;
    private Action onSecondary;

    private void Awake()
    {
        primaryButton.onClick.AddListener(() => onPrimary?.Invoke());
        secondaryButton.onClick.AddListener(() => onSecondary?.Invoke());
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void ShowSearching(Action cancel)
    {
        Show(SearchingTitle, SearchingLine1, SearchingLine2, true, null, null, CancelLabel, cancel);
    }

    public void ShowMatchFound()
    {
        Show(FoundTitle, FoundLine1, "", true, null, null, null, null);
    }

    public void ShowEnded(MatchmakingFlow.Outcome outcome, Action retry, Action exit)
    {
        switch (outcome)
        {
            case MatchmakingFlow.Outcome.TimedOut:
                Show(TimedOutTitle, NotStartedLine1, TimedOutLine2, false, SearchAgainLabel, retry, ExitLabel, exit);
                break;
            case MatchmakingFlow.Outcome.ServerFull:
                Show(ServerFullTitle, NotStartedLine1, ServerFullLine2, false, TryAgainLabel, retry, ExitLabel, exit);
                break;
            default:
                Show(FailedTitle, NotStartedLine1, FailedLine2, false, TryAgainLabel, retry, ExitLabel, exit);
                break;
        }
    }

    private void Show(string title, string line1, string line2, bool busy, string primary, Action primaryAction,
        string secondary, Action secondaryAction)
    {
        titleRTL.text = title;
        line1RTL.text = line1;
        line2RTL.text = line2;
        loadingDots.SetActive(busy);
        onPrimary = primaryAction;
        onSecondary = secondaryAction;
        primaryButton.gameObject.SetActive(primary != null);
        primaryLabelRTL.text = primary ?? "";
        secondaryButton.gameObject.SetActive(secondary != null);
        secondaryLabelRTL.text = secondary ?? "";
        RectTransform rect = (RectTransform)secondaryButton.transform;
        rect.anchoredPosition = new Vector2(primary != null ? secondaryOffsetX : 0f, rect.anchoredPosition.y);
        gameObject.SetActive(true);
    }
}
