using TMPro;
using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A set of world buttons acting on the local player's own kit:
    /// the start station by a course (a main page, a settings page, a sound page, a cosmetics page and
    /// How to play), or the
    /// small reset/skip panel at a tee.
    /// Purely a view + input: each button's Action says what Press asks of the kit.
    /// Creators restyle its art (boards, buttons, labels: the docs' Replacing art page) and
    /// keep the panel. There is no public scripting API, so their own scripts don't call
    /// the kit (the docs' Getting started).
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#panels")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfPanel : UdonSharpBehaviour
    {
        public const int ActStartCourse = 0;
        public const int ActResetBall = 1;
        public const int ActSkipHole = 2;
        public const int ActRestart = 3;
        public const int ActToggleSwing = 4;
        public const int ActToggleGuide = 5;
        public const int ActPutterAuto = 6;
        public const int ActPutterLonger = 7;
        public const int ActPutterShorter = 8;
        public const int ActHeadBigger = 9;
        public const int ActHeadSmaller = 10;
        public const int ActResume = 11;
        public const int ActShowSettings = 12;
        public const int ActShowMain = 13;
        public const int ActToggleEasierPutting = 14;
        public const int ActShowCosmetics = 15;
        public const int ActColourPrevious = 16;
        public const int ActColourNext = 17;
        public const int ActPatternPrevious = 18;
        public const int ActPatternNext = 19;
        public const int ActShowSound = 20;
        public const int ActVolumeDown = 21;
        public const int ActVolumeUp = 22;
        public const int ActToggleHaptics = 23;
        public const int ActShowHowToPlay = 24;
        public const int ActTrailPrevious = 25;
        public const int ActTrailNext = 26;
        public const int ActPutterHeadPrevious = 27;
        public const int ActPutterHeadNext = 28;
        public const int ActToggleOtherTrails = 29;
        /// <summary>Fit: count down, then set the putter's length from where the player holds their hand.</summary>
        public const int ActFit = 30;

        // The start station's pages (see PageAfterPress).
        public const int PageUnchanged = -1;
        public const int PageMain = 0;
        public const int PageSettings = 1;
        public const int PageCosmetics = 2;
        public const int PageSound = 3;
        public const int PageHowToPlay = 4;

        [Tooltip("The world's golf manager. Linked for you when it is empty.")]
        public GolfManager manager;
        [Tooltip("The course this panel starts. Empty for tee panels.")]
        public GolfCourse course;
        [Tooltip("Shows the local player's settings / round (optional).")]
        public TextMeshPro infoText;
        [Tooltip("Shows the hole number and par (tee panel) or the course name (start station). The editor keeps it up to date (optional).")]
        public TextMeshPro titleText;

        [Header("Pages (start station; optional)")]
        [Tooltip("The page shown first: start, resume and the way to the settings.")]
        public GameObject mainPage;
        [Tooltip("The player's settings. A button with action 12 opens it, one with action 13 goes back.")]
        public GameObject settingsPage;
        [Tooltip("The player's cosmetics, with a preview. A button with action 15 opens it, one with action 13 goes back.")]
        public GameObject cosmeticsPage;
        [Tooltip("The player's volume and haptics. A button with action 20 opens it, one with action 13 goes back.")]
        public GameObject soundPage;
        [Tooltip("How to putt with the player's current input, shown in How To Play Text. A button with action 24 opens it, one with action 13 goes back. It never opens on its own.")]
        public GameObject howToPlayPage;
        [Tooltip("The How to play page's text: the controls for the player's current input and easier putting setting.")]
        public TextMeshPro howToPlayText;
        [Tooltip("The cosmetics page's preview ball: it shows the player's colour and pattern, turning slowly (optional).")]
        public Renderer previewBall;
        [Tooltip("The cosmetics page's preview putter head: it shows the player's putter head (optional).")]
        public GolfPutterHead previewHead;
        [Tooltip("The cosmetics page's trail buttons and their labels: hidden in a world with the trail slot off (the manager's Allow Trails).")]
        public GameObject[] trailControls = new GameObject[0];

        private MaterialPropertyBlock previewBlock;
        private const float PreviewTurnDegreesPerSecond = 40f;
        private const float InfoRefreshSeconds = 0.5f;
        // The preview ball turns each frame (_TurnPreview) only while the cosmetics page is open.
        private bool previewTurning;

        // The course whose sounds this panel's clicks use: its own, or for a tee panel the one it is in.
        private GolfCourse soundCourse;

        private void Start()
        {
            ShowPage(mainPage);
            soundCourse = course != null ? course : GetComponentInParent<GolfCourse>();
            // Nothing per frame: the info text is redrawn on a press and twice a second (a panel
            // without one, such as a tee panel, runs nothing at all).
            if (infoText != null) SendCustomEventDelayedSeconds(nameof(_RefreshInfo), InfoRefreshSeconds);
        }

        /// <summary>Twice a second: redraw the info text from the local player's kit.</summary>
        public void _RefreshInfo()
        {
            SendCustomEventDelayedSeconds(nameof(_RefreshInfo), InfoRefreshSeconds);
            Refresh();
        }

        /// <summary>While the cosmetics page is open on this player's screen, turn the preview ball each frame.</summary>
        public void _TurnPreview()
        {
            if (previewBall == null || !IsShowing(cosmeticsPage))
            {
                previewTurning = false;
                return;
            }
            SendCustomEventDelayedFrames(nameof(_TurnPreview), 1);
            previewBall.transform.Rotate(0f, PreviewTurnDegreesPerSecond * Time.deltaTime, 0f, Space.World);
        }

        /// <summary>Show one page and hide the others. Each player turns pages only on their own screen.</summary>
        private void ShowPage(GameObject page)
        {
            if (mainPage != null) mainPage.SetActive(page == mainPage);
            if (settingsPage != null) settingsPage.SetActive(page == settingsPage);
            if (cosmeticsPage != null) cosmeticsPage.SetActive(page == cosmeticsPage);
            if (soundPage != null) soundPage.SetActive(page == soundPage);
            if (howToPlayPage != null) howToPlayPage.SetActive(page == howToPlayPage);
            if (previewBall != null && IsShowing(cosmeticsPage) && !previewTurning)
            {
                previewTurning = true;
                SendCustomEventDelayedFrames(nameof(_TurnPreview), 1);
            }
        }

        /// <summary>
        /// The page a press turns to (Page*), or PageUnchanged. Each page opens only from its own
        /// button, so How to play never opens on its own.
        /// </summary>
        public static int PageAfterPress(int action)
        {
            if (action == ActShowMain) return PageMain;
            if (action == ActShowSettings) return PageSettings;
            if (action == ActShowCosmetics) return PageCosmetics;
            if (action == ActShowSound) return PageSound;
            if (action == ActShowHowToPlay) return PageHowToPlay;
            return PageUnchanged;
        }

        private GameObject PageObject(int page)
        {
            if (page == PageSettings) return settingsPage;
            if (page == PageCosmetics) return cosmeticsPage;
            if (page == PageSound) return soundPage;
            if (page == PageHowToPlay) return howToPlayPage;
            return mainPage;
        }

        private bool IsShowing(GameObject page)
        {
            return page != null && page.activeSelf;
        }

        /// <summary>A button was pressed: do what it says for the local player.</summary>
        public void Press(int action)
        {
            PressAt(action, transform.position);
        }

        /// <summary>
        /// A button at this spot was pressed: do what it says, then click there for the presser
        /// (and tick in VR). Every press clicks; what it does to the round sounds on its own, so
        /// Skip plays only the click and Reset the click and the penalty.
        /// </summary>
        public void PressAt(int action, Vector3 at)
        {
            GolfPlayerKit kit = manager != null ? manager.GetLocalKit() : null;
            DoPress(action, kit);
            if (kit != null) kit.PlayPressFeedback(at, soundCourse);
        }

        private void DoPress(int action, GolfPlayerKit kit)
        {
            int page = PageAfterPress(action);
            if (page != PageUnchanged)
            {
                ShowPage(PageObject(page));
                Refresh();
                return;
            }
            if (kit == null) return;

            if (action == ActStartCourse)
            {
                if (course != null) kit.StartCourse(course);
            }
            else if (action == ActResetBall) kit._ResetBall();
            else if (action == ActSkipHole) kit._SkipHole();
            else if (action == ActRestart)
            {
                // A start station restarts its own course (leaving a round on another course
                // resumable there); a tee panel restarts the round in play.
                if (course != null) kit.StartCourse(course);
                else kit._RestartRound();
            }
            else if (action == ActToggleSwing) kit.SetFreeSwing(!kit.freeSwing);
            else if (action == ActToggleGuide) kit.SetShowAimGuide(!kit.showAimGuide);
            else if (action == ActPutterAuto) kit._SetAutoSize();
            else if (action == ActFit) kit._StartFit();
            else if (action == ActPutterLonger) kit.NudgeLength(0.05f);
            else if (action == ActPutterShorter) kit.NudgeLength(-0.05f);
            else if (action == ActHeadBigger) kit.NudgeHeadScale(0.125f);
            else if (action == ActHeadSmaller) kit.NudgeHeadScale(-0.125f);
            else if (action == ActToggleEasierPutting) kit._ToggleEasierPutting();
            else if (action == ActResume) kit.ResumeSavedRound(course);
            else if (action == ActColourPrevious) kit._StepCosmetic(GolfCatalog.SlotColour, -1);
            else if (action == ActColourNext) kit._StepCosmetic(GolfCatalog.SlotColour, 1);
            else if (action == ActPatternPrevious) kit._StepCosmetic(GolfCatalog.SlotPattern, -1);
            else if (action == ActPatternNext) kit._StepCosmetic(GolfCatalog.SlotPattern, 1);
            else if (action == ActTrailPrevious) kit._StepCosmetic(GolfCatalog.SlotTrail, -1);
            else if (action == ActTrailNext) kit._StepCosmetic(GolfCatalog.SlotTrail, 1);
            else if (action == ActPutterHeadPrevious) kit._StepCosmetic(GolfCatalog.SlotHead, -1);
            else if (action == ActPutterHeadNext) kit._StepCosmetic(GolfCatalog.SlotHead, 1);
            else if (action == ActToggleOtherTrails) kit._ToggleOtherTrails();
            else if (action == ActVolumeDown) kit.StepVolume(-1);
            else if (action == ActVolumeUp) kit.StepVolume(1);
            else if (action == ActToggleHaptics) kit._ToggleHaptics();
            Refresh();
        }

        /// <summary>The local player's input now (GolfPutter.Input*), as their putter reads it; desktop before it has one.</summary>
        private int InputOf(GolfPlayerKit kit)
        {
            return kit.putter != null ? kit.putter.CurrentInput() : GolfPutter.InputDesktop;
        }

        private void Refresh()
        {
            if (infoText == null || manager == null) return;
            GolfPlayerKit kit = manager.GetLocalKit();
            if (kit == null)
            {
                infoText.text = "";
                return;
            }
            // With pages, each shows its own lines; a panel without them shows everything.
            if (IsShowing(howToPlayPage))
            {
                // Read again at every refresh, so the page follows a change of input or setting.
                int method = HowToPlayMethod(InputOf(kit), kit.GetEasierPutting());
                infoText.text = HowToPlayHeading(method, kit.freeSwing);
                if (howToPlayText != null) howToPlayText.text = HowToPlayText(method, kit.freeSwing);
                return;
            }
            bool showCosmetics = IsShowing(cosmeticsPage);
            bool showSound = soundPage != null ? IsShowing(soundPage) : settingsPage == null;
            bool showSettings = !showCosmetics && (settingsPage == null || IsShowing(settingsPage));
            bool showRound = course != null && (mainPage == null || IsShowing(mainPage));
            string text = "";
            if (showSettings)
            {
                string swing = kit.freeSwing ? "Free swing" : "Angle lock";
                string guide = kit.showAimGuide ? "on" : "off";
                float len = kit.putter != null ? kit.putter.GetLength() : 0f;
                string size = (kit.autoSize ? "Auto " : "") + Mathf.RoundToInt(len * 100f) + " cm";
                string head = Mathf.RoundToInt((kit.putter != null ? kit.putter.GetHeadScale() : 1f) * 100f) + "%";
                // Easier putting as it is for the input the player uses now (it follows the input).
                bool onTouch = InputOf(kit) == GolfPutter.InputTouch;
                string easier = onTouch ? "always on for touch" : kit.UsesEasierPutting() ? "on" : "off";
                text = swing + "  |  Aim guide " + guide + "\nPutter " + size + "  |  Head " + head + "\nEasier putting " + easier;
            }
            if (showSound)
            {
                if (text.Length > 0) text += "\n";
                text += "Volume " + Mathf.RoundToInt(kit.volume * 100f) + "%  |  Haptics " + (kit.haptics ? "on" : "off") + " (VR)";
            }
            if (showRound)
            {
                int best = kit.GetPersonalBest(course);
                if (text.Length > 0) text += "\n";
                text += "Your best here: " + (best > 0 ? best.ToString() + " (par " + course.GetTotalPar() + ")" : "none yet");
                bool playingHere = kit.IsRoundActive() && kit.GetCourse() == course;
                if (!playingHere)
                {
                    text += kit.HasSavedRound(course)
                        ? "\nSaved round here: take your putter or Resume"
                        : "\nTake your putter from the rack to play";
                }
            }
            if (showCosmetics)
            {
                GolfCatalog catalog = manager.catalog;
                if (catalog == null) text = "This world has no catalog of cosmetics yet";
                else
                {
                    text = CosmeticsText(catalog.NameOf(GolfCatalog.SlotColour, kit.GetCosmetic(GolfCatalog.SlotColour)),
                        catalog.NameOf(GolfCatalog.SlotPattern, kit.GetCosmetic(GolfCatalog.SlotPattern)),
                        catalog.NameOf(GolfCatalog.SlotTrail, kit.GetCosmetic(GolfCatalog.SlotTrail)),
                        catalog.NameOf(GolfCatalog.SlotHead, kit.GetCosmetic(GolfCatalog.SlotHead)),
                        manager.allowTrails, kit.showOtherTrails);
                }
                ShowTrailControls(catalog != null && manager.allowTrails);
                ShowPreview(kit);
            }
            // Fit's countdown and result show on whichever page is open, above the rest.
            string fit = FitText(kit.GetFitSecondsLeft(), kit.GetFitResult());
            if (fit.Length > 0) text = text.Length > 0 ? fit + "\n" + text : fit;
            infoText.text = text;
        }

        /// <summary>
        /// What the station says about Fit: the countdown (seconds left), then the length it set
        /// (a result above 0) or that it couldn't measure (below 0); "" when there is nothing to say.
        /// </summary>
        public static string FitText(int secondsLeft, float result)
        {
            if (secondsLeft > 0) return "Fit in " + secondsLeft + ": hold your hand where you grip the putter";
            if (result > 0f) return "Putter fitted to your hand: " + Mathf.RoundToInt(result * 100f) + " cm";
            if (result < 0f) return "Fit couldn't measure your putter length: try again";
            return "";
        }

        // ---- How to play (ADR-0005) ------------------------------------------
        // The controls for the way the player putts now: their input and, for VR and desktop,
        // their easier putting setting (touch always has the Putt panel). In-world text is
        // English only and never shows the product name (ADR 0007).

        /// <summary>The way to putt How to play shows (GolfPutter.Method*), from the player's input now and their easier putting setting.</summary>
        public static int HowToPlayMethod(int input, int easierPuttingSetting)
        {
            return GolfPutter.PuttingMethod(input, GolfPutter.UsesEasierPutting(easierPuttingSetting, input));
        }

        /// <summary>The page's heading: the input and the way to putt with it.</summary>
        public static string HowToPlayHeading(int method, bool freeSwing)
        {
            string way;
            if (method == GolfPutter.MethodSwing) way = freeSwing ? "VR: free swing" : "VR: swing with angle lock";
            else if (method == GolfPutter.MethodVRPanel) way = "VR: Putt panel (easier putting)";
            else if (method == GolfPutter.MethodClickCharge) way = "Desktop: Click charge (easier putting)";
            else if (method == GolfPutter.MethodTouchPanel) way = "Touch: Putt panel";
            else way = "Desktop: hold to charge";
            return "<b>How to play</b>\n" + way;
        }

        /// <summary>The page's text: how to putt that way, step by step.</summary>
        public static string HowToPlayText(int method, bool freeSwing)
        {
            if (method == GolfPutter.MethodSwing)
            {
                if (freeSwing)
                    return "Swing your putter through the ball: the face and the swing set the direction, the swing's speed the power."
                        + "\nIn Settings, Angle lock lets you hold the trigger to lock the aim first, and Easier putting gives you a Putt panel.";
                return "1. Point the putter face along your line and hold the trigger to lock the aim."
                    + "\n2. Keep holding it and swing through the ball: the swing sets only the power."
                    + "\nIn Settings, Free swing lets the swing set the direction too, and Easier putting gives you a Putt panel.";
            }
            if (method == GolfPutter.MethodVRPanel)
                return "1. Hold your putter near your ball at rest: the Putt panel appears beside it."
                    + "\n2. Look out past the ball where you want it to go. Looking down at the ball or the panel keeps the aim."
                    + "\n3. Set the power on the slider, then press Putt with your pointer or finger.";
            if (method == GolfPutter.MethodClickCharge)
                return "1. Hold your putter near your ball and look where you want it to go."
                    + "\n2. Click once to lock the aim and start the power meter: it rises, then falls back."
                    + "\n3. Click again to putt."
                    + "\nTurn Easier putting off (in Settings) to hold to charge instead.";
            if (method == GolfPutter.MethodTouchPanel)
                return "1. Hold your putter near your ball at rest: the Putt panel appears on screen."
                    + "\n2. Look where you want the ball to go."
                    + "\n3. Set the power on the slider, then tap Putt. The slider keeps its value for your next putt.";
            return "1. Hold your putter near your ball and look where you want it to go."
                + "\n2. Hold Use (left click or trigger) to lock the aim. The power rises, then falls back."
                + "\n3. Release to putt."
                + "\nEasier putting (in Settings) gives you Click charge instead.";
        }

        /// <summary>
        /// The cosmetics page's text: the player's choice in each slot, and whether they see other
        /// players' trails. A world with the trail slot off leaves trails out.
        /// </summary>
        public static string CosmeticsText(string colour, string pattern, string trail, string head, bool trailsAllowed, bool showOtherTrails)
        {
            string text = "Colour: " + colour + "  |  Pattern: " + pattern;
            if (!trailsAllowed) return text + "\nPutter head: " + head;
            return text + "\nTrail: " + trail + "  |  Putter head: " + head
                + "\nOther players' trails " + (showOtherTrails ? "shown" : "hidden");
        }

        /// <summary>Show the trail buttons only where the world has the trail slot.</summary>
        private void ShowTrailControls(bool shown)
        {
            if (trailControls == null) return;
            foreach (GameObject control in trailControls)
            {
                if (control != null && control.activeSelf != shown) control.SetActive(shown);
            }
        }

        /// <summary>Show the local player's look on the preview ball and putter, the way their own ball and putter show it.</summary>
        private void ShowPreview(GolfPlayerKit kit)
        {
            if (previewHead != null) previewHead.Show(kit.GetHeadArt(), kit.GetBallColour());
            if (previewBall == null) return;
            if (previewBlock == null) previewBlock = new MaterialPropertyBlock();
            GolfBall.ApplyLook(previewBall, previewBlock, kit.GetBallColour(), kit.GetBallPattern());
        }
    }
}
