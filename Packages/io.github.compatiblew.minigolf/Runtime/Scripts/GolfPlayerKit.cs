using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Persistence;
using VRC.SDKBase;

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
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class GolfPlayerKit : UdonSharpBehaviour
    {
        public GolfManager manager;
        public GolfBall ball;
        public GolfPutter putter;

        [Header("Status text above the ball (optional)")]
        public TextMeshPro statusText;
        [Tooltip("The status text's own transform (Udon can't read it from the text component).")]
        public Transform statusRoot;
        public float statusHeight = 0.3f;

        [Header("Player settings (defaults)")]
        public bool autoSize = true;
        public float manualLength = 0.9f;
        public float headScale = 1f;
        [Tooltip("Off = angle lock (aim, hold trigger, swing for power). On = full free swing.")]
        public bool freeSwing = false;
        public bool showAimGuide = true;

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
        [UdonSynced] private Vector3 sRestPos;
        [UdonSynced] private float sPutterLength = 0.9f;
        [UdonSynced] private float sHeadScale = 1f;

        // ---- Local round state ---------------------------------------------
        private GolfCourse course;
        private int[] round = new int[0];   // see Round rules below

        private bool isOwner;
        private VRCPlayerApi ownerPlayer;
        private string ownerName = "";
        private int appliedStrokeId = -1;
        // Delayed moves to the next tee that are still queued, and how many of them were
        // queued before the round was restarted or resumed (those must do nothing).
        private int queuedAdvances;
        private int staleAdvances;
        private bool pendingRestCorrection;
        // When the owner last took a stroke, or a hole began: a round left alone too long is abandoned.
        private float lastStrokeTime;
        private const float LeftAloneCheckSeconds = 1f;
        private float nextLeftAloneCheck;
        private float restCorrectionDeadline;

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
        // SettingCount, and read and write it in GetSettings and SetSettings. Once 1.0 has
        // shipped, adding a field also raises SettingsFormat, so that older builds leave the
        // new save alone.

        /// <summary>The settings format this build writes.</summary>
        public const int SettingsFormat = 1;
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
        /// <summary>Putter length when not auto-sized, in millimetres.</summary>
        public const int SettingLength = 3;
        /// <summary>Putter head scale, in thousandths.</summary>
        public const int SettingHeadScale = 4;
        public const int SettingCount = 5;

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

        /// <summary>This kit's settings, in the units they are saved in.</summary>
        public int[] GetSettings()
        {
            int[] settings = new int[SettingCount];
            settings[SettingFreeSwing] = freeSwing ? 1 : 0;
            settings[SettingAimGuide] = showAimGuide ? 1 : 0;
            settings[SettingAutoSize] = autoSize ? 1 : 0;
            settings[SettingLength] = Mathf.RoundToInt(manualLength * 1000f);
            settings[SettingHeadScale] = Mathf.RoundToInt(headScale * 1000f);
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
            if (manager != null)
            {
                manualLength = Mathf.Clamp(manualLength, manager.minLength, manager.maxLength);
                headScale = Mathf.Clamp(headScale, manager.minHeadScale, manager.maxHeadScale);
            }
            _ApplyPutterSize();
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
        }

        public string GetOwnerName() { return ownerName; }

        private void Start()
        {
            InitOwner();
            KeepDefaultSettings();
            if (ball != null)
            {
                ball.SetPuppet(!isOwner);
                ball.SetColour(ownerPlayer != null ? ownerPlayer.playerId : 0);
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
            PlacePutter();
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
            sBallState = BallMoving;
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
            // A skip moves on at once; a sink or the max-stroke cap waits a moment.
            if (roundEvent == EventSkip) _AdvanceHole();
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

        public void _SetAutoSize()
        {
            autoSize = true;
            _ApplyPutterSize();
            SaveSettings();
        }

        public void NudgeLength(float delta)
        {
            if (autoSize && putter != null) manualLength = putter.GetLength();
            autoSize = false;
            manualLength = Mathf.Clamp(manualLength + delta, manager.minLength, manager.maxLength);
            _ApplyPutterSize();
            SaveSettings();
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
            if (sBallState == BallAtRest) ball.SnapTo(sRestPos);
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
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            if (isOwner) return;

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
                    ball.Strike(sStrokeVel);
                }
                pendingRestCorrection = false;
            }
            else if (sBallState == BallAtRest)
            {
                appliedStrokeId = sStrokeId;
                if (ball.IsMovingNow())
                {
                    // Let the replay finish, then correct; give up after a few seconds.
                    pendingRestCorrection = true;
                    restCorrectionDeadline = Time.time + 4f;
                }
                else
                {
                    ball.SnapTo(sRestPos);
                }
            }
            else if (sBallState == BallSunk)
            {
                appliedStrokeId = sStrokeId;
                if (!ball.IsSunk()) ball._ForceSink();
                pendingRestCorrection = false;
            }

            // Putter: its size, and shown only during the owner's round (not on a rack)
            if (putter != null)
            {
                putter.ApplyRemoteSize(sPutterLength, sHeadScale);
                putter.SetShown(GolfPutter.IsShown(false, round));
            }

            UpdateStatus();
        }

        // ---- Per-frame -----------------------------------------------------

        private void LateUpdate()
        {
            if (pendingRestCorrection && Time.time > restCorrectionDeadline)
            {
                pendingRestCorrection = false;
                ball.SnapTo(sRestPos);
            }

            // Owner: a round left alone too long is abandoned, and a putter still held is let go
            // back to the rack (taking it from there resumes the round). Out of a round, the
            // putter moves to whichever course's rack the player is nearest.
            if (isOwner && Time.time >= nextLeftAloneCheck)
            {
                nextLeftAloneCheck = Time.time + LeftAloneCheckSeconds;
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

            if (statusRoot == null || !statusRoot.gameObject.activeSelf) return;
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

        private void UpdateStatus()
        {
            if (statusText == null || statusRoot == null) return;
            if (!IsRoundActive() || course == null)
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
