
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;


public class Manager : MonoBehaviour
{

    [SerializeField] protected int numOfStatus = 2;
    [SerializeField] protected GameObject viewAfterCut;
    [SerializeField] protected GameObject viewTotalValueEndGame;
    [SerializeField] protected GameObject SeeOtherPlayerBT;
    [SerializeField] public GameObject cutBt;
    [SerializeField] public GameObject chatView;
    [SerializeField] private Toggle isAgreedToggle;
    [SerializeField] protected GameObject HomeButton;
    [SerializeField] protected GameObject NextButton;
    [SerializeField] protected Text textEndGameStatus;
    // Final readiness batch (display only): optional Hebrew round-result label (TMP, Right To Left). When assigned it
    // shows "סך הכול קיבלתם: X%" instead of the legacy English "You get total" text, in practice and real rounds alike.
    [SerializeField] protected TextMeshProUGUI textEndGameStatusRTL;
    [SerializeField] protected Text textNote;
    [SerializeField] protected TextMeshProUGUI textNoteRTL;
    // Display only (UX-012): whose valuation the map shading and readouts show. The plate sits above the cut readouts
    // (under ViewItems, so the Help Page hides it) and is shown exactly while the see-other toggle is (Info, before the own cut).
    [SerializeField] protected Image valueOwnerPlate;
    [SerializeField] protected TextMeshProUGUI valueOwnerRTL;
    private const string ownValuesLabelRTL = "מוצגים הערכים שלכם";
    private const string otherValuesLabelRTL = "מוצגים הערכים של השחקן השני";
    // Display only: the map legend title names whose square values the shading shows (same state as the plate).
    [SerializeField] protected TextMeshProUGUI legendTitleRTL;
    private const string ownLegendTitleRTL = "שווי המשבצת עבורכם";
    private const string otherLegendTitleRTL = "שווי המשבצת עבור השחקן השני";
    private static readonly Color ownValuesPlateColor = new Color(0.08f, 0.13f, 0.26f, 0.92f);
    // Visual polish: deep red of the opponent-map mode, opaque so the plate's light border does not show through it.
    private static readonly Color otherValuesPlateColor = new Color(0.48f, 0.07f, 0.10f, 1f);
    // Display only (UX clarity batch): while the other player's values are shown, a frame marks the map box and the
    // see-other toggle's label turns white on its (existing) red fill. Same state as the plate; gates nothing.
    // Optional: left empty in scenes without the Info feature (practice), where nothing changes.
    [SerializeField] protected GameObject otherMapFrame;
    [SerializeField] protected TextMeshProUGUI seeOtherLabelRTL;
    [SerializeField] protected Color seeOtherActiveLabelColor = Color.white;
    // Display only (supervisor-approved wording, 2026-11-27): the toggle names what one click does next. Text only;
    // when the toggle exists, what it shows and CountPlayerSeeOther are unchanged. Practice leaves seeOtherLabelRTL empty.
    private const string seeOtherShowLabelRTL = "הצג את ערכי השחקן השני";
    private const string seeOtherBackLabelRTL = "חזרה לערכים שלי";
    // Visual polish: the dark-red opponent-map mode (frame glow, board dim, toggle, plate, titles) built on the fields above.
    private OpponentMapMode opponentMapMode;
    //[SerializeField] protected Text textChatAlert;
    //[SerializeField] protected SpriteRenderer backgraundStatus;
    float[] sumRGYB = { 0, 0, 0, 0 }; //GREEN, RED, YELLOW, BLUE (after cut!)

    public static Manager inst;
    private int status;
    private bool isCut = false;
    private bool isShowView = false;
    private bool isGameOver = false;

    //private GameObject[] squares;
    //public Dictionary<int, GameObject> squares = new Dictionary<int, GameObject>();




    private void Awake()
    {

        inst = this;


    }
    void Start()
    {
        // Ensure DatabaseManager exists for saving game data
        DatabaseManager.EnsureInstance();

        this.status = 0;
        this.viewAfterCut.SetActive(false);
        this.viewTotalValueEndGame.SetActive(false);
        if (!Config.inst.getSeeOtherEnable())
        {
            setAllChildFalse(this.SeeOtherPlayerBT);
        }
        this.SeeOtherPlayerBT.SetActive(Config.inst.getSeeOtherEnable());
        this.chatView.SetActive(Config.inst.getChetEnable());
        NextButton.SetActive(false);
        UpdateValueOwnerLabel();


    }

    // Update is called once per frame
    void Update()
    {
        // No keyboard input needed - line drawing handles coloring automatically
    }



    public int getStatus() { return status; }

