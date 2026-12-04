using TMPro;
using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A set of world buttons acting on the local player's own kit:
    /// the start station by a course (a main page and a settings page), or the
    /// small reset/skip panel at a tee.
    /// Purely a view + input: swap it for your own UI by calling the same
    /// GolfPlayerKit methods (see Press).
    /// </summary>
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

        private float nextRefresh;

        private void Start()
        {
            ShowPage(mainPage);
        }

        /// <summary>Show one page and hide the others. Each player turns pages only on their own screen.</summary>
        private void ShowPage(GameObject page)
        {
            if (mainPage != null) mainPage.SetActive(page == mainPage);
            if (settingsPage != null) settingsPage.SetActive(page == settingsPage);
        }

        private bool IsShowing(GameObject page)
        {
            return page != null && page.activeSelf;
        }

        public void Press(int action)
        {
            if (action == ActShowSettings || action == ActShowMain)
            {
                ShowPage(action == ActShowSettings ? settingsPage : mainPage);
                Refresh();
                return;
            }
            if (manager == null) return;
            GolfPlayerKit kit = manager.GetLocalKit();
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
            else if (action == ActPutterLonger) kit.NudgeLength(0.05f);
            else if (action == ActPutterShorter) kit.NudgeLength(-0.05f);
            else if (action == ActHeadBigger) kit.NudgeHeadScale(0.125f);
            else if (action == ActHeadSmaller) kit.NudgeHeadScale(-0.125f);
            else if (action == ActResume) kit.ResumeSavedRound(course);
            Refresh();
        }

        private void Update()
        {
            if (infoText == null || Time.time < nextRefresh) return;
            nextRefresh = Time.time + 0.5f;
            Refresh();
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
            bool showSettings = settingsPage == null || IsShowing(settingsPage);
            bool showRound = course != null && (mainPage == null || IsShowing(mainPage));
            string text = "";
            if (showSettings)
            {
                string swing = kit.freeSwing ? "Free swing" : "Angle lock";
                string guide = kit.showAimGuide ? "on" : "off";
                float len = kit.putter != null ? kit.putter.GetLength() : 0f;
                string size = (kit.autoSize ? "Auto " : "") + Mathf.RoundToInt(len * 100f) + " cm";
                string head = Mathf.RoundToInt((kit.putter != null ? kit.putter.GetHeadScale() : 1f) * 100f) + "%";
                text = swing + "  |  Aim guide " + guide + "\nPutter " + size + "  |  Head " + head;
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
            infoText.text = text;
        }
    }
}
