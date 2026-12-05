using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Persistence;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// One player's putter, ball, scores and settings.
    ///
    /// The scene object is a VRChat PlayerObject template: VRChat clones it for
    /// every player and makes them the owner. The owner runs the real game
    /// (strokes, scoring, penalties) and syncs a small state block. Everyone
    /// else replays each stroke locally from its start point and launch
    /// velocity, then snaps to the resting spot the owner reports.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/course-settings.md#player-kit")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class GolfPlayerKit : UdonSharpBehaviour
    {
        [Tooltip("The world's golf manager. Linked for you when it is empty.")]
        public GolfManager manager;
        [Tooltip("The kit's ball, inside the kit.")]
        public GolfBall ball;
        [Tooltip("The kit's putter, inside the kit.")]
        public GolfPutter putter;

        [Header("Status text above the ball (optional)")]
        [Tooltip("The label above the player's ball during their round: their name, hole and strokes. Everyone sees it.")]
        public TextMeshPro statusText;
        [Tooltip("The status text's own transform (Udon can't read it from the text component).")]
        public Transform statusRoot;
        [Tooltip("How far above the ball's centre the status text floats, metres.")]
        public float statusHeight = 0.3f;

        [Header("Sound (optional)")]
        [Tooltip("Plays the owner's result sounds (penalty, hole finished, hole-in-one, round finished) at their head: 2D, heard only by them.")]
        public AudioSource resultAudio;
        [Tooltip("Plays the sounds only the owner hears at a spot in the world: a panel button's click, the putter rack. 3D; moved to the spot.")]
        public AudioSource localAudio;

        [Header("Player settings (defaults)")]
        [Tooltip("On = a new player's putter is Auto length: the golf manager's Length Per Eye Height times their avatar's eye height, following their avatar. Off = Manual Length. Players change it with Fit, Auto, Longer and Shorter; their choice is saved.")]
        public bool autoSize = true;
        [Tooltip("A new player's putter length, metres, when Auto Size is off. Kept within the golf manager's Min Length and Max Length.")]
        public float manualLength = 0.9f;
        [Tooltip("A new player's putter head size, as a scale, within the golf manager's Min Head Scale and Max Head Scale. Only the look and the face width change; every head putts the same.")]
        public float headScale = 1f;
        [Tooltip("Off = angle lock (aim, hold trigger, swing for power). On = full free swing.")]
        public bool freeSwing = false;
        [Tooltip("On = a new player sees their aim guide. Each player can turn it off, unless the world's Allow Aim Guide is off for everyone.")]
        public bool showAimGuide = true;
        [Tooltip("How loud the player hears every sound of the game, 0 to 1.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("VR controller haptics on putt contact, the putter rack and panel presses.")]
        public bool haptics = true;
        [Tooltip("Other players' balls draw their trails (the player's own always does, where the world has trails).")]
        public bool showOtherTrails = true;
        // Easier putting: chosen on, chosen off, or not chosen (on for touch only). Not a world
        // setting: every player starts with it not chosen.
        private int easierPutting = EasierPuttingNotChosen;
        // Fit: the putter's length per eye height (GolfPutter.PutterLength), 0 = none. Measured
        // from the player's hand, never a world setting: every player starts with none.
        private float fitPerEyeHeight;

        // Ball states shared over the network
        public const int BallHidden = 0;
        public const int BallAtRest = 1;
        public const int BallMoving = 2;
        public const int BallSunk = 3;

        // ---- Synced state (written by the owner only) ----------------------
        [UdonSynced] private int sCourse = -1;
        [UdonSynced] private int[] sRound = new int[0];
        [UdonSynced] private int sBallState;
        [UdonSynced] private int sStrokeId;
        [UdonSynced] private Vector3 sStrokeStart;
        [UdonSynced] private Vector3 sStrokeVel;
        // VRChat server time the stroke was struck: a replay catches up to it, so it meets the
        // moving pieces where the owner's ball did (ADR-0006).
        [UdonSynced] private double sStrokeServerTime;
        [UdonSynced] private Vector3 sRestPos;
        [UdonSynced] private float sPutterLength = 0.9f;
        [UdonSynced] private float sHeadScale = 1f;
        // The owner's cosmetic choices, one Cosmetic ID per catalog slot: everyone shows them.
        [UdonSynced] private string[] sCosmetics = new string[0];

        // ---- Local round state ---------------------------------------------
        private GolfCourse course;
        private int[] round = new int[0];   // see Round rules below

        private bool isOwner;
        private VRCPlayerApi ownerPlayer;
        private string ownerName = "";
        private int appliedStrokeId = -1;
        // Remote copies: the last putt applied here was replayed with physics (within the replay
        // distance), rather than left to appear at its rest spot.
        private bool replayedStroke;
        // Delayed moves to the next tee that are still queued, and how many of them were
        // queued before the round was restarted or resumed (those must do nothing).
        private int queuedAdvances;
        private int staleAdvances;
        private bool pendingRestCorrection;
        // Rest-spot deadlines still queued (_RestCorrectionDue): only the last one counts.
        private int queuedRestDeadlines;
        // When the owner last took a stroke, or a hole began: a round left alone too long is abandoned.
        private float lastStrokeTime;
        private const float LeftAloneCheckSeconds = 1f;
        // The owner's once-a-second check (_OwnerCheck) is running.
        private bool ownerChecking;
        // The status label follows the ball each frame (_FollowStatus) while it is shown.
        private bool statusFollowing;
        // The course whose scoreboards last heard from this kit (TellScoreboards).
        private GolfCourse scoreboardCourse;

        // ---- Round rules (ADR-0005) ----------------------------------------
        // The rules of a round as one static, side-effect-free transition:
        // (round, event, rule settings) -> new round. The kit gathers events,
        // calls StepRound and applies the result; edit-mode tests call it directly.
        //
        // A round is a plain int array so it can be synced and tested as is:
        // [phase, hole index, strokes this hole, outcomes, score of hole 0, score of hole 1, ...]
        // Outcomes are what the step that produced this round did, as bit flags.

        /// <summary>Score of a hole not yet played.</summary>
        public const int NotPlayed = -1;
        /// <summary>Score of a skipped hole in a world that leaves skips blank.</summary>
        public const int BlankSkip = 0;

        public const int PhaseNotStarted = 0;
        public const int PhasePlaying = 1;
        public const int PhaseHoleFinished = 2;
        public const int PhaseRoundFinished = 3;
        /// <summary>The round left the course unfinished; it stays resumable as the course's saved round.</summary>
        public const int PhaseAbandoned = 4;

        public const int EventStartRound = 0;
        public const int EventPutt = 1;
        public const int EventSink = 2;
        /// <summary>The ball came to rest; at max strokes this ends the hole (the max-stroke cap).</summary>
        public const int EventBallAtRest = 3;
        public const int EventOutOfBounds = 4;
        public const int EventHazard = 5;
        public const int EventStuck = 6;
        public const int EventReset = 7;
        public const int EventSkip = 8;
        /// <summary>Move on from a finished hole to the next tee, or finish the round after the last hole.</summary>
        public const int EventNextHole = 9;
        /// <summary>Stop the round early, for example when a hole can't be played.</summary>
        public const int EventEndRound = 10;
        /// <summary>Leave the course with the round unfinished: idle too long, or a round started on another course.</summary>
        public const int EventAbandon = 11;

        public const int OutcomeHoleStarted = 1;
        public const int OutcomeHoleFinished = 2;
        public const int OutcomeRoundFinished = 4;
        public const int OutcomePenalty = 8;
        /// <summary>The hole ended because it reached max strokes.</summary>
        public const int OutcomeStrokeCapped = 16;
        /// <summary>The round was abandoned: hide the ball and keep the round as the saved round.</summary>
        public const int OutcomeRoundAbandoned = 32;
        /// <summary>
        /// Write the course's save now: a round started, a putt was taken, the ball came to rest
        /// after it, a penalty moved it, or a hole or the round finished or was abandoned. Never
        /// otherwise while the ball rolls.
        /// </summary>
        public const int OutcomeSaveNow = 64;

        private const int RoundPhaseSlot = 0;
        private const int RoundHoleSlot = 1;
        private const int RoundStrokesSlot = 2;
        private const int RoundOutcomesSlot = 3;
        private const int RoundHeader = 4;

        /// <summary>A round on a course with this many holes, not started.</summary>
        public static int[] NewRound(int holeCount)
        {
            if (holeCount < 0) holeCount = 0;
            int[] round = new int[RoundHeader + holeCount];
            round[RoundPhaseSlot] = PhaseNotStarted;
            for (int i = 0; i < holeCount; i++) round[RoundHeader + i] = NotPlayed;
            return round;
        }

        /// <summary>
        /// A round resumed on a hole: the scores so far, the hole being played and its strokes.
        /// If that hole already has a score, the round waits on it as a finished hole.
        /// </summary>
        public static int[] ResumedRound(int[] scores, int hole, int strokes)
        {
            int count = scores != null ? scores.Length : 0;
            int[] round = NewRound(count);
            if (hole < 0 || hole >= count) return round;
            for (int i = 0; i < count; i++) round[RoundHeader + i] = scores[i];
            round[RoundHoleSlot] = hole;
            round[RoundStrokesSlot] = strokes < 0 ? 0 : strokes;
            round[RoundPhaseSlot] = scores[hole] == NotPlayed ? PhasePlaying : PhaseHoleFinished;
            return round;
        }

        /// <summary>
        /// The round after an event. Never changes the round passed in. An event that
        /// doesn't apply to the round's phase returns an unchanged copy with no outcomes.
        /// </summary>
        public static int[] StepRound(int[] round, int roundEvent, int maxStrokes, bool skipScoresMax)
        {
            if (round == null || round.Length < RoundHeader) round = NewRound(0);
            int[] next = new int[round.Length];
            System.Array.Copy(round, next, round.Length);
            next[RoundOutcomesSlot] = 0;
            if (maxStrokes < 1) maxStrokes = 1;

            int holeCount = round.Length - RoundHeader;
            int phase = round[RoundPhaseSlot];
            int hole = round[RoundHoleSlot];
            int strokes = round[RoundStrokesSlot];

            if (roundEvent == EventStartRound)
            {
                if (holeCount == 0) return next;
                for (int i = 0; i < holeCount; i++) next[RoundHeader + i] = NotPlayed;
                next[RoundPhaseSlot] = PhasePlaying;
                next[RoundHoleSlot] = 0;
                next[RoundStrokesSlot] = 0;
                next[RoundOutcomesSlot] = OutcomeHoleStarted | OutcomeSaveNow;   // replaces the course's saved round
                return next;
            }

            if (roundEvent == EventEndRound)
            {
                if (phase == PhasePlaying || phase == PhaseHoleFinished)
                {
                    next[RoundPhaseSlot] = PhaseRoundFinished;
                    next[RoundOutcomesSlot] = OutcomeRoundFinished | OutcomeSaveNow;
                }
                return next;
            }

            if (roundEvent == EventAbandon)
            {
                if (phase == PhasePlaying || phase == PhaseHoleFinished)
                {
                    next[RoundPhaseSlot] = PhaseAbandoned;
                    next[RoundOutcomesSlot] = OutcomeRoundAbandoned | OutcomeSaveNow;
                }
                return next;
            }

            if (roundEvent == EventNextHole)
            {
                if (phase != PhaseHoleFinished) return next;
                if (hole + 1 < holeCount)
                {
                    next[RoundPhaseSlot] = PhasePlaying;
                    next[RoundHoleSlot] = hole + 1;
                    next[RoundStrokesSlot] = 0;
                    // No save: the finished hole's save already resumes on this tee.
                    next[RoundOutcomesSlot] = OutcomeHoleStarted;
                }
                else
                {
                    next[RoundPhaseSlot] = PhaseRoundFinished;
                    next[RoundOutcomesSlot] = OutcomeRoundFinished | OutcomeSaveNow;
                }
                return next;
            }

            // Everything below happens on a hole being played.
            if (phase != PhasePlaying) return next;

            if (roundEvent == EventPutt)
            {
                next[RoundStrokesSlot] = strokes + 1;
                // Save the stroke with the ball's last rest spot (where this putt is taken from),
                // so leaving mid-roll can't undo the putt.
                next[RoundOutcomesSlot] = OutcomeSaveNow;
                return next;
            }

            if (roundEvent == EventSink)
            {
                // A sunk hole always scores at least one, so it never reads as a blank skip.
                int score = Mathf.Clamp(strokes, 1, maxStrokes);
                return FinishHole(next, hole, score, OutcomeHoleFinished);
            }

            if (roundEvent == EventSkip)
            {
                return FinishHole(next, hole, skipScoresMax ? maxStrokes : BlankSkip, OutcomeHoleFinished);
            }

            if (roundEvent == EventBallAtRest)
            {
                if (strokes >= maxStrokes) return FinishHole(next, hole, maxStrokes, OutcomeHoleFinished | OutcomeStrokeCapped);
                // At rest after a putt: save the strokes and the rest spot, so leaving can't redo the hole.
                next[RoundOutcomesSlot] = OutcomeSaveNow;
                return next;
            }

            if (roundEvent == EventOutOfBounds || roundEvent == EventHazard || roundEvent == EventStuck || roundEvent == EventReset)
            {
                strokes++;
                next[RoundStrokesSlot] = strokes;
                if (strokes >= maxStrokes) return FinishHole(next, hole, maxStrokes, OutcomePenalty | OutcomeHoleFinished | OutcomeStrokeCapped);
                next[RoundOutcomesSlot] = OutcomePenalty | OutcomeSaveNow;   // the ball was moved back, at rest
                return next;
            }

            return next;
        }

        private static int[] FinishHole(int[] next, int hole, int score, int outcomes)
        {
            next[RoundHeader + hole] = score;
            next[RoundPhaseSlot] = PhaseHoleFinished;
            next[RoundOutcomesSlot] = outcomes | OutcomeSaveNow;
            return next;
        }

        public static int RoundPhase(int[] round) { return round != null && round.Length >= RoundHeader ? round[RoundPhaseSlot] : PhaseNotStarted; }
        public static int RoundHole(int[] round) { return round != null && round.Length >= RoundHeader ? round[RoundHoleSlot] : 0; }
        public static int RoundStrokes(int[] round) { return round != null && round.Length >= RoundHeader ? round[RoundStrokesSlot] : 0; }
        public static int RoundHoleCount(int[] round) { return round != null && round.Length >= RoundHeader ? round.Length - RoundHeader : 0; }

        public static bool HasOutcome(int[] round, int outcome)
        {
            return round != null && round.Length >= RoundHeader && (round[RoundOutcomesSlot] & outcome) != 0;
        }

        /// <summary>Score on hole i: NotPlayed, BlankSkip, or the strokes it took.</summary>
        public static int RoundScore(int[] round, int i)
        {
            if (i < 0 || i >= RoundHoleCount(round)) return NotPlayed;
            return round[RoundHeader + i];
        }

        /// <summary>Total strokes of the holes scored so far.</summary>
        public static int RoundTotal(int[] round)
        {
            int total = 0;
            int count = RoundHoleCount(round);
            for (int i = 0; i < count; i++)
            {
                int s = round[RoundHeader + i];
                if (s > 0) total += s;
            }
            return total;
        }

        /// <summary>Every hole finished: sunk, capped at max strokes, or skipped.</summary>
        public static bool IsRoundComplete(int[] round)
        {
            int count = RoundHoleCount(round);
            if (count == 0) return false;
            for (int i = 0; i < count; i++)
            {
                if (round[RoundHeader + i] == NotPlayed) return false;
            }
            return true;
        }

        /// <summary>A complete round with no blank skips: the only kind that can set a personal best.</summary>
        public static bool IsRoundEligible(int[] round)
        {
            if (!IsRoundComplete(round)) return false;
            int count = RoundHoleCount(round);
            for (int i = 0; i < count; i++)
            {
                if (round[RoundHeader + i] == BlankSkip) return false;
            }
            return true;
        }

        /// <summary>The personal best after this round: its total if it is eligible and beats the old best (0 = none yet).</summary>
        public static int PersonalBestAfter(int[] round, int previousBest)
        {
            if (!IsRoundEligible(round)) return previousBest;
            int total = RoundTotal(round);
            return previousBest <= 0 || total < previousBest ? total : previousBest;
        }

        /// <summary>A hole is being played or has just finished: the round is under way.</summary>
        public static bool IsRoundUnderWay(int[] round)
        {
            int phase = RoundPhase(round);
            return phase == PhasePlaying || phase == PhaseHoleFinished;
        }

        // ---- Abandoned rounds ----------------------------------------------
        // A round left without a stroke for 10 minutes, or left by starting a round on another
        // course, is abandoned: it leaves the course (ball hidden) but stays resumable as that
        // course's saved round.

        /// <summary>Seconds without a stroke after which a round is abandoned.</summary>
        public const float AbandonAfterSecondsWithoutStroke = 600f;

        /// <summary>The round is under way and has been left alone (no stroke) long enough to be abandoned.</summary>
        public static bool IsRoundLeftAlone(int[] round, float lastStrokeTime, float now)
        {
            return IsRoundUnderWay(round) && now - lastStrokeTime >= AbandonAfterSecondsWithoutStroke;
        }

        /// <summary>
        /// The step from one round to the next took a stroke (a putt or a penalty) or began a
        /// hole: the time without a stroke counts again from now.
        /// </summary>
        public static bool RestartsStrokeClock(int[] before, int[] after)
        {
            return HasOutcome(after, OutcomeHoleStarted) || RoundStrokes(after) > RoundStrokes(before);
        }

        /// <summary>
        /// Starting (or resuming) a round on a course abandons this round: it is under way on
        /// another course. Starting the same course again restarts it instead.
        /// </summary>
        public static bool StartAbandonsRound(int[] round, bool onSameCourse)
        {
            return !onSameCourse && IsRoundUnderWay(round);
        }

        /// <summary>The round is unfinished and can be picked up again: under way, or abandoned.</summary>
        public static bool IsRoundResumable(int[] round)
        {
            return IsRoundUnderWay(round) || RoundPhase(round) == PhaseAbandoned;
        }

        // ---- Saved data (ADR-0005, ADR-0009) -------------------------------
        // Each course a player has played has one PlayerData string, keyed by its Course ID
        // (never its name or index, because keys can't be deleted):
        //
        //   format|layout version|personal best|saved round
        //
        // saved round = hole,strokes,rest x,rest y,rest z,score of hole 0,score of hole 1,...
        // with the rest spot in millimetres in the course's own space, or empty when there is
        // no saved round. A personal best of 0 means none yet.
        //
        // The format version is the save's own, not the package's. Later formats only add
        // fields at the end, so this build still reads the fields it knows from a newer save;
        // but it treats that save as read-only: it never overwrites it and offers no resume.
        // A save from an older layout version is reset; one from a newer layout version (an
        // instance still running a previous upload) is read-only too.

        /// <summary>The saved-data format this build writes.</summary>
        public const int SaveFormat = 1;
        /// <summary>Every PlayerData key the prefab writes starts with this.</summary>
        public const string SaveKeyPrefix = "minigolf.";
        private const string CourseKeyPrefix = SaveKeyPrefix + "course.";

        private const int SaveFormatField = 0;
        private const int SaveLayoutField = 1;
        private const int SaveBestField = 2;
        private const int SaveRoundField = 3;
        private const int SaveFieldCount = 4;
        // Positions inside the saved round field
        private const int SavedRoundHoleAt = 0;
        private const int SavedRoundStrokesAt = 1;
        private const int SavedRoundRestXAt = 2;
        private const int SavedRoundRestYAt = 3;
        private const int SavedRoundRestZAt = 4;
        private const int SavedRoundScoresAt = 5;

        /// <summary>The PlayerData key of a course's save, from its Course ID; "" if it has none.</summary>
        public static string CourseSaveKey(GolfCourse course)
        {
            if (course == null || course.courseId == null || course.courseId.Length == 0) return "";
            return CourseKeyPrefix + course.courseId;
        }

        /// <summary>A course's save in this build's format. The round is kept only while it is unfinished (under way or abandoned).</summary>
        public static string EncodeCourseSave(int layoutVersion, int best, int[] round, Vector3 rest)
        {
            string saved = IntText(SaveFormat) + "|" + IntText(layoutVersion) + "|" + IntText(best > 0 ? best : 0) + "|";
            if (!IsRoundResumable(round)) return saved;
            saved += IntText(RoundHole(round)) + "," + IntText(RoundStrokes(round))
                + "," + IntText(Mathf.RoundToInt(rest.x * 1000f))
                + "," + IntText(Mathf.RoundToInt(rest.y * 1000f))
                + "," + IntText(Mathf.RoundToInt(rest.z * 1000f));
            int count = RoundHoleCount(round);
            for (int i = 0; i < count; i++) saved += "," + IntText(RoundScore(round, i));
            return saved;
        }

        /// <summary>The format a save was written in, or 0 when there is nothing readable.</summary>
        public static int CourseSaveFormat(string saved)
        {
            string[] fields = SaveFields(saved);
            if (fields == null) return 0;
            int format = ParseInt(fields[SaveFormatField], 0);
            return format > 0 ? format : 0;
        }

        /// <summary>
        /// The save was written by a newer format or for a newer layout version than this
        /// course has: it must never be overwritten, and its round is not offered for resume.
        /// </summary>
        public static bool IsCourseSaveReadOnly(string saved, int layoutVersion)
        {
            return IsReadOnly(SaveFields(saved), layoutVersion);
        }

        /// <summary>The personal best on a course with this layout version, or 0 if none (or it was set on an older layout).</summary>
        public static int DecodeBest(string saved, int layoutVersion)
        {
            string[] fields = SaveFields(saved);
            if (fields == null || SavedLayout(fields) != layoutVersion) return 0;
            int best = ParseInt(fields[SaveBestField], 0);
            return best > 0 ? best : 0;
        }

        /// <summary>
        /// The saved round, ready to resume, on a course with this layout version and hole count.
        /// An empty round (no holes) when there is none to resume: nothing saved, read-only,
        /// an older layout, or a round that doesn't fit the course.
        /// </summary>
        public static int[] DecodeSavedRound(string saved, int layoutVersion, int holeCount)
        {
            int[] none = new int[0];
            string[] fields = SaveFields(saved);
            if (fields == null || IsReadOnly(fields, layoutVersion) || SavedLayout(fields) != layoutVersion) return none;
            string[] parts = fields[SaveRoundField].Split(',');
            if (holeCount < 1 || parts.Length != SavedRoundScoresAt + holeCount) return none;

            int hole = ParseInt(parts[SavedRoundHoleAt], -1);
            int strokes = ParseInt(parts[SavedRoundStrokesAt], -1);
            if (hole < 0 || hole >= holeCount || strokes < 0) return none;
            int[] scores = new int[holeCount];
            for (int i = 0; i < holeCount; i++)
            {
                scores[i] = ParseInt(parts[SavedRoundScoresAt + i], -2);
                if (scores[i] < NotPlayed) return none;
            }
            return ResumedRound(scores, hole, strokes);
        }

        /// <summary>Where the saved round's ball rested, in the course's space (zero when there is no saved round).</summary>
        public static Vector3 DecodeSavedRest(string saved)
        {
            string[] fields = SaveFields(saved);
            if (fields == null) return Vector3.zero;
            string[] parts = fields[SaveRoundField].Split(',');
            if (parts.Length < SavedRoundScoresAt) return Vector3.zero;
            return new Vector3(
                ParseInt(parts[SavedRoundRestXAt], 0) / 1000f,
                ParseInt(parts[SavedRoundRestYAt], 0) / 1000f,
                ParseInt(parts[SavedRoundRestZAt], 0) / 1000f);
        }

        /// <summary>
        /// What a course's save should hold after this round: the round while it is unfinished,
        /// and the personal best it sets once eligible. Returns the save unchanged when it is
        /// read-only or there is still nothing to save, so the caller writes only on a change.
        /// </summary>
        public static string NextCourseSave(string saved, int layoutVersion, int[] round, Vector3 rest)
        {
            if (saved == null) saved = "";
            if (IsCourseSaveReadOnly(saved, layoutVersion)) return saved;
            int best = PersonalBestAfter(round, DecodeBest(saved, layoutVersion));
            if (best == 0 && !IsRoundResumable(round) && CourseSaveFormat(saved) == 0) return saved;
            return EncodeCourseSave(layoutVersion, best, round, rest);
        }

        private static bool IsReadOnly(string[] fields, int layoutVersion)
        {
            if (fields == null) return false;
            return ParseInt(fields[SaveFormatField], 0) > SaveFormat || SavedLayout(fields) > layoutVersion;
        }

        /// <summary>The layout version a save was written for, or 0 when it isn't a readable save.</summary>
        private static int SavedLayout(string[] fields)
        {
            return fields == null ? 0 : ParseInt(fields[SaveLayoutField], 0);
        }

        /// <summary>A save's top-level fields, or null when it isn't a readable save.</summary>
        private static string[] SaveFields(string saved)
        {
            if (saved == null || saved.Length == 0) return null;
            string[] fields = saved.Split('|');
            if (fields.Length < SaveFieldCount || ParseInt(fields[SaveFormatField], 0) < 1) return null;
            return fields;
        }

        // ---- Player settings (ADR-0005, ADR-0009) ----------------------------
        // A player's settings are one PlayerData string for the whole world, versioned the
        // same way as the course saves (the format first, fields only ever added at the end):
        //
        //   format|setting 0|setting 1|...
        //
        // Settings are a plain int array, one slot per setting, in the units it is saved in.
        // A field missing from a save (one written before that setting existed) or unreadable
        // keeps the world's default. A save from a newer format is read-only: the settings
        // this build knows are still applied, but it is never overwritten.
        //
        // The settings have their own format number, so a new setting never makes an older
        // build treat the course saves as read-only.
        //
        // To add a setting: add a slot at the end (never reuse or reorder one), raise
        // SettingCount, and read and write it in GetSettings and SetSettings. Format 1 shipped
        // publicly in 1.0.0-beta.1, so adding a field also raises SettingsFormat, so that older
        // builds leave the new save alone (keep a frozen test fixture for every format).

        /// <summary>The settings format this build writes. 2 added easier putting; 3 volume and haptics; 4 showing other players' trails; 5 Fit.</summary>
        public const int SettingsFormat = 5;
        /// <summary>The PlayerData key of the player's settings.</summary>
        public const string SettingsSaveKey = SaveKeyPrefix + "settings";
        private const int SettingsFormatField = 0;
        private const int SettingsFirstField = 1;

        /// <summary>1 = free swing, 0 = angle lock.</summary>
        public const int SettingFreeSwing = 0;
        /// <summary>1 = the aim guide shows (where the world allows it).</summary>
        public const int SettingAimGuide = 1;
        /// <summary>1 = the putter's length follows the avatar's size.</summary>
        public const int SettingAutoSize = 2;
        /// <summary>
        /// Putter length when not auto-sized, in millimetres. With a fit (SettingFit) it is the
        /// length as last fitted or nudged, which builds from before Fit use as a fixed length.
        /// </summary>
        public const int SettingLength = 3;
        /// <summary>Putter head scale, in thousandths.</summary>
        public const int SettingHeadScale = 4;
        /// <summary>Easier putting: EasierPuttingOn, EasierPuttingOff or EasierPuttingNotChosen. Added in settings format 2.</summary>
        public const int SettingEasierPutting = 5;
        /// <summary>How loud the player hears the game's sounds, in percent (0 to 100). Added in settings format 3.</summary>
        public const int SettingVolume = 6;
        /// <summary>1 = VR haptics on. Added in settings format 3.</summary>
        public const int SettingHaptics = 7;
        /// <summary>1 = other players' balls draw their trails. Added in settings format 4.</summary>
        public const int SettingOtherTrails = 8;
        /// <summary>
        /// Fit: the putter's length per eye height, in thousandths, so it follows the avatar's
        /// size; 0 = none (auto, or the fixed SettingLength). Used only when not auto-sized.
        /// Added in settings format 5.
        /// </summary>
        public const int SettingFit = 9;
        public const int SettingCount = 10;

        /// <summary>Easier putting the player hasn't chosen: on for touch only (GolfPutter.UsesEasierPutting).</summary>
        public const int EasierPuttingNotChosen = -1;
        /// <summary>Easier putting chosen off, whatever the input.</summary>
        public const int EasierPuttingOff = 0;
        /// <summary>Easier putting chosen on, whatever the input.</summary>
        public const int EasierPuttingOn = 1;

        /// <summary>Settings as saved: the format, then one field per setting.</summary>
        public static string EncodeSettings(int[] settings)
        {
            string saved = IntText(SettingsFormat);
            for (int i = 0; i < SettingCount; i++) saved += "|" + IntText(SettingAt(settings, i));
            return saved;
        }

        /// <summary>
        /// The settings in a save. Each setting missing from it or unreadable keeps its value in
        /// defaults; nothing readable saved means the defaults as they are.
        /// </summary>
        public static int[] DecodeSettings(string saved, int[] defaults)
        {
            int[] settings = new int[SettingCount];
            for (int i = 0; i < SettingCount; i++) settings[i] = SettingAt(defaults, i);
            string[] fields = SettingsFields(saved);
            if (fields == null) return settings;
            for (int i = 0; i < SettingCount && SettingsFirstField + i < fields.Length; i++)
            {
                settings[i] = ParseInt(fields[SettingsFirstField + i], settings[i]);
            }
            return settings;
        }

        /// <summary>The settings were saved by a newer format: they still apply, but must never be overwritten.</summary>
        public static bool IsSettingsSaveReadOnly(string saved)
        {
            string[] fields = SettingsFields(saved);
            return fields != null && ParseInt(fields[SettingsFormatField], 0) > SettingsFormat;
        }

        /// <summary>
        /// What the settings save should hold now. Returns it unchanged when it is read-only or
        /// the settings are what it already holds (with nothing saved, the defaults), so the
        /// caller writes only when a setting changed.
        /// </summary>
        public static string NextSettingsSave(string saved, int[] settings, int[] defaults)
        {
            if (saved == null) saved = "";
            if (IsSettingsSaveReadOnly(saved)) return saved;
            int[] held = DecodeSettings(saved, defaults);
            bool changed = false;
            for (int i = 0; i < SettingCount; i++)
            {
                if (SettingAt(settings, i) != held[i]) changed = true;
            }
            return changed ? EncodeSettings(settings) : saved;
        }

        /// <summary>A setting from a settings array, or 0 when the array doesn't have it.</summary>
        private static int SettingAt(int[] settings, int slot)
        {
            return settings != null && slot < settings.Length ? settings[slot] : 0;
        }

        /// <summary>A settings save's fields, or null when it isn't a readable save.</summary>
        private static string[] SettingsFields(string saved)
        {
            if (saved == null || saved.Length == 0) return null;
            string[] fields = saved.Split('|');
            if (ParseInt(fields[SettingsFormatField], 0) < 1) return null;
            return fields;
        }

        // ---- Cosmetic choices (ADR-0005, ADR-0009) ---------------------------
        // A player's cosmetic choices are one PlayerData string for the whole world, one
        // Cosmetic ID per catalog slot (GolfCatalog.Slot*), "" where nothing is chosen:
        //
        //   format|colour|pattern|trail|putter head
        //
        // The save holds what the player chose, not what the world shows: a choice no longer in
        // the catalog shows the slot's default (GolfCatalog) but stays saved, so it comes back if
        // the creator restores the entry. Versioned like the settings, with its own format: a
        // field is only ever added at the end, and adding one raises CosmeticsFormat (keep a
        // frozen fixture for every format). A save from a newer format still applies the
        // choices this build knows, but is never overwritten.

        /// <summary>The cosmetics format this build writes.</summary>
        public const int CosmeticsFormat = 1;
        /// <summary>The PlayerData key of the player's cosmetic choices.</summary>
        public const string CosmeticsSaveKey = SaveKeyPrefix + "cosmetics";
        private const int CosmeticsFormatField = 0;
        private const int CosmeticsFirstField = 1;

        /// <summary>One choice per slot, nothing chosen: "" in each.</summary>
        public static string[] NoCosmeticsChosen()
        {
            string[] chosen = new string[GolfCatalog.SlotCount];
            for (int i = 0; i < chosen.Length; i++) chosen[i] = "";
            return chosen;
        }

        /// <summary>Choices as a kit holds them: exactly one per slot, "" for any missing (null, or not sent).</summary>
        public static string[] CosmeticsFrom(string[] ids)
        {
            string[] chosen = NoCosmeticsChosen();
            for (int i = 0; ids != null && i < ids.Length && i < chosen.Length; i++)
            {
                if (ids[i] != null) chosen[i] = ids[i];
            }
            return chosen;
        }

        /// <summary>Cosmetic choices as saved: the format, then one Cosmetic ID per slot.</summary>
        public static string EncodeCosmetics(string[] chosen)
        {
            string[] ids = CosmeticsFrom(chosen);
            string saved = IntText(CosmeticsFormat);
            for (int i = 0; i < ids.Length; i++) saved += "|" + ids[i];
            return saved;
        }

        /// <summary>The choices in a save: nothing chosen in a slot it doesn't hold, or when nothing readable is saved.</summary>
        public static string[] DecodeCosmetics(string saved)
        {
            string[] fields = CosmeticsFields(saved);
            string[] chosen = NoCosmeticsChosen();
            if (fields == null) return chosen;
            for (int i = 0; i < chosen.Length && CosmeticsFirstField + i < fields.Length; i++) chosen[i] = fields[CosmeticsFirstField + i];
            return chosen;
        }

        /// <summary>The choices were saved by a newer format: they still apply, but must never be overwritten.</summary>
        public static bool IsCosmeticsSaveReadOnly(string saved)
        {
            string[] fields = CosmeticsFields(saved);
            return fields != null && ParseInt(fields[CosmeticsFormatField], 0) > CosmeticsFormat;
        }

        /// <summary>
        /// What the cosmetics save should hold now. Returns it unchanged when it is read-only or
        /// already holds these choices (with nothing saved, nothing chosen), so the caller writes
        /// only when a choice changed.
        /// </summary>
        public static string NextCosmeticsSave(string saved, string[] chosen)
        {
            if (saved == null) saved = "";
            if (IsCosmeticsSaveReadOnly(saved)) return saved;
            string[] held = DecodeCosmetics(saved);
            string[] wanted = CosmeticsFrom(chosen);
            for (int i = 0; i < held.Length; i++)
            {
                if (held[i] != wanted[i]) return EncodeCosmetics(wanted);
            }
            return saved;
        }

        /// <summary>The same choice in every slot (missing ones read as nothing chosen).</summary>
        public static bool SameCosmetics(string[] a, string[] b)
        {
            string[] x = CosmeticsFrom(a), y = CosmeticsFrom(b);
            for (int i = 0; i < x.Length; i++)
            {
                if (x[i] != y[i]) return false;
            }
            return true;
        }

        /// <summary>A cosmetics save's fields, or null when it isn't a readable save.</summary>
        private static string[] CosmeticsFields(string saved)
        {
            if (saved == null || saved.Length == 0) return null;
            string[] fields = saved.Split('|');
            if (ParseInt(fields[CosmeticsFormatField], 0) < 1) return null;
            return fields;
        }

        /// <summary>This kit's settings, in the units they are saved in.</summary>
        public int[] GetSettings()
        {
            int[] settings = new int[SettingCount];
            settings[SettingFreeSwing] = freeSwing ? 1 : 0;
            settings[SettingAimGuide] = showAimGuide ? 1 : 0;
            settings[SettingAutoSize] = autoSize ? 1 : 0;
            settings[SettingLength] = Mathf.RoundToInt(manualLength * 1000f);
            settings[SettingHeadScale] = Mathf.RoundToInt(headScale * 1000f);
            settings[SettingEasierPutting] = easierPutting;
            settings[SettingVolume] = Mathf.RoundToInt(volume * 100f);
            settings[SettingHaptics] = haptics ? 1 : 0;
            settings[SettingOtherTrails] = showOtherTrails ? 1 : 0;
            settings[SettingFit] = Mathf.RoundToInt(fitPerEyeHeight * 1000f);
            return settings;
        }

        /// <summary>
        /// Use these settings (as GetSettings gives them), kept within the world's limits, and
        /// resize the putter to match. Doesn't save them: this is how saved settings come back.
        /// </summary>
        public void SetSettings(int[] settings)
        {
            if (settings == null || settings.Length < SettingCount) return;
            freeSwing = settings[SettingFreeSwing] != 0;
            showAimGuide = settings[SettingAimGuide] != 0;
            autoSize = settings[SettingAutoSize] != 0;
            manualLength = settings[SettingLength] / 1000f;
            headScale = settings[SettingHeadScale] / 1000f;
            easierPutting = ChosenEasierPutting(settings[SettingEasierPutting]);
            volume = Mathf.Clamp01(settings[SettingVolume] / 100f);
            haptics = settings[SettingHaptics] != 0;
            showOtherTrails = settings[SettingOtherTrails] != 0;
            fitPerEyeHeight = settings[SettingFit] > 0 ? settings[SettingFit] / 1000f : 0f;
            TellManagerLocalSettings();
            if (manager != null)
            {
                manualLength = Mathf.Clamp(manualLength, manager.minLength, manager.maxLength);
                headScale = Mathf.Clamp(headScale, manager.minHeadScale, manager.maxHeadScale);
            }
            _ApplyPutterSize();
            if (putter != null) putter._RefreshPuttingMethod();
        }

        // ---- Haptics (ADR-0005) --------------------------------------------
        // VR only: putt contact (stronger for harder putts), rack ticks and panel presses. A
        // pulse is (seconds, amplitude 0 to 1, frequency in Hz), as PlayHapticEventInHand takes it.

        /// <summary>Haptics play: the player is in VR (the only input with controllers to buzz) and has them on.</summary>
        public static bool PlaysHaptics(bool inVR, bool hapticsOn)
        {
            return inVR && hapticsOn;
        }

        /// <summary>The putter-hand pulse for a putt of this strength (0 to 1, GolfSoundSet.StrengthOf).</summary>
        public static Vector3 PuttPulse(float strength)
        {
            float s = Mathf.Clamp01(strength);
            return new Vector3(Mathf.Lerp(0.02f, 0.08f, s), Mathf.Lerp(0.25f, 1f, s), 320f);
        }

        /// <summary>The tick when the putter is taken from or put back on the rack.</summary>
        public static Vector3 RackPulse()
        {
            return new Vector3(0.02f, 0.5f, 200f);
        }

        /// <summary>The tick when a panel button is pressed.</summary>
        public static Vector3 PressPulse()
        {
            return new Vector3(0.015f, 0.35f, 250f);
        }

        /// <summary>The volume one step (1 louder, -1 quieter) from this one, in tenths from silent (0) to full (1).</summary>
        public static float SteppedVolume(float current, int step)
        {
            int tenths = step > 0 ? Mathf.FloorToInt(current * 10f + 0.001f) + 1 : Mathf.CeilToInt(current * 10f - 0.001f) - 1;
            return Mathf.Clamp(tenths, 0, 10) / 10f;
        }

        /// <summary>
        /// Owner: the settings that change how the local player's whole game plays out for them
        /// (what they hear, whose trails they see) are kept on the manager, where every kit reads them.
        /// </summary>
        private void TellManagerLocalSettings()
        {
            if (!isOwner || manager == null) return;
            manager.SetListenerVolume(volume);
            manager.SetShowOtherTrails(showOtherTrails);
        }

        /// <summary>An easier putting setting as one of its three values (any other on counts as on).</summary>
        private static int ChosenEasierPutting(int value)
        {
            if (value < 0) return EasierPuttingNotChosen;
            return value == EasierPuttingOff ? EasierPuttingOff : EasierPuttingOn;
        }

        // Numbers are written and read with a plain '-' whatever the player's locale, since
        // int.ToString and int.TryParse follow the current culture's minus sign.

        private static string IntText(int value)
        {
            return value < 0 ? "-" + (-value).ToString() : value.ToString();
        }

        private static int ParseInt(string s, int fallback)
        {
            if (s == null || s.Length == 0) return fallback;
            bool negative = s[0] == '-';
            string digits = negative ? s.Substring(1) : s;
            if (digits.Length == 0 || digits[0] < '0' || digits[0] > '9') return fallback;
            int value;
            if (!int.TryParse(digits, out value)) return fallback;
            return negative ? -value : value;
        }

        private bool ownerKnown;

        private void InitOwner()
        {
            if (ownerKnown) return;
            ownerPlayer = Networking.GetOwner(gameObject);
            if (ownerPlayer == null || !Utilities.IsValid(ownerPlayer)) return;
            ownerKnown = true;
            isOwner = ownerPlayer.isLocal;
            ownerName = ownerPlayer.displayName;
            if (isOwner && !ownerChecking)
            {
                ownerChecking = true;
                SendCustomEventDelayedSeconds(nameof(_OwnerCheck), LeftAloneCheckSeconds);
            }
        }

        public string GetOwnerName() { return ownerName; }

        private void Start()
        {
            InitOwner();
            KeepDefaultSettings();
            ApplyCosmetics();
            if (ball != null)
            {
                ball.SetPuppet(!isOwner);
                if (!IsRoundActive()) ball._Hide();
            }
            if (putter != null)
            {
                putter.SetOwnerMode(isOwner, ownerPlayer);
                putter.SetShown(GolfPutter.IsShown(isOwner, round));
            }
            if (statusRoot != null) statusRoot.gameObject.SetActive(false);
            if (isOwner)
            {
                TellManagerLocalSettings();
                PlacePutter();
                SyncNow();
            }
        }

        // ---- Queries -------------------------------------------------------

        public bool IsOwnerLocal() { return isOwner; }
        public GolfCourse GetCourse() { return course; }

        /// <summary>A round is under way: a hole is being played or has just finished.</summary>
        public bool IsRoundActive() { return IsRoundUnderWay(round); }

        /// <summary>No hole is being played right now (finished, or no round under way).</summary>
        public bool IsHoleFinished() { return RoundPhase(round) != PhasePlaying; }

        public int GetHoleIndex() { return RoundHoleCount(round) > 0 ? RoundHole(round) : -1; }
        public int GetStrokesThisHole() { return RoundStrokes(round); }

        public GolfHole GetCurrentHole()
        {
            int holeIndex = GetHoleIndex();
            if (course == null || holeIndex < 0 || holeIndex >= course.GetHoleCount()) return null;
            return course.holes[holeIndex];
        }

        /// <summary>Score on hole i of the current course: NotPlayed, BlankSkip, or the strokes it took.</summary>
        public int GetHoleScore(int i) { return RoundScore(round, i); }

        /// <summary>Holes finished so far, blank skips included.</summary>
        public int GetHolesPlayed()
        {
            int n = 0;
            int count = RoundHoleCount(round);
            for (int i = 0; i < count; i++)
            {
                if (RoundScore(round, i) != NotPlayed) n++;
            }
            return n;
        }

        /// <summary>Total minus par of the holes scored so far.</summary>
        public int GetToPar()
        {
            if (course == null) return 0;
            int diff = 0;
            int count = RoundHoleCount(round);
            for (int i = 0; i < count && i < course.GetHoleCount(); i++)
            {
                int s = RoundScore(round, i);
                if (s > 0 && course.holes[i] != null) diff += s - course.holes[i].par;
            }
            return diff;
        }

        public int GetTotal() { return RoundTotal(round); }

        // ---- Round flow (owner) --------------------------------------------
        // Each step gathers an event, runs it through StepRound, then applies
        // what the new round says happened.

        public void StartCourse(GolfCourse newCourse)
        {
            if (!isOwner || newCourse == null || newCourse.GetHoleCount() == 0) return;
            // A round under way on another course leaves it and stays resumable there.
            if (StartAbandonsRound(round, course == newCourse)) _AbandonRound();
            course = newCourse;
            round = NewRound(course.GetHoleCount());
            staleAdvances = queuedAdvances;
            ApplyRoundEvent(EventStartRound);
        }

        // ---- The putter (owner) ---------------------------------------------
        // Not held, the putter rests on the nearest course's rack while no round is under way,
        // and waits standing beside the ball during one (GolfPutter.PutterPlace). Taking it from
        // a rack starts or resumes a round on that course.

        // The course whose rack the putter rests on, or null when it isn't on a rack.
        private GolfCourse rackCourse;

        /// <summary>The owner took the putter: from a rack, that starts or resumes a round on the rack's course.</summary>
        public void _OnPutterTaken()
        {
            if (!isOwner || manager == null) return;
            GolfCourse from = rackCourse;
            rackCourse = null;
            if (from != null) RackFeedback(from);
            if (from == null)
            {
                // Not from a rack: from beside the ball, or in a world whose courses have none.
                if (IsRoundActive() || putter == null) return;
                from = manager.GetNearestCourse(putter.transform.position);
                if (from == null) return;
            }
            int take = GolfPutter.TakeFromRack(round, course == from, HasSavedRound(from));
            if (take == GolfPutter.TakeResumes && ResumeSavedRound(from)) return;
            if (take != GolfPutter.TakeKeepsRound) StartCourse(from);
        }

        /// <summary>The owner let go of the putter: it goes where it belongs.</summary>
        public void _OnPutterDropped()
        {
            GolfCourse before = rackCourse;
            PlacePutter();
            // Let go out of a round: it goes back on the rack, and the player hears and feels it.
            if (rackCourse != null && rackCourse != before) RackFeedback(rackCourse);
        }

        /// <summary>Owner: put the putter where it belongs, unless it is in the hand.</summary>
        private void PlacePutter()
        {
            if (!isOwner || putter == null || manager == null) return;
            int place = GolfPutter.PutterPlace(round, putter.IsHeld());
            if (place == GolfPutter.PlaceRack)
            {
                RackPutter(manager.GetCourseWithNearestRack(OwnerPosition()));
            }
            else if (place == GolfPutter.PlaceBesideBall)
            {
                rackCourse = null;
                GolfHole hole = GetCurrentHole();
                Vector3 cup = hole != null && hole.cup != null ? hole.cup.position : sRestPos;
                Vector3 owner = OwnerPosition();
                Vector3 spot = OnSurface(GolfPutter.WaitingSpot(sRestPos, ball.radius, cup, owner));
                putter._StandAt(spot, GolfPutter.WaitingFacing(sRestPos, cup, owner));
            }
        }

        // What a waiting putter can stand on: not players, pickups, UI, mirrors, triggers or the ball.
        private const int StandOnSkipsLayers = (1 << 2) | (1 << 5) | (1 << 9) | (1 << 10) | (1 << 12) | (1 << 13) | (1 << 14) | (1 << 18) | (1 << 19);

        /// <summary>
        /// The surface at a spot beside the ball, so on a slope or next to a rail the putter stands
        /// on what is there (the green, or the top of the rail) rather than in it; the spot itself if
        /// nothing is found close by.
        /// </summary>
        private Vector3 OnSurface(Vector3 spot)
        {
            const float reach = 0.3f;
            int mask = ~(StandOnSkipsLayers | (1 << ball.gameObject.layer));
            RaycastHit hit;
            if (Physics.Raycast(spot + Vector3.up * reach, Vector3.down, out hit, reach * 2f, mask, QueryTriggerInteraction.Ignore)) return hit.point;
            return spot;
        }

        /// <summary>Stand the putter on a course's rack (left where it is if the course has none).</summary>
        private void RackPutter(GolfCourse c)
        {
            if (c == null || c.putterRack == null) return;
            rackCourse = c;
            putter._StandAt(c.putterRack.position, c.putterRack.forward);
        }

        private Vector3 OwnerPosition()
        {
            if (ownerPlayer == null || !Utilities.IsValid(ownerPlayer)) return putter != null ? putter.transform.position : transform.position;
            return ownerPlayer.GetPosition();
        }

        /// <summary>Called by the putter when a valid hit happens.</summary>
        public void TakeStroke(Vector3 velocity)
        {
            if (!isOwner || IsHoleFinished()) return;
            Vector3 start = ball.GetCentre();
            if (!ball.Strike(velocity)) return;
            sStrokeId++;
            sStrokeStart = start;
            sStrokeVel = velocity;
            sStrokeServerTime = Networking.GetServerTimeInSeconds();
            sBallState = BallMoving;
            if (putter != null && manager != null) Pulse(putter.GetHand(), PuttPulse(manager.PuttStrength(velocity)));
            ApplyRoundEvent(EventPutt);
        }

        /// <summary>Panel button: back to last spot, +1.</summary>
        public void _ResetBall()
        {
            if (!isOwner || IsHoleFinished() || ball.IsSunk()) return;
            ball._ReturnToLastRest();
            _OnBallPenalty(EventReset);
        }

        /// <summary>Panel button: give up on this hole.</summary>
        public void _SkipHole()
        {
            if (!isOwner || IsHoleFinished()) return;
            ApplyRoundEvent(EventSkip);
        }

        // A skip moving on to the next hole (or finishing the round): it plays only its click.
        private bool skipping;

        /// <summary>
        /// Abandon the round: it leaves the course (ball hidden for everyone) and is kept as
        /// that course's saved round, to be resumed later.
        /// </summary>
        public void _AbandonRound()
        {
            if (!isOwner || !IsRoundActive()) return;
            ApplyRoundEvent(EventAbandon);
        }

        public void _RestartRound()
        {
            if (course == null) return;
            StartCourse(course);
        }

        /// <summary>Move on from a finished hole.</summary>
        public void _AdvanceHole()
        {
            if (!isOwner) return;
            ApplyRoundEvent(EventNextHole);
        }

        /// <summary>The delayed move to the next tee after a sink or the max-stroke cap.</summary>
        public void _AdvanceHoleAfterDelay()
        {
            queuedAdvances--;
            if (staleAdvances > 0)
            {
                // Queued for a round that has since been restarted or resumed.
                staleAdvances--;
                return;
            }
            _AdvanceHole();
        }

        /// <summary>Run one event through the round rules and apply the result.</summary>
        /// <remarks>Re-entered when applying starts the next hole or ends the round, hence RecursiveMethod.</remarks>
        [RecursiveMethod]
        private void ApplyRoundEvent(int roundEvent)
        {
            int[] before = round;
            round = StepRound(round, roundEvent, manager.maxStrokesPerHole, manager.skipScoresMax);
            if (RestartsStrokeClock(before, round)) lastStrokeTime = Time.time;
            // What this step did; applying it can step the round again (BeginHole on a hole with no tee).
            int[] stepped = round;
            int sound = GolfSoundSet.RoundSound(roundEvent, stepped, skipping);
            if (sound != GolfSoundSet.SoundNone) PlayResult(sound);

            if (HasOutcome(stepped, OutcomeRoundAbandoned)) LeaveCourse();
            else if (HasOutcome(stepped, OutcomeRoundFinished)) EndRound();
            else if (HasOutcome(stepped, OutcomeHoleStarted)) BeginHole();
            else
            {
                SyncNow();
                UpdateStatus();
                PlacePutter();   // a putter waiting beside the ball follows it to its new rest spot
            }

            // The rules say when the save is due; SaveCourse skips a write that changes nothing.
            if (HasOutcome(stepped, OutcomeSaveNow)) SaveCourse();

            if (!HasOutcome(stepped, OutcomeHoleFinished)) return;
            ball._HoleFinished();   // its flag shows again, even with the ball still beside the cup
            // A skip moves on at once; a sink or the max-stroke cap waits a moment.
            if (roundEvent == EventSkip)
            {
                skipping = true;
                _AdvanceHole();
                skipping = false;
            }
            else
            {
                queuedAdvances++;
                SendCustomEventDelayedSeconds(nameof(_AdvanceHoleAfterDelay), manager.sinkAdvanceDelay);
            }
        }

        private void BeginHole()
        {
            GolfHole hole = GetCurrentHole();
            if (hole == null || hole.tee == null)
            {
                ApplyRoundEvent(EventEndRound);
                return;
            }
            ball.PlaceOnSurface(hole.tee.position, hole);
            sBallState = BallAtRest;
            sRestPos = ball.GetCentre();
            SyncNow();
            UpdateStatus();
            PlacePutter();
        }

        /// <summary>The round was abandoned: hide the ball for everyone and keep the round as the saved round.</summary>
        private void LeaveCourse()
        {
            // A move to the next tee still queued belongs to the round that left.
            staleAdvances = queuedAdvances;
            HideBall();   // the save keeps the round, its strokes and the last rest spot, to resume from
        }

        private void EndRound()
        {
            HideBall();   // the save clears the saved round; an eligible round may set the best
            // The putter goes back to the rack, even from the hand (letting go puts it there).
            if (putter != null) putter._Release();
        }

        /// <summary>
        /// The round is no longer on the course: hide the ball for everyone and put a putter that
        /// isn't held back on the rack.
        /// </summary>
        private void HideBall()
        {
            ball._Hide();
            sBallState = BallHidden;
            SyncNow();
            UpdateStatus();
            PlacePutter();
        }

        // ---- Settings (owner, from the panel) ------------------------------

        // Each change is saved at once (if it really changed anything), so it is there on the
        // player's next visit.

        public void SetFreeSwing(bool value)
        {
            freeSwing = value;
            SaveSettings();
        }

        public void SetShowAimGuide(bool value)
        {
            showAimGuide = value;
            SaveSettings();
        }

        /// <summary>Easier putting as saved: EasierPuttingOn, EasierPuttingOff or EasierPuttingNotChosen.</summary>
        public int GetEasierPutting() { return easierPutting; }

        /// <summary>Whether easier putting is on for the input the local player uses now.</summary>
        public bool UsesEasierPutting()
        {
            return GolfPutter.UsesEasierPutting(easierPutting, CurrentInput());
        }

        /// <summary>The local player's input now (GolfPutter.Input*), as the putter reads it.</summary>
        private int CurrentInput()
        {
            return putter != null ? putter.CurrentInput() : GolfPutter.InputDesktop;
        }

        /// <summary>
        /// Panel button: switch easier putting from what the player has with their input now, and
        /// keep that choice (on touch, where it is always on, nothing changes).
        /// </summary>
        public void _ToggleEasierPutting()
        {
            if (!isOwner) return;
            easierPutting = GolfPutter.ToggledEasierPutting(easierPutting, CurrentInput());
            SaveSettings();
            if (putter != null) putter._RefreshPuttingMethod();
        }

        /// <summary>Panel button: the volume one step louder (1) or quieter (-1).</summary>
        public void StepVolume(int step)
        {
            volume = SteppedVolume(volume, step);
            if (isOwner && manager != null) manager.SetListenerVolume(volume);
            SaveSettings();
        }

        /// <summary>Panel button: VR haptics on or off.</summary>
        public void _ToggleHaptics()
        {
            haptics = !haptics;
            SaveSettings();
        }

        /// <summary>Panel button: show or hide other players' trails (from their next putt).</summary>
        public void _ToggleOtherTrails()
        {
            if (!isOwner) return;
            showOtherTrails = !showOtherTrails;
            if (manager != null) manager.SetShowOtherTrails(showOtherTrails);
            SaveSettings();
        }

        /// <summary>Panel button: the putter back to the world's Auto length (half the eye height by default), dropping any fit.</summary>
        public void _SetAutoSize()
        {
            autoSize = true;
            fitPerEyeHeight = 0f;
            _ApplyPutterSize();
            SaveSettings();
        }

        /// <summary>
        /// Panel button: the putter this much longer (or shorter, below 0), within the world's
        /// limits. The new length is kept as a share of eye height, like a fit, so it still
        /// follows the avatar's size.
        /// </summary>
        public void NudgeLength(float delta)
        {
            if (manager == null) return;
            float current = putter != null ? putter.GetLength() : manualLength;
            autoSize = false;
            manualLength = Mathf.Clamp(current + delta, manager.minLength, manager.maxLength);
            fitPerEyeHeight = GolfPutter.NudgedLengthPerEyeHeight(current, delta, LocalEyeHeight(), manager.minLength, manager.maxLength);
            _ApplyPutterSize();
            SaveSettings();
        }

        // ---- Fit -------------------------------------------------------------
        // Fit counts down so the player can put their hand where they grip the putter, sitting
        // or standing, then sets the length from that hand's height above their feet and where
        // it holds the putter (GolfPutter.FitLength: the fixed grip, or in VR where they grabbed
        // the putter they hold), kept as a share of eye height so it follows the avatar. The
        // countdown is a few one-off delayed events, nothing per frame; the station shows it.

        /// <summary>Seconds Fit counts down before it measures the hand.</summary>
        public const int FitCountdownSeconds = 3;
        /// <summary>How long the station says what Fit did, seconds.</summary>
        private const float FitResultSeconds = 6f;
        private int fitSecondsLeft;
        // What the last fit did: the length it set, -1 if it couldn't measure, 0 nothing to say.
        private float fitResult;
        private float fitResultUntil;

        /// <summary>Panel button: start Fit's countdown (a press while it counts does nothing).</summary>
        public void _StartFit()
        {
            if (!isOwner || fitSecondsLeft > 0) return;
            fitSecondsLeft = FitCountdownSeconds;
            fitResult = 0f;
            SendCustomEventDelayedSeconds(nameof(_FitTick), 1f);
        }

        /// <summary>One second of Fit's countdown; at the end, measure the hand.</summary>
        public void _FitTick()
        {
            if (fitSecondsLeft <= 0) return;
            fitSecondsLeft--;
            if (fitSecondsLeft > 0)
            {
                SendCustomEventDelayedSeconds(nameof(_FitTick), 1f);
                return;
            }
            FitToHand();
        }

        /// <summary>Seconds left in Fit's countdown, 0 when it isn't counting.</summary>
        public int GetFitSecondsLeft() { return fitSecondsLeft; }

        /// <summary>What the last fit did, while the station still shows it: the length it set, -1 if it couldn't measure, else 0.</summary>
        public float GetFitResult() { return Time.time < fitResultUntil ? fitResult : 0f; }

        /// <summary>Owner: set the putter's length from the hand Fit measures (GolfPutter.FitHandHeight) and save it.</summary>
        private void FitToHand()
        {
            fitResultUntil = Time.time + FitResultSeconds;
            fitResult = -1f;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null || manager == null || putter == null) return;
            float feet = local.GetPosition().y;
            float left = local.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position.y - feet;
            float right = local.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position.y - feet;
            int holding = putter.IsHeld() ? (int)putter.GetHand() : GolfPutter.HandNone;
            float lean = local.IsUserInVR() ? GolfPutter.VRLeanDegrees : 0f;
            float length = GolfPutter.FitLength(GolfPutter.FitHandHeight(left, right, holding), putter.GetFitGripFromTop(), lean);
            float fit = GolfPutter.LengthPerEyeHeight(length, local.GetAvatarEyeHeightAsMeters());
            if (fit <= 0f) return;

            autoSize = false;
            fitPerEyeHeight = fit;
            _ApplyPutterSize();
            manualLength = putter.GetLength();   // what a build from before Fit shows
            fitResult = manualLength;
            SaveSettings();
        }

        /// <summary>The fit as a share of eye height, for the putter's length (0 = none).</summary>
        public float GetFitPerEyeHeight() { return fitPerEyeHeight; }

        private static float LocalEyeHeight()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            return local != null ? local.GetAvatarEyeHeightAsMeters() : 0f;
        }

        public void NudgeHeadScale(float delta)
        {
            headScale = Mathf.Clamp(headScale + delta, manager.minHeadScale, manager.maxHeadScale);
            _ApplyPutterSize();
            SaveSettings();
        }

        /// <summary>Owner: recompute the putter's size and tell everyone.</summary>
        public void _ApplyPutterSize()
        {
            if (putter == null) return;
            putter._ApplySize();
            if (!isOwner) return;
            sPutterLength = putter.GetLength();
            sHeadScale = putter.GetHeadScale();
            SyncNow();
            PlacePutter();   // a standing putter of a new length still stands on its head
        }

        // ---- Cosmetics -----------------------------------------------------
        // The owner picks; the choice is saved at once and synced, and every copy of the kit
        // shows it through the world's catalog (a choice the catalog doesn't have shows the
        // slot's default, without touching the save).

        // The choices as saved: one Cosmetic ID per slot, "" where nothing is chosen
        // (GolfCatalog.SlotCount entries; U# can't call a method in a field initializer).
        private string[] cosmetics = new string[] { "", "", "", "" };
        // The owner picked before their saved data loaded: that pick wins over the old save.
        private bool pickedBeforeRestore;
        // The player id the automatic colour was worked out from (-1: not yet).
        private int appliedPlayerId = -1;
        private Color ballColour = new Color(1f, 1f, 1f, 1f);
        private Texture2D ballPattern;
        private GameObject headArt;

        /// <summary>The colour a choice shows: through the catalog, or the automatic colour in a world without one.</summary>
        public static Color ChosenColour(GolfCatalog catalog, string[] chosen, int playerId)
        {
            string id = CosmeticsFrom(chosen)[GolfCatalog.SlotColour];
            return catalog != null ? catalog.ColourOf(id, playerId) : GolfCatalog.AutomaticColour(playerId);
        }

        /// <summary>The pattern's mask a choice shows, or null for Plain (and in a world without a catalog).</summary>
        public static Texture2D ChosenPattern(GolfCatalog catalog, string[] chosen)
        {
            return catalog != null ? catalog.PatternOf(CosmeticsFrom(chosen)[GolfCatalog.SlotPattern]) : null;
        }

        /// <summary>
        /// The trail's art a choice shows, or null when it draws no trail: No trail, a choice the catalog doesn't
        /// have, a world without a catalog, or a world with the trail slot off (the choice stays saved).
        /// </summary>
        public static GameObject ChosenTrail(GolfCatalog catalog, string[] chosen, bool worldAllowsTrails)
        {
            if (catalog == null || !worldAllowsTrails) return null;
            return catalog.TrailOf(CosmeticsFrom(chosen)[GolfCatalog.SlotTrail]);
        }

        /// <summary>The head's art a choice shows, or null for the putter's own standard head (and in a world without a catalog).</summary>
        public static GameObject ChosenHead(GolfCatalog catalog, string[] chosen)
        {
            return catalog != null ? catalog.HeadOf(CosmeticsFrom(chosen)[GolfCatalog.SlotHead]) : null;
        }

        private GolfCatalog Catalog() { return manager != null ? manager.catalog : null; }

        /// <summary>The ball's colour as everyone sees it (the scoreboard's dot).</summary>
        public Color GetBallColour() { return ballColour; }

        /// <summary>The ball's pattern mask, or null for Plain.</summary>
        public Texture2D GetBallPattern() { return ballPattern; }

        /// <summary>The Cosmetic ID chosen in a slot (GolfCatalog.Slot*), "" if none.</summary>
        public string GetCosmetic(int slot)
        {
            return slot >= 0 && slot < cosmetics.Length ? cosmetics[slot] : "";
        }

        /// <summary>Owner, from the cosmetics page: pick the next (step 1) or previous (-1) entry in a slot.</summary>
        public void _StepCosmetic(int slot, int step)
        {
            GolfCatalog catalog = Catalog();
            if (!isOwner || catalog == null || slot < 0 || slot >= GolfCatalog.SlotCount) return;
            cosmetics[slot] = GolfCatalog.SteppedId(catalog.SlotIds(slot), cosmetics[slot], step);
            if (!dataRestored) pickedBeforeRestore = true;
            ApplyCosmetics();
            SaveCosmetics();
            SyncNow();
        }

        /// <summary>Show the choices on this copy of the kit.</summary>
        private void ApplyCosmetics()
        {
            int playerId = OwnerPlayerId();
            appliedPlayerId = playerId;
            GolfCatalog catalog = Catalog();
            ballColour = ChosenColour(catalog, cosmetics, playerId < 0 ? 0 : playerId);
            ballPattern = ChosenPattern(catalog, cosmetics);
            if (ball != null)
            {
                ball.SetLook(ballColour, ballPattern);
                ball.SetTrail(ChosenTrail(catalog, cosmetics, manager != null && manager.allowTrails), ballColour);
            }
            headArt = ChosenHead(catalog, cosmetics);
            if (putter != null) putter.SetHead(headArt, ballColour);
        }

        /// <summary>The art of the putter head the player shows, or null for the standard head (the start station's preview).</summary>
        public GameObject GetHeadArt() { return headArt; }

        /// <summary>The owner's player id, or -1 while VRChat hasn't said who owns this kit.</summary>
        private int OwnerPlayerId()
        {
            InitOwner();
            return ownerPlayer != null && Utilities.IsValid(ownerPlayer) ? ownerPlayer.playerId : -1;
        }

        // ---- Events from the ball -----------------------------------------
        // Underscore prefix: Udon blocks these from being called over the network.

        public void _OnBallRest()
        {
            if (!isOwner || IsHoleFinished()) return;
            sBallState = BallAtRest;
            sRestPos = ball.GetCentre();
            ApplyRoundEvent(EventBallAtRest);
        }

        public void _OnBallSunk()
        {
            if (!isOwner || IsHoleFinished()) return;
            sBallState = BallSunk;
            ApplyRoundEvent(EventSink);
        }

        /// <summary>A penalty stroke; penaltyEvent is EventOutOfBounds, EventHazard, EventStuck or EventReset.</summary>
        public void _OnBallPenalty(int penaltyEvent)
        {
            if (!isOwner || IsHoleFinished()) return;
            sBallState = BallAtRest;
            sRestPos = ball.GetCentre();
            ApplyRoundEvent(penaltyEvent);
        }

        /// <summary>Remote copies: the local replay of a stroke came to rest.</summary>
        public void _OnPuppetRest()
        {
            if (isOwner) return;
            if (sBallState != BallAtRest) return;
            if (AwaitingPushReport())
            {
                // A moving piece pushed this copy of a resting ball. It pushed the owner's too, and
                // the owner reports where that came to rest: wait for the report, and go back to
                // the last rest spot if none comes.
                WaitToCorrectRest();
                return;
            }
            SnapToRest();
        }

        /// <summary>Seconds a remote copy waits at the end of a replay or push for the owner's rest spot.</summary>
        private const float RestCorrectionWaitSeconds = 4f;
        // The rest spot this remote copy was last put at.
        private Vector3 snappedRest;

        private void WaitToCorrectRest()
        {
            pendingRestCorrection = true;
            queuedRestDeadlines++;
            SendCustomEventDelayedSeconds(nameof(_RestCorrectionDue), RestCorrectionWaitSeconds);
        }

        /// <summary>Remote copies: the wait for the owner's rest spot ran out; snap to the last one reported.</summary>
        public void _RestCorrectionDue()
        {
            queuedRestDeadlines--;
            if (queuedRestDeadlines > 0) return;   // a later wait began since: its own deadline counts
            if (pendingRestCorrection) SnapToRest();
        }

        /// <summary>Remote copies: rest where the owner says, now.</summary>
        private void SnapToRest()
        {
            pendingRestCorrection = false;
            ball.SnapTo(sRestPos);
            snappedRest = sRestPos;
        }

        /// <summary>
        /// Remote copies: a moving piece pushed this copy, and the owner hasn't yet reported a new
        /// rest spot since this copy was last put at one.
        /// </summary>
        private bool AwaitingPushReport()
        {
            return ball.WasPushed() && sRestPos == snappedRest;
        }

        // ---- Saved rounds and personal bests (VRChat PlayerData) ------------
        // Each course's save is read and written whole through the static rules above.
        // It is written at each putt and once the ball is at rest, on the steps StepRound marks
        // with OutcomeSaveNow. Never otherwise mid-roll or every frame, and not when the save
        // already holds the same thing, because each write re-sends all of the player's
        // PlayerData. Leaving the instance can't write anything (the player is gone), so a rejoin
        // resumes from the last save with the strokes kept: leaving can't redo a hole, and leaving
        // mid-roll resumes at the putt's start spot (still the ball's rest spot) with that stroke
        // counted.

        private bool dataRestored;   // never read or write before VRChat has loaded our data

        public override void OnPlayerRestored(VRCPlayerApi player)
        {
            InitOwner();
            if (!isOwner || player == null || !player.isLocal) return;
            KeepDefaultSettings();
            dataRestored = true;
            RestoreSettings();
            RestoreCosmetics();
        }

        /// <summary>The save under this key as stored, or "" if there is none (or it isn't loaded yet).</summary>
        private string ReadSave(string key)
        {
            if (!dataRestored || ownerPlayer == null || key == null || key.Length == 0) return "";
            string saved;
            if (!PlayerData.TryGetString(ownerPlayer, key, out saved) || saved == null) return "";
            return saved;
        }

        /// <summary>This course's save as stored, or "" if there is none (or it isn't loaded yet).</summary>
        private string ReadCourseSave(GolfCourse c)
        {
            return ReadSave(CourseSaveKey(c));
        }

        // The world's default settings (the kit template's), kept before the player's own replace
        // them: a setting the save doesn't hold keeps its default.
        private int[] defaultSettings;

        private void KeepDefaultSettings()
        {
            if (defaultSettings == null) defaultSettings = GetSettings();
        }

        /// <summary>Owner: use the settings saved on an earlier visit, if any.</summary>
        private void RestoreSettings()
        {
            string saved = ReadSave(SettingsSaveKey);
            if (saved.Length == 0) return;
            SetSettings(DecodeSettings(saved, defaultSettings));
        }

        /// <summary>Owner: write the settings, if they changed from what is saved.</summary>
        private void SaveSettings()
        {
            if (!isOwner || !dataRestored) return;
            string saved = ReadSave(SettingsSaveKey);
            string next = NextSettingsSave(saved, GetSettings(), defaultSettings);
            if (next != saved) PlayerData.SetString(SettingsSaveKey, next);
        }

        /// <summary>Owner: show and sync the cosmetic choices saved on an earlier visit, if any.</summary>
        private void RestoreCosmetics()
        {
            if (pickedBeforeRestore)
            {
                // Picked while the save was still loading: keep the pick, and save it now.
                SaveCosmetics();
                return;
            }
            string saved = ReadSave(CosmeticsSaveKey);
            if (saved.Length == 0) return;
            cosmetics = DecodeCosmetics(saved);
            ApplyCosmetics();
            SyncNow();
        }

        /// <summary>Owner: write the cosmetic choices, if they changed from what is saved.</summary>
        private void SaveCosmetics()
        {
            if (!isOwner || !dataRestored) return;
            string saved = ReadSave(CosmeticsSaveKey);
            string next = NextCosmeticsSave(saved, cosmetics);
            if (next != saved) PlayerData.SetString(CosmeticsSaveKey, next);
        }

        /// <summary>The player has a saved round on this course that they can resume.</summary>
        public bool HasSavedRound(GolfCourse c)
        {
            if (c == null) return false;
            return RoundHoleCount(DecodeSavedRound(ReadCourseSave(c), c.layoutVersion, c.GetHoleCount())) > 0;
        }

        /// <summary>
        /// Resume this course's saved round. Returns true on success. Does nothing while a round
        /// on this course is under way, since the save may be older than the round in play.
        /// </summary>
        public bool ResumeSavedRound(GolfCourse c)
        {
            if (!isOwner || c == null) return false;
            if (IsRoundActive() && course == c) return false;
            string saved = ReadCourseSave(c);
            int[] resumed = DecodeSavedRound(saved, c.layoutVersion, c.GetHoleCount());
            if (RoundHoleCount(resumed) == 0) return false;
            // Resuming here leaves a round under way on another course, which stays resumable there.
            if (StartAbandonsRound(round, course == c)) _AbandonRound();
            course = c;
            round = resumed;
            staleAdvances = queuedAdvances;

            if (IsHoleFinished())
            {
                // That hole was already finished: carry on from the next one.
                _AdvanceHole();
                return true;
            }
            lastStrokeTime = Time.time;
            Vector3 rest = course.transform.TransformPoint(DecodeSavedRest(saved));
            ball.SetHole(GetCurrentHole());
            ball.PlaceCentreAt(rest);
            sBallState = BallAtRest;
            sRestPos = rest;
            // The ball waits at rest. If the player left while their last allowed putt rolled,
            // the max-stroke cap ends the hole now, as it would have when the ball stopped.
            ApplyRoundEvent(EventBallAtRest);
            return true;
        }

        /// <summary>Best eligible-round total on a course, or 0 if none.</summary>
        public int GetPersonalBest(GolfCourse c)
        {
            if (c == null) return 0;
            return DecodeBest(ReadCourseSave(c), c.layoutVersion);
        }

        /// <summary>Write the current course's save, if the round changed what it should hold.</summary>
        private void SaveCourse()
        {
            if (!isOwner || course == null) return;
            string key = CourseSaveKey(course);
            if (!dataRestored || key.Length == 0) return;
            string saved = ReadCourseSave(course);
            string next = NextCourseSave(saved, course.layoutVersion, round, course.transform.InverseTransformPoint(sRestPos));
            if (next != saved) PlayerData.SetString(key, next);
        }

        // ---- Networking ----------------------------------------------------

        private void SyncNow()
        {
            if (!isOwner) return;
            sCourse = manager != null ? manager.GetCourseIndex(course) : -1;
            sRound = round;
            sCosmetics = CosmeticsFrom(cosmetics);
            RequestSerialization();
            TellScoreboards();
        }

        /// <summary>
        /// The round, scores or look may have changed: the scoreboards of the course this kit is on
        /// redraw (and of the course it just left, which drops or updates its row). The boards read
        /// the kits only then, never per frame.
        /// </summary>
        private void TellScoreboards()
        {
            if (scoreboardCourse != null && scoreboardCourse != course) scoreboardCourse._ScoresChanged();
            scoreboardCourse = course;
            if (course != null) course._ScoresChanged();
        }

        public override void OnDeserialization()
        {
            if (isOwner) return;

            // Cosmetics: a late joiner gets them with the first sync, like everything else. The
            // automatic colour is worked out again once the owner's player id is known.
            if (!SameCosmetics(sCosmetics, cosmetics) || OwnerPlayerId() != appliedPlayerId)
            {
                cosmetics = CosmeticsFrom(sCosmetics);
                ApplyCosmetics();
            }

            // Round and hole
            course = (manager != null && sCourse >= 0 && manager.courses != null && sCourse < manager.courses.Length)
                ? manager.courses[sCourse] : null;
            round = sRound != null ? sRound : new int[0];

            GolfHole hole = GetCurrentHole();
            if (hole != null) ball.SetHole(hole);

            // Ball
            if (sBallState == BallHidden)
            {
                ball._Hide();
                pendingRestCorrection = false;
            }
            else if (sBallState == BallMoving)
            {
                if (sStrokeId != appliedStrokeId)
                {
                    appliedStrokeId = sStrokeId;
                    ball.PlaceCentreAt(sStrokeStart);
                    // Within the replay distance the putt rolls here too: struck a moment ago on the
                    // owner's screen, it catches up so the moving pieces line up. Farther away it
                    // waits where it was putted from and appears at its rest spot (ADR-0008).
                    replayedStroke = ball.PlaysOutHere();
                    if (replayedStroke) ball.Replay(sStrokeVel, GolfBall.ReplayBehind(sStrokeServerTime, Networking.GetServerTimeInSeconds()));
                }
                pendingRestCorrection = false;
            }
            else if (sBallState == BallAtRest)
            {
                if (sStrokeId != appliedStrokeId) replayedStroke = false;   // a putt this copy never saw roll
                appliedStrokeId = sStrokeId;
                // Let a replay or push finish, then correct; give up after a few seconds. A pushed
                // copy already at rest keeps waiting for the owner's report of its own push.
                if (ball.IsMovingNow()) WaitToCorrectRest();
                else if (!(pendingRestCorrection && AwaitingPushReport())) SnapToRest();
            }
            else if (sBallState == BallSunk)
            {
                if (sStrokeId != appliedStrokeId) replayedStroke = false;
                appliedStrokeId = sStrokeId;
                // Dropped in where the replay sank it, or, for a putt this copy didn't replay (too far
                // away, sunk before a late joiner arrived, or a replay that ended elsewhere), appearing
                // at the cup and dropping in (GolfBall.SinkDropFrom), rather than sliding across the green.
                if (!ball.IsSunk()) ball._ForceSink();
                pendingRestCorrection = false;
            }

            // The owner's game reported a sink: the cup drop sounds here now, never from the replay,
            // and only where the putt was replayed: a ball beyond the replay distance drops in silently.
            if (replayedStroke && GolfSoundSet.PlaysCupDropOnReport(seenBallState, sBallState)) ball.PlaySound(GolfSoundSet.SoundCupDrop, 1f, 1f);
            seenBallState = sBallState;

            // Putter: its size, and shown only during the owner's round (not on a rack)
            if (putter != null)
            {
                putter.ApplyRemoteSize(sPutterLength, sHeadScale);
                putter.SetShown(GolfPutter.IsShown(false, round));
            }

            UpdateStatus();
            TellScoreboards();
        }

        // ---- Sound and haptics ------------------------------------------------
        // Ball sounds play at the ball (GolfBall.PlaySound) for everyone nearby. The owner's
        // results play at their head, and a click or the rack where it happened, for them only.

        // The last ball state this copy got from the owner, to hear each sink once (observers).
        private int seenBallState = GolfSoundSet.NoBallStateSeen;

        /// <summary>The sound set this kit's round plays: its course's own, or the world's; null when there is none.</summary>
        public GolfSoundSet GetSoundSet()
        {
            return SoundSetOf(course);
        }

        /// <summary>How far this kit's ball sounds carry, metres: its course's falloff.</summary>
        public float GetSoundFalloff()
        {
            return FalloffOf(course);
        }

        private static float FalloffOf(GolfCourse c)
        {
            return c != null ? c.soundFalloff : GolfCourse.DefaultSoundFalloff;
        }

        private GolfSoundSet SoundSetOf(GolfCourse c)
        {
            return GolfSoundSet.ActiveSet(c != null ? c.soundSet : null, manager != null ? manager.soundSet : null);
        }

        /// <summary>Owner: a result sound, at their head.</summary>
        private void PlayResult(int sound)
        {
            if (!isOwner || resultAudio == null || manager == null) return;
            GolfSoundSet set = GetSoundSet();
            if (set != null) set.Play(resultAudio, sound, manager.LoudnessFor(1f), 1f);
        }

        /// <summary>Owner: a sound only they hear, at a spot in the world, with that course's sounds (a panel's click, the rack).</summary>
        public void PlayLocalSound(int sound, Vector3 at, GolfCourse onCourse)
        {
            if (!isOwner || localAudio == null || manager == null) return;
            GolfSoundSet set = SoundSetOf(onCourse);
            if (set == null) return;
            localAudio.transform.position = at;
            localAudio.maxDistance = FalloffOf(onCourse);
            set.Play(localAudio, sound, manager.LoudnessFor(1f), 1f);
        }

        /// <summary>Owner: they pressed a panel button there: its click, and a tick in the hand that pressed it.</summary>
        public void PlayPressFeedback(Vector3 at, GolfCourse onCourse)
        {
            PlayLocalSound(GolfSoundSet.SoundClick, at, onCourse);
            // Which hand pressed is known from its Use press, which may come after the press itself.
            SendCustomEventDelayedFrames(nameof(_PressHaptic), 1);
        }

        /// <summary>The tick for a panel press, a frame after it.</summary>
        public void _PressHaptic()
        {
            if (manager != null) Pulse(manager.GetPressingHand(), PressPulse());
        }

        /// <summary>Owner: the putter came off or went back on a course's rack.</summary>
        private void RackFeedback(GolfCourse c)
        {
            if (c == null || c.putterRack == null) return;
            PlayLocalSound(GolfSoundSet.SoundRack, c.putterRack.position, c);
            if (putter != null) Pulse(putter.GetHand(), RackPulse());
        }

        /// <summary>Owner, in VR with haptics on: a pulse (PuttPulse, RackPulse, PressPulse) in one hand.</summary>
        private void Pulse(VRC_Pickup.PickupHand hand, Vector3 pulse)
        {
            if (!isOwner || hand == VRC_Pickup.PickupHand.None) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null || !PlaysHaptics(local.IsUserInVR(), haptics)) return;
            local.PlayHapticEventInHand(hand, pulse.x, pulse.y, pulse.z);
        }

        // ---- Timers (no per-frame work while idle) ---------------------------
        // The kit has no per-frame event: Udon would call it every frame for every player's kit,
        // in a round or not. What it does over time runs on timers instead, and only while needed.

        /// <summary>
        /// Owner, once a second: a round left alone too long is abandoned, and a putter still held
        /// is let go back to the rack (taking it from there resumes the round). Out of a round, the
        /// putter moves to whichever course's rack the player is nearest.
        /// </summary>
        public void _OwnerCheck()
        {
            if (!isOwner)
            {
                ownerChecking = false;
                return;
            }
            SendCustomEventDelayedSeconds(nameof(_OwnerCheck), LeftAloneCheckSeconds);
            if (IsRoundLeftAlone(round, lastStrokeTime, Time.time))
            {
                _AbandonRound();
                if (putter != null) putter._Release();
            }
            else if (rackCourse != null && manager != null)
            {
                GolfCourse nearest = manager.GetCourseWithNearestRack(OwnerPosition());
                if (nearest != rackCourse) RackPutter(nearest);
            }
        }

        /// <summary>While the status label is shown: keep it above the ball, facing the local player, each frame.</summary>
        public void _FollowStatus()
        {
            if (statusRoot == null || !statusRoot.gameObject.activeSelf)
            {
                statusFollowing = false;
                return;
            }
            SendCustomEventDelayedFrames(nameof(_FollowStatus), 1, EventTiming.LateUpdate);
            if (!ball.gameObject.activeSelf) return;
            Vector3 p = ball.GetCentre() + Vector3.up * statusHeight;
            statusRoot.position = p;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return;
            Vector3 head = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            Vector3 away = p - head;
            away.y = 0f;
            if (away.sqrMagnitude > 0.0001f) statusRoot.rotation = Quaternion.LookRotation(away);
        }

        // ---- Status display ------------------------------------------------

        /// <summary>The status label shows above the ball while a round is under way on a course; an idle kit's never does.</summary>
        public static bool ShowsStatus(int[] round, bool onCourse)
        {
            return onCourse && IsRoundUnderWay(round);
        }

        private void UpdateStatus()
        {
            if (statusText == null || statusRoot == null) return;
            if (!ShowsStatus(round, course != null))
            {
                if (course != null && RoundHoleCount(round) > 0)
                {
                    statusText.text = ownerName + "\n" + course.courseName + " done\nTotal " + GetTotal() + " (par " + course.GetTotalPar() + ")";
                    statusRoot.gameObject.SetActive(false);
                }
                else
                {
                    statusRoot.gameObject.SetActive(false);
                }
                return;
            }
            statusRoot.gameObject.SetActive(true);
            if (!statusFollowing)
            {
                statusFollowing = true;
                _FollowStatus();
            }
            GolfHole hole = GetCurrentHole();
            int par = hole != null ? hole.par : 0;
            int holeIndex = GetHoleIndex();
            string line1 = "Hole " + (holeIndex + 1) + "/" + course.GetHoleCount() + "  Par " + par;
            string line2;
            int s = RoundScore(round, holeIndex);
            if (IsHoleFinished() && s > 0)
            {
                line2 = s == 1 ? "Hole in one!" : "Done in " + s;
            }
            else
            {
                line2 = "Strokes " + RoundStrokes(round);
            }
            statusText.text = ownerName + "\n" + line1 + "\n" + line2 + "   Total " + GetTotal();
        }
    }
}