    public bool getIsAgreedMark() { return this.isAgreedToggle.isOn; }
    public void setViewAfterCut()
    {

        this.SeeOtherPlayerBT.SetActive(false);
        this.cutBt.SetActive(false);
        UpdateValueOwnerLabel();
        this.status = 0;
        // No button reset needed - line drawing system handles this
        //backgraundStatus.color = Color.white;
        this.isCut = true;

    }

    public void setViewToChoose()
    {
        viewAfterCut.SetActive(true);

    }

    public void setSumRGYB(float[] sums) { this.sumRGYB = sums; }
    public float getSumRGYB(int i)
    {
        if (i >= 0 && i < this.sumRGYB.Length)
            return this.sumRGYB[i];
        return 0;
    }

    public float[] getAllSumRGYB()
    {
        return this.sumRGYB;
    }

    public int getIndexOfMaxSumRGYB()
    {

        int maxIndex = 0;
        float locMax = sumRGYB[maxIndex];
        for (int i = 0; i < sumRGYB.Length; i++)
        {

            if (sumRGYB[i] == 50) return -1 * i; // Dont have somting that is more then 50 and it's dosent metter what he choose
            else if (sumRGYB[maxIndex] > sumRGYB[i])
            {
                maxIndex = i;
            }
        }

        return maxIndex;
    }


    public void setEndGameLayer(float sum,bool isReelGame=true)
    {
        // Display only: one decimal. The unrounded sum is still passed to RandArrays below.
        string total = sum.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%";
        this.textEndGameStatus.text = "You get total: " + total;
        if (this.textEndGameStatusRTL != null)
        {
            this.textEndGameStatusRTL.text = PrepareRtlNote("סך הכול קיבלתם: " + total);
        }
        this.viewTotalValueEndGame.SetActive(true);
        NextButton.SetActive(true);
        this.cutBt.SetActive(false);
        if(isReelGame){
            RandArrays.inst.AddNumber(sum);

        }
        // RandArrays.inst.PrintAll();

    }

    public void setNote(float sec, string massage, bool isError, string massageRTL = "")
    {
        StartCoroutine(withSec(sec, massage, isError, massageRTL));

    }


    private IEnumerator withSec(float sec, string massage, bool isError, string massageRTL = "")
    {
        this.textNote.color = isError ? Color.red : Color.black;
        this.textNote.text = massage;
        this.textNoteRTL.color = isError ? Color.red : Color.black;
        this.textNoteRTL.text = PrepareRtlNote(massageRTL);
        SetNotePaperVisible(!string.IsNullOrEmpty(massageRTL));

        if (sec < 0)
        {
            yield return new WaitForSeconds(1);
        }
        else
        {
            yield return new WaitForSeconds(sec);
            this.textNote.text = "";
            this.textNoteRTL.text = "";
            SetNotePaperVisible(false);
        }
    }

    // Display only: the note paper (parent of both note texts) is shown only while it has something to say,
    // so an empty paper does not compete with the phase instruction. The note objects themselves stay in place.
    private void SetNotePaperVisible(bool visible)
    {
        Transform paper = this.textNoteRTL != null ? this.textNoteRTL.transform.parent : null;
        if (paper != null && paper.gameObject.activeSelf != visible)
        {
            paper.gameObject.SetActive(visible);
        }
    }

