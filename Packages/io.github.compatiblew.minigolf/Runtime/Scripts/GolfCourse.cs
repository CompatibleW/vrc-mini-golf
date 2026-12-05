using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A course: holes are its child GolfHoles, numbered by hierarchy order.
    /// The holes array is kept in step by the editor (GolfRefresh), not by hand.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/course-settings.md#each-course")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfCourse : UdonSharpBehaviour
    {
        [Tooltip("The course's name, shown on its start station and scoreboard. Renaming it keeps players' saved rounds and personal bests (they are kept under the hidden Course ID).")]
        public string courseName = "Course";
        [Tooltip("The course's holes: its child holes, in hierarchy order. Kept up to date for you on every hierarchy change and before every build: reorder holes in the Hierarchy, not here.")]
        public GolfHole[] holes;

        /// <summary>
        /// Course ID: the course's permanent identity, set by the editor when the course is
        /// created and never shown. Players' saved rounds and personal bests are kept under it,
        /// so renaming the course keeps them. Never change it by hand.
        /// </summary>
        [HideInInspector] public string courseId = "";

        [Tooltip("The putter rack at this course's start station: the spot where a resting putter's head stands, facing the way its face points. Players' putters rest here between rounds, and taking one from here starts or resumes a round on this course.")]
        public Transform putterRack;

        [Tooltip("Layout version: raise it when you change this course's holes so that old saved rounds and personal bests no longer fit. Raising it resets every player's saved round and personal best here. Never lower it.")]
        [Min(1)] public int layoutVersion = 1;

        /// <summary>How far ball sounds carry by default, metres.</summary>
        public const float DefaultSoundFalloff = 10f;

        [Header("Sound")]
        [Tooltip("This course's own sound set, used instead of the world's (the golf manager's), say for an ice course. Empty: the world's.")]
        public GolfSoundSet soundSet;
        [Tooltip("How far this course's sounds carry, metres: ball sounds fade to nothing at this distance from the ball, so a full instance doesn't turn into a wall of noise.")]
        [Min(0.5f)] public float soundFalloff = DefaultSoundFalloff;

        // The scoreboards showing this course, as they register at start (nothing serialized, so
        // a scene from an earlier version needs no change).
        private GolfScoreboard[] scoreboards = new GolfScoreboard[0];

        /// <summary>A scoreboard showing this course: it hears whenever a player's round here changes.</summary>
        public void _AddScoreboard(GolfScoreboard board)
        {
            if (board == null) return;
            foreach (GolfScoreboard b in scoreboards)
            {
                if (b == board) return;
            }
            GolfScoreboard[] more = new GolfScoreboard[scoreboards.Length + 1];
            System.Array.Copy(scoreboards, more, scoreboards.Length);
            more[scoreboards.Length] = board;
            scoreboards = more;
        }

        /// <summary>A player's round, scores or look on this course changed: its scoreboards redraw soon.</summary>
        public void _ScoresChanged()
        {
            foreach (GolfScoreboard b in scoreboards)
            {
                if (b != null) b._QueueRefresh();
            }
        }

        public int GetHoleCount()
        {
            return holes == null ? 0 : holes.Length;
        }

        public int GetTotalPar()
        {
            int total = 0;
            if (holes == null) return 0;
            foreach (GolfHole h in holes)
            {
                if (h != null) total += h.par;
            }
            return total;
        }
    }
}
