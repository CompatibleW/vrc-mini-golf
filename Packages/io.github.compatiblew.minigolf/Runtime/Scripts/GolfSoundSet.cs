using UdonSharp;
using UnityEngine;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// A sound set: the art for every moment that has a sound. Each slot holds one clip or a
    /// small set played at random; an empty slot mutes that sound. A world has one (the golf
    /// manager's Sound Set), and a course may use its own instead (the course's Sound Set).
    /// Cosmetics never change sounds.
    ///
    /// The rules for which sound plays when, who hears it and how loud are static methods
    /// here (ADR-0005); the kit, ball and panels gather the moments and play them.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#sounds")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfSoundSet : UdonSharpBehaviour
    {
        [Tooltip("The putter striking the ball. Everyone nearby hears it at the ball, louder and higher for harder putts. One clip, or several played at random; empty mutes it.")]
        public AudioClip[] puttContact = new AudioClip[0];
        [Tooltip("The ball hitting a wall or obstacle. Everyone nearby hears it at the ball, louder and higher for harder hits. Empty mutes it.")]
        public AudioClip[] wallHit = new AudioClip[0];
        [Tooltip("The ball curling around the cup's rim and rolling on. Only the ball's owner hears it, at the ball. Empty mutes it.")]
        public AudioClip[] lipOut = new AudioClip[0];
        [Tooltip("The ball dropping into the cup. Everyone nearby hears it at the ball, when the owner's game reports the sink. Empty mutes it.")]
        public AudioClip[] cupDrop = new AudioClip[0];
        [Tooltip("A penalty stroke, whatever its cause, and reaching max strokes. Only the player hears it. Empty mutes it.")]
        public AudioClip[] penalty = new AudioClip[0];
        [Tooltip("A hole sunk. Only the player hears it. Empty mutes it.")]
        public AudioClip[] holeFinished = new AudioClip[0];
        [Tooltip("A hole sunk in one stroke, instead of Hole Finished. Only the player hears it. Empty mutes it.")]
        public AudioClip[] holeInOne = new AudioClip[0];
        [Tooltip("A round finished. Only the player hears it. Empty mutes it.")]
        public AudioClip[] roundFinished = new AudioClip[0];
        [Tooltip("A start station or tee panel button pressed. Only the player who pressed hears it, at the panel. Empty mutes it.")]
        public AudioClip[] uiClick = new AudioClip[0];
        [Tooltip("The putter taken from or put back on the putter rack. Only that player hears it, at the rack. Empty mutes it.")]
        public AudioClip[] putterRack = new AudioClip[0];

        /// <summary>The clips in a sound's slot (a Sound*), or null for SoundNone.</summary>
        public AudioClip[] ClipsFor(int sound)
        {
            if (sound == SoundPutt) return puttContact;
            if (sound == SoundWallHit) return wallHit;
            if (sound == SoundLipOut) return lipOut;
            if (sound == SoundCupDrop) return cupDrop;
            if (sound == SoundPenalty) return penalty;
            if (sound == SoundHoleFinished) return holeFinished;
            if (sound == SoundHoleInOne) return holeInOne;
            if (sound == SoundRoundFinished) return roundFinished;
            if (sound == SoundClick) return uiClick;
            if (sound == SoundRack) return putterRack;
            return null;
        }

        /// <summary>
        /// Play a sound once on a source, at this volume and pitch: a random clip from its slot,
        /// or nothing when the slot is empty.
        /// </summary>
        public void Play(AudioSource source, int sound, float volume, float pitch)
        {
            if (source == null || volume <= 0f) return;
            AudioClip clip = PickClip(ClipsFor(sound), Random.value);
            if (clip == null) return;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
        }

        // ---- Which set, which clip (ADR-0005) ------------------------------

        /// <summary>The sound set a course plays: its own if it has one, otherwise the world's; null (silent) when neither exists.</summary>
        public static GolfSoundSet ActiveSet(GolfSoundSet courseSet, GolfSoundSet worldSet)
        {
            return courseSet != null ? courseSet : worldSet;
        }

        /// <summary>
        /// The clip a slot plays for a random value from 0 to 1: one of its clips, each as
        /// likely, skipping missing ones; null when it has none, which mutes the sound.
        /// </summary>
        public static AudioClip PickClip(AudioClip[] clips, float random01)
        {
            if (clips == null) return null;
            int count = 0;
            foreach (AudioClip c in clips)
            {
                if (c != null) count++;
            }
            if (count == 0) return null;
            int pick = Mathf.Clamp(Mathf.FloorToInt(random01 * count), 0, count - 1);
            foreach (AudioClip c in clips)
            {
                if (c == null) continue;
                if (pick == 0) return c;
                pick--;
            }
            return null;
        }

        // ---- The sounds ----------------------------------------------------

        /// <summary>No sound.</summary>
        public const int SoundNone = -1;
        /// <summary>Putter contact: everyone nearby, at the ball; louder and higher for harder putts.</summary>
        public const int SoundPutt = 0;
        /// <summary>A wall or obstacle hit: everyone nearby, at the ball; louder and higher for harder hits.</summary>
        public const int SoundWallHit = 1;
        /// <summary>A lip-out: the owner only, at the ball.</summary>
        public const int SoundLipOut = 2;
        /// <summary>The ball dropping into the cup: everyone nearby, at the ball; observers on the owner's report only.</summary>
        public const int SoundCupDrop = 3;
        /// <summary>A penalty, whatever its cause (and reaching max strokes): the owner only, at the head.</summary>
        public const int SoundPenalty = 4;
        /// <summary>A hole sunk: the owner only, at the head.</summary>
        public const int SoundHoleFinished = 5;
        /// <summary>A hole sunk in one, instead of the hole finished sound: the owner only, at the head.</summary>
        public const int SoundHoleInOne = 6;
        /// <summary>The round finished: the owner only, at the head.</summary>
        public const int SoundRoundFinished = 7;
        /// <summary>A panel button pressed: the presser only, at the panel.</summary>
        public const int SoundClick = 8;
        /// <summary>The putter taken from or put back on the putter rack: the taker only, at the rack.</summary>
        public const int SoundRack = 9;
        public const int SoundCount = 10;

        // ---- Who hears what (ADR-0001, ADR-0005) ---------------------------
        // Every client runs every nearby ball: the owner its real one, everyone else a replay.
        // Putts and wall hits play from each client's own run of the ball, 3D at the ball. A
        // lip-out is the owner's alone. Only the owner's game decides a sink, so an observer
        // plays the cup drop when the owner's sunk report arrives, never from their replay.
        // Results (penalty, hole and round finished) play for the owner only; a click for the
        // player who pressed; the rack for the player who took or returned their putter.

        /// <summary>No ball state seen yet: a late joiner's first sync.</summary>
        public const int NoBallStateSeen = -1;

        /// <summary>Whether this client plays a ball sound from its own run of the ball: the owner's real ball, or an observer's replay.</summary>
        public static bool PlaysFromBall(int sound, bool isOwner)
        {
            if (sound == SoundPutt || sound == SoundWallHit) return true;
            if (sound == SoundLipOut || sound == SoundCupDrop) return isOwner;
            return false;
        }

        /// <summary>
        /// Whether an observer plays the cup drop on a sync from the owner: the owner reports the
        /// ball sunk, and the last state this client saw (a GolfPlayerKit.Ball* state, or
        /// NoBallStateSeen) wasn't sunk. A late joiner's first sync never sounds an old sink.
        /// </summary>
        public static bool PlaysCupDropOnReport(int lastSeenBallState, int reportedBallState)
        {
            return reportedBallState == GolfPlayerKit.BallSunk
                && lastSeenBallState != NoBallStateSeen
                && lastSeenBallState != GolfPlayerKit.BallSunk;
        }

        /// <summary>The sounds a ball step's events (GolfBall.Ball* flags) make at the ball: a wall hit, a lip-out, a sink. Never a rolling sound.</summary>
        public static int[] BallStepSounds(int events)
        {
            int count = 0;
            if ((events & GolfBall.BallWallHit) != 0) count++;
            if ((events & GolfBall.BallLipOut) != 0) count++;
            if ((events & GolfBall.BallSunk) != 0) count++;
            int[] sounds = new int[count];
            int i = 0;
            if ((events & GolfBall.BallWallHit) != 0) sounds[i++] = SoundWallHit;
            if ((events & GolfBall.BallLipOut) != 0) sounds[i++] = SoundLipOut;
            if ((events & GolfBall.BallSunk) != 0) sounds[i] = SoundCupDrop;
            return sounds;
        }

        /// <summary>
        /// The owner's result sound for a step of the round (GolfPlayerKit.StepRound): the round
        /// after the step, and the event that made it. A penalty, and reaching max strokes, play
        /// only the penalty sound; a sink plays hole finished, or hole-in-one when it took one
        /// putt (a ball a moving piece pushed in first scores one too, but wasn't putted in); the
        /// round ending after its last hole plays round finished. A skip plays only
        /// its button's click, so the round it finishes (followsSkip) ends silently too.
        /// </summary>
        public static int RoundSound(int roundEvent, int[] after, bool followsSkip)
        {
            if (GolfPlayerKit.HasOutcome(after, GolfPlayerKit.OutcomePenalty) || GolfPlayerKit.HasOutcome(after, GolfPlayerKit.OutcomeStrokeCapped))
                return SoundPenalty;
            if (GolfPlayerKit.HasOutcome(after, GolfPlayerKit.OutcomeRoundFinished))
                return roundEvent == GolfPlayerKit.EventNextHole && !followsSkip ? SoundRoundFinished : SoundNone;
            if (roundEvent == GolfPlayerKit.EventSink && GolfPlayerKit.HasOutcome(after, GolfPlayerKit.OutcomeHoleFinished))
                return GolfPlayerKit.RoundStrokes(after) == 1 ? SoundHoleInOne : SoundHoleFinished;
            return SoundNone;
        }

        // ---- How loud and how high (ADR-0005) ------------------------------
        // A putt and a wall hit play louder and higher the harder they were, so a light tap
        // and a full-power putt sound clearly different (playtest feedback #65).

        /// <summary>A wall hit this fast (m/s into the wall) is full strength.</summary>
        public const float FullWallHitSpeed = 3f;
        /// <summary>Slower into a wall than this (m/s), the ball is only brushing it: no sound.</summary>
        public const float QuietestWallHit = 0.15f;

        private const float QuietestVolume = 0.25f;
        private const float LowestPitch = 0.75f;
        private const float HighestPitch = 1.25f;

        /// <summary>How strong a putt was, 0 to 1: its launch speed against the world's full-power putt.</summary>
        public static float StrengthOf(float speed, float fullSpeed)
        {
            if (fullSpeed <= 0f) return 0f;
            return Mathf.Clamp01(speed / fullSpeed);
        }

        /// <summary>How strong a wall hit was, 0 to 1, from how fast the ball went into the wall.</summary>
        public static float WallHitStrength(float speedIntoWall)
        {
            return StrengthOf(speedIntoWall, FullWallHitSpeed);
        }

        /// <summary>A wall hit this fast makes a sound (slower, the ball only brushes the rail).</summary>
        public static bool WallHitHeard(float speedIntoWall)
        {
            return speedIntoWall >= QuietestWallHit;
        }

        /// <summary>The volume a putt or wall hit of this strength plays at, before the master and player volume.</summary>
        public static float StrengthVolume(float strength)
        {
            return Mathf.Lerp(QuietestVolume, 1f, Mathf.Clamp01(strength));
        }

        /// <summary>The pitch a putt or wall hit of this strength plays at: from a low tick to a high crack (1 = as recorded).</summary>
        public static float StrengthPitch(float strength)
        {
            return Mathf.Lerp(LowestPitch, HighestPitch, Mathf.Clamp01(strength));
        }

        /// <summary>How loud a sound plays: the world's master volume, times the listening player's volume, times the sound's own.</summary>
        public static float Loudness(float master, float player, float soundVolume)
        {
            return Mathf.Clamp01(Mathf.Clamp01(master) * Mathf.Clamp01(player) * Mathf.Clamp01(soundVolume));
        }
    }
}