    // textNoteRTL is a TextMeshPro text with "Right To Left" enabled, which mirrors the whole string.
    // Display only: pre-reverse number runs ("50%", "30.1%") so they read left-to-right, and swap
    // brackets so they are mirrored. Single digits and Hebrew words are unaffected.
    // Also used by Player / PlayerAITutorial for the Hebrew region-button labels.
    public static string PrepareRtlNote(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }
        string numbersFixed = System.Text.RegularExpressions.Regex.Replace(text, @"[0-9]+(?:[.,][0-9]+)*%?", m =>
        {
            char[] run = m.Value.ToCharArray();
            System.Array.Reverse(run);
            return new string(run);
        });
        char[] chars = numbersFixed.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] == '(') chars[i] = ')';
            else if (chars[i] == ')') chars[i] = '(';
        }
        return new string(chars);
    }


    public void changeSeeOtherPlayerBT()
    {
        if (Config.inst.getSeeOtherEnable() && !this.isCut) // Don't allow if already cut
        {
            this.status = 0;
            // No button reset needed - line drawing system handles this
            //backgraundStatus.color = Color.white;
            Image tempSprit = this.SeeOtherPlayerBT.GetComponent<Image>();
            if (this.isShowView)
            {
                tempSprit.color = Color.white;
                this.cutBt.SetActive(!this.isCut); // Show cut button only if not cut yet
            }
            else
            {
                tempSprit.color = Color.red;
                this.cutBt.SetActive(false); // Hide cut button when viewing other player
            }
            this.isShowView = !this.isShowView;
        }

        // Hide the SeeOtherPlayerBT if cut is done
        if (this.isCut)
        {
            this.SeeOtherPlayerBT.SetActive(false);
        }
        UpdateValueOwnerLabel();
    }

    // Display only (UX-012): follows isShowView, which flips only after Player.getOtherView has redrawn the shading
    // and readouts. Gates nothing.
    private void UpdateValueOwnerLabel()
    {
        if (this.valueOwnerRTL != null)
        {
            this.valueOwnerRTL.text = this.isShowView ? otherValuesLabelRTL : ownValuesLabelRTL;
        }
        if (this.legendTitleRTL != null)
        {
            this.legendTitleRTL.text = this.isShowView ? otherLegendTitleRTL : ownLegendTitleRTL;
        }
        if (this.seeOtherLabelRTL != null)
        {
            this.seeOtherLabelRTL.text = this.isShowView ? seeOtherBackLabelRTL : seeOtherShowLabelRTL;
        }
        if (this.valueOwnerPlate != null)
        {
            this.valueOwnerPlate.color = this.isShowView ? otherValuesPlateColor : ownValuesPlateColor;
            this.valueOwnerPlate.gameObject.SetActive(this.SeeOtherPlayerBT.activeSelf && Config.inst.getSeeOtherEnable());
        }
        UpdateOtherMapIndicators();
    }

    // Display only (UX clarity batch): the frame is shown exactly while the other player's values are on the map
    // (isShowView, toggle available: Info condition, before the own cut); returning to the own view restores the
    // original look. Reads isShowView only; the toggle's rules, counter and timing are unchanged.
    // Visual polish: OpponentMapMode shows that state as one dark-red mode with a short fade (the frame stays visible
    // until its fade-out ends). Scenes without the Info feature (practice) leave the fields empty: nothing changes.
    // Wrapped: setViewAfterCut runs this before it records the cut, so a display failure must never interrupt it.
    private void UpdateOtherMapIndicators()
    {
        bool showingOther = this.isShowView && this.SeeOtherPlayerBT != null && this.SeeOtherPlayerBT.activeSelf
            && Config.inst != null && Config.inst.getSeeOtherEnable();
        try
        {
            if (this.opponentMapMode == null && (this.otherMapFrame != null || this.seeOtherLabelRTL != null))
            {
                this.opponentMapMode = new OpponentMapMode(this, new OpponentMapMode.Parts
                {
                    frame = this.otherMapFrame,
                    toggle = this.SeeOtherPlayerBT != null ? this.SeeOtherPlayerBT.GetComponent<Image>() : null,
                    toggleLabel = this.seeOtherLabelRTL,
                    toggleLabelActive = this.seeOtherActiveLabelColor,
                    plate = this.valueOwnerPlate,
                    plateOwn = ownValuesPlateColor,
                    plateOther = otherValuesPlateColor,
                    legendTitle = this.legendTitleRTL,
                });
            }
            if (this.opponentMapMode != null)
            {
                this.opponentMapMode.Set(showingOther);
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("GAMEFEEL: opponent-map mode display failed: " + ex.Message);
            if (this.otherMapFrame != null && this.otherMapFrame.activeSelf != showingOther)
            {
                this.otherMapFrame.SetActive(showingOther); // plain fallback: the frame still marks the state
            }
        }
    }


    public void initialSeeOtherPlayerBT()
    {
        // Only activate if see other is enabled AND cut hasn't been done yet
        this.SeeOtherPlayerBT.SetActive(Config.inst.getSeeOtherEnable() && !this.isCut);
        //backgraundStatus.color = Color.white;
        // No button reset needed - line drawing system handles this
        this.isShowView = false;
        if (this.SeeOtherPlayerBT.activeInHierarchy)
        {
            Image tempSprit = this.SeeOtherPlayerBT.GetComponent<Image>();
            tempSprit.color = Color.white;
        }
        UpdateValueOwnerLabel();
    }


    // Legacy function - no longer needed with line drawing system


    public bool getIsShowView()
    {
        return this.isShowView;
    }

    public bool getIsCut()
    {
        return this.isCut;
    }

    // Legacy function - no longer needed with line drawing system


    public void setAllChildFalse(GameObject obj)
    {

        Image im = obj.GetComponent<Image>();
        if (im != null)
        {
            im.enabled = false;
        }
        Transform parentTransform = obj.transform; // Assuming this script is attached to the parent GameObject

        // Loop through all child objects
        for (int i = 0; i < parentTransform.childCount; i++)
        {
            // Get the child GameObject at index 'i' and set active to false
            parentTransform.GetChild(i).gameObject.SetActive(false);
        }
    }

    public void NextSceneClick()
    {
        NextButton.SetActive(false);
    }
}
