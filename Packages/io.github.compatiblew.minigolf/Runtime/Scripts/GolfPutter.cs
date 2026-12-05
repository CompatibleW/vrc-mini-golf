using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.SDK3.Platform;
using VRC.SDK3.Rendering;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// The putter. Hits are worked out in script from where the face travelled
    /// each frame, never by Unity collisions (a fast VR swing passes straight
    /// through the ball between physics steps).
    ///
    /// VR, angle lock (default): aim the face, hold the trigger to lock the
    /// direction, swing; only speed along the locked line counts.
    /// VR, free swing: direction comes from the face blended with the swing.
    /// Desktop: hold Use to lock aim (where you look) and charge, release to putt.
    /// Touch (a phone or tablet): aim by looking, set power on the on-screen Putt panel's
    /// slider, press Putt.
    /// With easier putting (a player setting, on by default only for touch, where it is always on):
    ///   VR: the same as touch on a world-space Putt panel beside the ball, pressed with the
    ///   pointer or a fingertip.
    ///   Desktop, Click charge: one click locks aim and starts the meter, a second click putts.
    ///
    /// Not held, it stands upright on a course's putter rack or beside the ball (see
    /// PutterPlace); the putter's root is the top of the grip, one putter-length above the
    /// bottom of the head, and faces the way the face points.
    ///
    /// Held: in VR as the player grabbed it, anywhere along it (free grab); on desktop and phone
    /// snapped to the fixed grip at the Grip Point (see GripOrientation).
    ///
    /// Expected hierarchy (the builder makes it):
    ///   Putter (this, VRCPickup, kinematic Rigidbody, trigger collider on the grip: the grab
    ///           area, stretched to the head for free grab)
    ///     Grip Point (the pickup's Exact Grip, for the fixed grip: +X down the shaft, +Z the way
    ///                 the face points; VRChat lines those two axes up with either hand, so the
    ///                 head hangs down)
    ///     Shaft  (visual, unit length pointing down from the grip, scaled in Y)
    ///     Head   (moved to the shaft's end, scaled by head size; GolfPutterHead shows the chosen head's art)
    ///       Face (forward = the direction a straight putt goes; head art is lined up to it, never the reverse)
    ///       Head Mesh, Tinted Band (the standard head's art)
    ///     AimGuide (LineRenderer, world space: from the ball out, tapering to a point)
    /// The kit also holds the Putt panels (a screen-space canvas for touch and a world-space one
    /// for VR, each hidden until needed), whose Putt buttons send this behaviour _PuttPanelPutt.
    /// </summary>
    [HelpURL("https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/replacing-art.md#the-putter")]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfPutter : UdonSharpBehaviour
    {
        [Tooltip("The Player Kit this putter belongs to.")]
        public GolfPlayerKit kit;
        [Tooltip("The shaft's art: one unit long, pointing down from the grip, stretched to the putter's length. Replace the mesh under it, not the transform.")]
        public Transform shaft;
        [Tooltip("The putter's Head: where the shaft ends, moved there and scaled by head size as the game runs. Head art sits under it, its origin here.")]
        public Transform head;
        [Tooltip("The face marker: the point at the centre of the putter's face, pointing the way a straight putt goes. Putting is measured from it; line head art up to it, never move it to fit the art.")]
        public Transform face;
        [Tooltip("The aim guide: a world-space LineRenderer drawn from the ball the way the putt would go. Change its material or width to restyle it.")]
        public LineRenderer aimGuide;
        [Tooltip("Half the width of the putter face at head scale 1, metres.")]
        public float faceRadius = 0.035f;

        [Header("Putt panel (touch)")]
        [Tooltip("The on-screen Putt panel a phone or tablet player putts with. Hidden until they hold their putter with their ball at rest within reach.")]
        public GameObject puttPanel;
        [Tooltip("The part of the Putt panel placed on the screen; it is moved for portrait or landscape.")]
        public RectTransform puttPanelFrame;
        [Tooltip("The Putt panel's power slider. It keeps its last value between putts.")]
        public Slider puttPower;

        [Header("Putt panel (VR)")]
        [Tooltip("The world-space Putt panel a VR player with easier putting putts with. Placed beside the ball, facing them, while they hold their putter with their ball at rest within reach.")]
        public GameObject vrPuttPanel;
        [Tooltip("The VR Putt panel's power slider, set with the pointer or a fingertip. It keeps its last value between putts.")]
        public Slider vrPuttPower;
        [Tooltip("The VR Putt panel's Putt button, pressed with the pointer or a fingertip.")]
        public RectTransform vrPuttButton;

        private GolfManager manager;
        private VRCPickup pickup;
        private bool isHeld;
        // The per-frame swing check (_HeldFrame) is running: only while the putter is held.
        private bool heldFrameRunning;
        // The hand holding the putter, or the one that last held it (haptics go there).
        private VRC_Pickup.PickupHand hand = VRC_Pickup.PickupHand.None;
        // The owner's input (InputVR, InputDesktop or InputTouch) and how they putt with it (a
        // Method*, from easier putting), checked on pickup, whenever their input method changes
        // and when they change easier putting.
        private int puttingInput = InputDesktop;
        private int puttingMethod = MethodHoldCharge;

        // VR Putt panel: where the player's head was when it was placed, the aim (held while
        // they look at the panel), and whether a fingertip was on its Putt button last frame.
        private Vector3 vrPanelPlacedFrom;
        private Vector3 vrAim;
        private bool wasPokingPutt;

        // Face position history, for frame-rate independent speed.
        private const int HistorySize = 32;
        private Vector3[] histPos = new Vector3[HistorySize];
        private float[] histTime = new float[HistorySize];
        private int histHead;
        private int histCount;

        private float cooldownUntil;
        private bool aimLocked;
        private Vector3 lockedDir;

        // Desktop charge
        private bool charging;
        private float chargeStart;

        private float currentLength = 0.9f;
        private float currentHeadScale = 1f;

        // Ownership: only the kit's owner can hold this putter. When they aren't holding it, the
        // kit stands it on a putter rack or beside the ball (VRCObjectSync shows everyone else
        // where it is).
        private bool ownerIsLocal;
        [Tooltip("Desktop grab range, metres (VR uses the pickup's own proximity). Desktop players grab by looking at the putter, on the rack or beside the ball.")]
        public float desktopGrabRange = 2f;

        // Free grab (a VR owner, see UseGrip): the grab area runs the putter's whole length, and
        // the hand's place down the shaft is measured on the first frame in hand.
        private bool freeGrab;
        private BoxCollider grabArea;
        private Vector3 gripAreaCentre;   // the grab area as shipped: the grip only
        private Vector3 gripAreaSize;
        private float grabbedFromTop = FixedGripFromTop;
        private bool measureGrab;

        private VRCObjectSync objectSync;
        // The putter's art (every renderer but the aim guide), hidden from others while it rests on a rack.
        private Renderer[] art;
        private bool shown = true;

        // ---- Where the putter goes (ADR-0005) ------------------------------
        // A putter rests on its course's putter rack while the player is not in a round. Taking
        // it from the rack starts or resumes a round on that course. Dropped during a round, it
        // waits standing beside the ball, and it goes back to the rack when the round ends or
        // is abandoned.

        /// <summary>Held: it stays in the hand.</summary>
        public const int PlaceInHand = 0;
        /// <summary>On the putter rack nearest the player.</summary>
        public const int PlaceRack = 1;
        /// <summary>Standing beside the ball's rest spot.</summary>
        public const int PlaceBesideBall = 2;

        /// <summary>Where a putter belongs: in the hand while held; beside the ball while a round is under way; otherwise on the rack.</summary>
        public static int PutterPlace(int[] round, bool held)
        {
            if (held) return PlaceInHand;
            return GolfPlayerKit.IsRoundUnderWay(round) ? PlaceBesideBall : PlaceRack;
        }

        /// <summary>Taking the putter from the rack leaves the round as it is.</summary>
        public const int TakeKeepsRound = 0;
        /// <summary>Taking the putter from the rack starts a new round on the rack's course.</summary>
        public const int TakeStarts = 1;
        /// <summary>Taking the putter from the rack resumes the rack's course's saved round.</summary>
        public const int TakeResumes = 2;

        /// <summary>
        /// What taking the putter from a course's rack does: resume that course's saved round, or
        /// start one there if it has none (a round under way on another course is abandoned and
        /// stays resumable there). A round already under way on that course is never restarted.
        /// </summary>
        public static int TakeFromRack(int[] round, bool roundOnRacksCourse, bool racksCourseHasSavedRound)
        {
            if (roundOnRacksCourse && GolfPlayerKit.IsRoundUnderWay(round)) return TakeKeepsRound;
            return racksCourseHasSavedRound ? TakeResumes : TakeStarts;
        }

        /// <summary>How far from the ball's centre a waiting putter stands, metres.</summary>
        public const float WaitGap = 0.25f;

        /// <summary>
        /// Where a putter waiting beside the ball stands: on the green under the ball, WaitGap to
        /// the side of the line from the ball to the cup, on the side the player is on (the right,
        /// when they stand on the line).
        /// </summary>
        public static Vector3 WaitingSpot(Vector3 ballCentre, float ballRadius, Vector3 cup, Vector3 owner)
        {
            Vector3 facing = WaitingFacing(ballCentre, cup, owner);
            Vector3 right = new Vector3(facing.z, 0f, -facing.x);
            Vector3 side = Vector3.Dot(owner - ballCentre, right) < 0f ? -right : right;
            return ballCentre - Vector3.up * ballRadius + side * WaitGap;
        }

        /// <summary>
        /// Which way a waiting putter's face points: level, toward the cup; away from the player
        /// when the ball is over the cup (or the hole has none).
        /// </summary>
        public static Vector3 WaitingFacing(Vector3 ballCentre, Vector3 cup, Vector3 owner)
        {
            Vector3 facing = Flatten(cup - ballCentre);
            if (facing.sqrMagnitude < 0.0001f) facing = Flatten(ballCentre - owner);
            if (facing.sqrMagnitude < 0.0001f) facing = Vector3.forward;
            return facing;
        }

        /// <summary>
        /// Whether a player's putter shows: always to its owner, and to everyone else only during
        /// the owner's round. So each player sees just their own putter on a rack.
        /// </summary>
        public static bool IsShown(bool viewerIsOwner, int[] round)
        {
            return viewerIsOwner || GolfPlayerKit.IsRoundUnderWay(round);
        }

        // ---- How the owner putts (ADR-0005) --------------------------------
        // A VR player swings. A phone or tablet player (not in VR, last input touch) uses the
        // on-screen Putt panel. Anyone else, including a phone player who picks up a keyboard or
        // gamepad, holds Use to charge.

        /// <summary>Swinging the putter in VR.</summary>
        public const int InputVR = 0;
        /// <summary>Hold Use to charge, release to putt.</summary>
        public const int InputDesktop = 1;
        /// <summary>The on-screen Putt panel.</summary>
        public const int InputTouch = 2;

        /// <summary>
        /// How a player putts, from whether they are in VR and their last used input method
        /// (a VRCInputMethod as an int: an enum == can be wrong on mobile, so compare as ints).
        /// </summary>
        public static int PuttingInput(bool inVR, int lastInputMethod)
        {
            if (inVR) return InputVR;
            return lastInputMethod == (int)VRCInputMethod.Touch ? InputTouch : InputDesktop;
        }

        // ---- How the owner holds it (ADR-0005) ------------------------------
        // A VR player holds the putter wherever they grab it, in the pose it had in their hand at
        // that moment (free grab: VRChat's Any orientation), and can grab it anywhere from the
        // top of the grip to the head. Desktop and phone players snap to the fixed grip (VRChat's
        // Grip orientation and the Grip Point, see the class comment). A player's own game reads
        // a pickup's orientation when they grab it, and only the owner grabs their putter, so the
        // owner's game sets it (UseGrip). Putting, the aim guide and Fit work from wherever the
        // putter is held.

        /// <summary>How the putter goes into the owner's hand: as they grabbed it in VR (Any), snapped to the fixed grip otherwise (Grip).</summary>
        public static VRC_Pickup.PickupOrientation GripOrientation(bool inVR)
        {
            return inVR ? VRC_Pickup.PickupOrientation.Any : VRC_Pickup.PickupOrientation.Grip;
        }

        /// <summary>
        /// How far down the shaft a hand holds the putter, metres from its top: the point on the
        /// shaft nearest the hand, from the top (0) to the bottom of the head (length), however
        /// the putter is turned.
        /// </summary>
        public static float GrabbedFromTop(Vector3 top, Vector3 shaftDown, Vector3 hand, float length)
        {
            return Mathf.Clamp(Vector3.Dot(hand - top, shaftDown.normalized), 0f, length);
        }

        /// <summary>
        /// Where Fit takes the hand to hold the putter, metres below its top: where a VR player
        /// grabbed the putter they hold, otherwise the fixed grip.
        /// </summary>
        public static float FitGripFromTop(bool held, bool freeGrab, float grabbedFromTop)
        {
            return held && freeGrab ? grabbedFromTop : FixedGripFromTop;
        }

        /// <summary>A face tilted further than this from level, toward the ground or the sky, has no aim, degrees.</summary>
        public const float FaceAimMaxTilt = 75f;

        /// <summary>
        /// Which way a face aims along the ground, however the putter is held: the way it points,
        /// made level. None (zero) when it points more than FaceAimMaxTilt toward the ground or
        /// the sky, where that way is lost in the tilt.
        /// </summary>
        public static Vector3 FaceAim(Vector3 faceForward)
        {
            if (FlatRaw(faceForward.normalized).magnitude < Mathf.Cos(FaceAimMaxTilt * Mathf.Deg2Rad)) return Vector3.zero;
            return Flatten(faceForward);
        }

        // ---- Easier putting (ADR-0005) --------------------------------------
        // A player setting, on by default only for touch, that follows the current input: with
        // it on, touch and VR get the Putt panel and desktop gets Click charge. Touch has no
        // other way to putt, so it always gets the Putt panel. The setting is saved as chosen on,
        // chosen off, or not chosen (GolfPlayerKit.EasierPutting*), so a player who never chose
        // keeps the default for whatever input they use now.

        /// <summary>Swinging the putter in VR.</summary>
        public const int MethodSwing = 0;
        /// <summary>Hold Use to lock aim and charge, release to putt.</summary>
        public const int MethodHoldCharge = 1;
        /// <summary>The on-screen Putt panel (touch, easier putting).</summary>
        public const int MethodTouchPanel = 2;
        /// <summary>The world-space Putt panel beside the ball (VR, easier putting).</summary>
        public const int MethodVRPanel = 3;
        /// <summary>Click charge: one click locks aim and starts the meter, a second click putts (desktop, easier putting).</summary>
        public const int MethodClickCharge = 4;

        /// <summary>
        /// Whether easier putting is on: as the player chose it, or, not chosen, on for touch only.
        /// Touch has no other way to putt (holding Use doesn't work on a touch screen), so on touch
        /// it is always on.
        /// </summary>
        public static bool UsesEasierPutting(int setting, int input)
        {
            if (input == InputTouch) return true;
            return setting >= 0 && setting != GolfPlayerKit.EasierPuttingOff;
        }

        /// <summary>
        /// The setting after the player presses it: the opposite of what they have with the input
        /// they use now. On touch, where it is always on, pressing it changes nothing.
        /// </summary>
        public static int ToggledEasierPutting(int setting, int input)
        {
            if (input == InputTouch) return setting;
            return UsesEasierPutting(setting, input) ? GolfPlayerKit.EasierPuttingOff : GolfPlayerKit.EasierPuttingOn;
        }

        /// <summary>
        /// How a player putts with this input. Touch always has the Putt panel. Easier putting
        /// gives VR the Putt panel too and desktop Click charge; without it VR swings and desktop
        /// holds Use to charge.
        /// </summary>
        public static int PuttingMethod(int input, bool easierPutting)
        {
            if (input == InputTouch) return MethodTouchPanel;
            if (input == InputVR) return easierPutting ? MethodVRPanel : MethodSwing;
            return easierPutting ? MethodClickCharge : MethodHoldCharge;
        }

        // ---- Click charge (ADR-0005) ----------------------------------------
        // Desktop with easier putting: one click locks the aim where the player looks and starts
        // the power meter, a second click putts at the meter's power.

        /// <summary>The click does nothing: the ball can't be putted now.</summary>
        public const int ClickDoesNothing = 0;
        /// <summary>The click locks the aim and starts the meter.</summary>
        public const int ClickStartsCharge = 1;
        /// <summary>The click putts at the meter's power.</summary>
        public const int ClickPutts = 2;
        /// <summary>The click stops the meter without a putt: the ball can no longer be putted.</summary>
        public const int ClickCancels = 3;

        /// <summary>What a Click charge click does, from whether the meter is running and the ball can be putted.</summary>
        public static int ClickChargeStep(bool charging, bool canPutt)
        {
            if (charging) return canPutt ? ClickPutts : ClickCancels;
            return canPutt ? ClickStartsCharge : ClickDoesNothing;
        }

        /// <summary>Whether the meter runs after a click that did this.</summary>
        public static bool IsChargingAfterClick(int click)
        {
            return click == ClickStartsCharge;
        }

        /// <summary>The player putts with a Putt panel: on screen (touch) or beside the ball (VR).</summary>
        public static bool IsPanelMethod(int method)
        {
            return method == MethodTouchPanel || method == MethodVRPanel;
        }

        /// <summary>
        /// Whether the Putt panel shows (on screen for touch, beside the ball in VR): while the
        /// player putts with it and holds their putter, and their ball is at rest on a hole in
        /// play, no further from them (along the ground) than reach.
        /// </summary>
        public static bool ShowsPuttPanel(int method, bool held, bool ballAtRest, bool holeInPlay, float distanceToBall, float reach)
        {
            return IsPanelMethod(method) && held && ballAtRest && holeInPlay && distanceToBall <= reach;
        }

        // ---- The VR Putt panel (ADR-0005) -----------------------------------
        // Beside the ball, facing the player, pressed with the pointer or a finger. The player
        // aims by looking; while they look at the panel (to press it) the aim holds.

        /// <summary>How far to the player's right of the ball the VR panel stands, metres.</summary>
        public const float VRPanelSide = 0.45f;
        /// <summary>How far above the ball's centre the VR panel stands, metres.</summary>
        public const float VRPanelRise = 0.3f;
        /// <summary>How far the player walks (along the ground) before the VR panel moves to face them again, metres.</summary>
        public const float VRPanelMoveAfter = 0.5f;
        /// <summary>A look passing this close to the VR panel's centre is a look at the panel, metres.</summary>
        public const float VRPanelLookRadius = 0.25f;
        /// <summary>A fingertip up to this far in front of a control presses it, metres.</summary>
        public const float PokeFront = 0.02f;
        /// <summary>A fingertip pushed up to this far through a control still presses it, metres.</summary>
        public const float PokeBehind = 0.06f;

        /// <summary>
        /// Where the VR Putt panel stands: beside the ball, VRPanelSide to the right of the line
        /// from the player's head to the ball, VRPanelRise above the ball.
        /// </summary>
        public static Vector3 VRPuttPanelSpot(Vector3 ballCentre, Vector3 head)
        {
            Vector3 toBall = Flatten(ballCentre - head);
            if (toBall.sqrMagnitude < 0.0001f) toBall = Vector3.forward;
            Vector3 right = new Vector3(toBall.z, 0f, -toBall.x);
            return ballCentre + right * VRPanelSide + Vector3.up * VRPanelRise;
        }

        /// <summary>How the VR Putt panel turns to face the player: its forward from their head through it, its sides level.</summary>
        public static Quaternion VRPuttPanelFacing(Vector3 spot, Vector3 head)
        {
            Vector3 away = spot - head;
            if (Flatten(away).sqrMagnitude < 0.0001f) away = Vector3.forward;
            return Quaternion.LookRotation(away, Vector3.up);
        }

        /// <summary>The player has walked far enough from where the VR panel was placed for it to move to face them again.</summary>
        public static bool VRPuttPanelNeedsMove(Vector3 placedFromHead, Vector3 head)
        {
            return FlatRaw(head - placedFromHead).magnitude > VRPanelMoveAfter;
        }

        /// <summary>The player's look (from their head, along forward) passes through the VR panel at this spot.</summary>
        public static bool LooksAtVRPuttPanel(Vector3 head, Vector3 forward, Vector3 panelCentre)
        {
            Vector3 toPanel = panelCentre - head;
            float along = Vector3.Dot(toPanel, forward);
            if (along <= 0f) return false;
            return (toPanel - forward * along).magnitude <= VRPanelLookRadius;
        }

        /// <summary>A look that comes down to the green within this far past the ball is a look at the ball (or the panel beside it), not along the putt, metres.</summary>
        public const float VRAimPastBall = 0.25f;

        /// <summary>
        /// Whether a look holds the aim rather than setting it: at the VR panel, or down at the
        /// ball or anywhere no further than just past it (the way to and from the panel). Looking
        /// out along the putt, past the ball, or level or up, sets the aim.
        /// </summary>
        public static bool HoldsVRAim(Vector3 head, Vector3 forward, Vector3 ballCentre, Vector3 panelCentre)
        {
            if (LooksAtVRPuttPanel(head, forward, panelCentre)) return true;
            float drop = head.y - ballCentre.y;
            if (forward.y > -0.0001f || drop <= 0f) return false;
            Vector3 onGreen = head + forward * (drop / -forward.y);
            return FlatRaw(onGreen - head).magnitude <= FlatRaw(ballCentre - head).magnitude + VRAimPastBall;
        }

        /// <summary>The aim after a look (flattened): it follows the look, but holds while the player looks at the panel or straight down.</summary>
        public static Vector3 VRPanelAim(Vector3 aim, Vector3 look, bool looksAtPanel)
        {
            if (looksAtPanel || look.sqrMagnitude < 0.0001f) return aim;
            return look;
        }

        /// <summary>
        /// Whether a fingertip presses a control: within its area (point, in metres on the panel)
        /// and no more than PokeFront in front of it (depth positive toward the player) or
        /// PokeBehind through it.
        /// </summary>
        public static bool IsPoking(Vector2 point, float depth, Vector2 min, Vector2 max)
        {
            if (depth > PokeFront || depth < -PokeBehind) return false;
            return point.x >= min.x && point.x <= max.x && point.y >= min.y && point.y <= max.y;
        }

        /// <summary>The power a fingertip at x sets on a slider running from xMin (none) to xMax (full).</summary>
        public static float SliderPowerAt(float x, float xMin, float xMax)
        {
            if (xMax - xMin < 0.0001f) return 0f;
            return Mathf.Clamp01((x - xMin) / (xMax - xMin));
        }

        /// <summary>The least power a Putt panel putt has, so an empty slider still taps the ball.</summary>
        public const float MinPanelPower = 0.02f;

        /// <summary>
        /// The ball's launch speed for a Putt panel power (0 to 1): in proportion to the power,
        /// up to the hardest putt at full, as the desktop power meter does.
        /// </summary>
        public static float PanelLaunchSpeed(float power, float maxBallSpeed)
        {
            return Mathf.Clamp(power, MinPanelPower, 1f) * maxBallSpeed;
        }

        /// <summary>
        /// How long the aim guide is drawn for a power (0 to 1), so its length shows the power:
        /// full length at full power, down to 15% of it with none.
        /// </summary>
        public static float AimGuideLength(float fullLength, float power)
        {
            return fullLength * (0.15f + 0.85f * Mathf.Clamp01(power));
        }

        /// <summary>
        /// Which way the aim guide runs from the ball for a VR swing (zero: no guide). It is drawn
        /// on the face's side only, and not at all while the face has no aim (FaceAim). Not
        /// locked, the way the face aims; locked, along the locked line on the face's side (a
        /// swing from the other side still putts along the line, it just isn't drawn).
        /// </summary>
        public static Vector3 SwingAimGuideDirection(Vector3 faceForward, bool lineLocked, Vector3 lockedLine)
        {
            Vector3 faceAim = FaceAim(faceForward);
            if (!lineLocked || faceAim.sqrMagnitude < 0.0001f) return faceAim;
            return AlongLine(faceAim, lockedLine);
        }

        /// <summary>A line's direction, or its reverse, whichever is on the side of toward (the line itself when square to it).</summary>
        private static Vector3 AlongLine(Vector3 toward, Vector3 line)
        {
            return Vector3.Dot(toward, line) >= 0f ? line : -line;
        }

        /// <summary>
        /// Where the Putt panel goes on a screen of this resolution, as anchors (xMin, yMin, xMax,
        /// yMax) in fractions of the screen. VRChat's touch controls take the bottom corners
        /// (joystick left, jump right), so in landscape the panel sits at the bottom between them,
        /// and in portrait, where they leave little room between, wider and above them. A screen
        /// not taller than wide, or not known yet, is landscape.
        /// </summary>
        public static Vector4 PuttPanelAnchors(Vector2 resolution)
        {
            if (resolution.y > resolution.x) return new Vector4(0.06f, 0.24f, 0.94f, 0.33f);
            return new Vector4(0.28f, 0.03f, 0.72f, 0.19f);
        }

        private void Start()
        {
            Init();
            if (kit != null) manager = kit.manager;
            SetGuideVisible(false);
        }

        private void Init()
        {
            if (pickup == null) pickup = (VRCPickup)GetComponent(typeof(VRCPickup));
            if (objectSync == null) objectSync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
            if (art == null) CollectArt();
            if (grabArea == null)
            {
                grabArea = GetComponent<BoxCollider>();
                if (grabArea != null)
                {
                    gripAreaCentre = grabArea.center;
                    gripAreaSize = grabArea.size;
                }
            }
        }

        /// <summary>The putter's art: every renderer in it but the aim guide (a head's art included).</summary>
        private void CollectArt()
        {
            Renderer[] all = GetComponentsInChildren<Renderer>(true);
            int count = 0;
            foreach (Renderer r in all)
            {
                if (r != aimGuide) count++;
            }
            art = new Renderer[count];
            int i = 0;
            foreach (Renderer r in all)
            {
                if (r != aimGuide) art[i++] = r;
            }
        }

        /// <summary>Called by the kit once it knows who owns it.</summary>
        public void SetOwnerMode(bool isLocalOwner, VRCPlayerApi owner)
        {
            Init();
            ownerIsLocal = isLocalOwner;
            if (pickup != null) pickup.pickupable = isLocalOwner;
            bool ownerOnDesktop = isLocalOwner && owner != null && !owner.IsUserInVR();
            if (ownerOnDesktop && pickup != null) pickup.proximity = desktopGrabRange;
            if (isLocalOwner && owner != null) UseGrip(owner.IsUserInVR());
            if (isLocalOwner && kit != null) kit._ApplyPutterSize();
        }

        /// <summary>
        /// Hold the putter the way this player does (GripOrientation): in VR as grabbed, anywhere
        /// from the top of the grip to the head; on desktop and phone snapped to the fixed grip,
        /// grabbed by the grip. Set on the owner's own game, before they grab it.
        /// </summary>
        public void UseGrip(bool inVR)
        {
            Init();
            freeGrab = inVR;
            if (pickup != null) pickup.orientation = GripOrientation(inVR);
            SizeGrabArea();
        }

        /// <summary>The grab area: with free grab, from the top of the grip down to the bottom of the head; otherwise the grip, as shipped.</summary>
        private void SizeGrabArea()
        {
            if (grabArea == null) return;
            if (!freeGrab)
            {
                grabArea.center = gripAreaCentre;
                grabArea.size = gripAreaSize;
                return;
            }
            float top = gripAreaCentre.y + gripAreaSize.y * 0.5f;
            grabArea.center = new Vector3(gripAreaCentre.x, (top - currentLength) * 0.5f, gripAreaCentre.z);
            grabArea.size = new Vector3(gripAreaSize.x, top + currentLength, gripAreaSize.z);
        }

        /// <summary>Where Fit takes the hand to hold the putter, metres below its top (FitGripFromTop).</summary>
        public float GetFitGripFromTop()
        {
            return FitGripFromTop(isHeld, freeGrab, grabbedFromTop);
        }

        /// <summary>Free grab, the first frame in hand: how far down the shaft the hand holds the putter.</summary>
        private void MeasureGrab()
        {
            measureGrab = false;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return;
            VRCPlayerApi.TrackingDataType which = hand == VRC_Pickup.PickupHand.Left
                ? VRCPlayerApi.TrackingDataType.LeftHand
                : VRCPlayerApi.TrackingDataType.RightHand;
            grabbedFromTop = GrabbedFromTop(transform.position, -transform.up, local.GetTrackingData(which).position, currentLength);
        }

        /// <summary>Show or hide the putter's art on this client (who sees it: <see cref="IsShown"/>).</summary>
        public void SetShown(bool value)
        {
            Init();
            if (shown == value) return;
            shown = value;
            foreach (Renderer r in art)
            {
                if (r != null) r.enabled = value;
            }
        }

        /// <summary>
        /// Show a head from the catalog (null: the standard head), its tinted area in the player's
        /// colour. Art only: the face marker, and so every putt, stays exactly as it was.
        /// </summary>
        public void SetHead(GameObject headArt, Color colour)
        {
            Init();
            GolfPutterHead heads = head != null ? head.GetComponent<GolfPutterHead>() : null;
            if (heads == null) return;
            heads.Show(headArt, colour);
            // A new head's renderers join the art, shown or hidden like the rest of it.
            CollectArt();
            foreach (Renderer r in art)
            {
                if (r != null) r.enabled = shown;
            }
        }

        /// <summary>Owner, not holding it: stand the putter upright with its head on a spot and its face pointing one way.</summary>
        public void _StandAt(Vector3 spot, Vector3 facing)
        {
            if (!ownerIsLocal || isHeld) return;
            Init();
            transform.SetPositionAndRotation(spot + Vector3.up * currentLength, Quaternion.LookRotation(facing, Vector3.up));
            // A jump, not a glide: others see it appear there rather than sweep across the world.
            if (objectSync != null) objectSync.FlagDiscontinuity();
        }

        public bool IsHeld()
        {
            return isHeld;
        }

        /// <summary>The hand holding the putter, or the one that last held it (None if it never was).</summary>
        public VRC_Pickup.PickupHand GetHand()
        {
            return hand;
        }

        // ---- Pickup events -------------------------------------------------

        public override void OnPickup()
        {
            isHeld = true;
            if (!heldFrameRunning)
            {
                heldFrameRunning = true;
                SendCustomEventDelayedFrames(nameof(_HeldFrame), 1, EventTiming.PostLateUpdate);
            }
            if (pickup != null) hand = pickup.currentHand;
            // Free grab: the putter settles into the hand as grabbed; measure where on the next frame.
            grabbedFromTop = FixedGripFromTop;
            measureGrab = freeGrab;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local != null) UseInput(CurrentInput());
            ClearHistory();
            aimLocked = false;
            charging = false;
            if (kit != null) kit._ApplyPutterSize();
            SetUseText();
            if (kit != null) kit._OnPutterTaken();
        }

        /// <summary>Owner: let go of the putter if it is held (the kit then puts it where it belongs).</summary>
        public void _Release()
        {
            if (isHeld && pickup != null) pickup.Drop();
        }

        public override void OnDrop()
        {
            isHeld = false;
            aimLocked = false;
            charging = false;
            SetGuideVisible(false);
            SetPuttPanelShown(false);
            SetVRPuttPanelShown(false);
            if (kit != null) kit._OnPutterDropped();
        }

        // ---- Input method ---------------------------------------------------

        public override void OnInputMethodChanged(VRCInputMethod inputMethod)
        {
            if (!ownerIsLocal) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return;
            UseInput(PuttingInput(local.IsUserInVR(), (int)inputMethod));
        }

        /// <summary>Owner: putt the way their current input and easier putting setting say (after the setting changed).</summary>
        public void _RefreshPuttingMethod()
        {
            if (!ownerIsLocal) return;
            UseInput(CurrentInput());
        }

        /// <summary>The local player's input now: InputVR, InputDesktop or InputTouch.</summary>
        public int CurrentInput()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return puttingInput;
            return PuttingInput(local.IsUserInVR(), (int)InputManager.GetLastUsedInputMethod());
        }

        /// <summary>Putt the way this input and the kit's easier putting setting say.</summary>
        private void UseInput(int input)
        {
            puttingInput = input;
            bool easier = kit != null && UsesEasierPutting(kit.GetEasierPutting(), input);
            UseMethod(PuttingMethod(input, easier));
        }

        /// <summary>Switch to a way of putting; a lock or charge begun the old way is dropped.</summary>
        private void UseMethod(int next)
        {
            if (next == puttingMethod) return;
            puttingMethod = next;
            aimLocked = false;
            charging = false;
            SetUseText();
            if (puttingMethod != MethodTouchPanel) SetPuttPanelShown(false);
            if (puttingMethod != MethodVRPanel) SetVRPuttPanelShown(false);
        }

        private void SetUseText()
        {
            if (pickup == null) return;
            if (puttingMethod == MethodHoldCharge) pickup.UseText = "Hold to aim and charge, release to putt";
            else if (puttingMethod == MethodClickCharge) pickup.UseText = "Click to aim and charge, click again to putt";
            else if (IsPanelMethod(puttingMethod)) pickup.UseText = "Putt with the Putt panel";
            else pickup.UseText = "Hold to lock aim";
        }

        public override void OnPickupUseDown()
        {
            if (IsPanelMethod(puttingMethod)) return;   // the Putt panel putts; Use does nothing
            if (puttingMethod == MethodHoldCharge)
            {
                if (CanPutt()) StartCharge();
                return;
            }
            if (puttingMethod == MethodClickCharge)
            {
                int click = ClickChargeStep(charging, CanPutt());
                if (click == ClickStartsCharge) StartCharge();
                else if (click == ClickPutts) PuttCharged();
                charging = IsChargingAfterClick(click);
                return;
            }
            if (kit != null && kit.freeSwing) return;
            Vector3 d = FaceAim(face.forward);
            if (d.sqrMagnitude < 0.0001f) return;
            lockedDir = d;
            aimLocked = true;
        }

        public override void OnPickupUseUp()
        {
            if (puttingMethod == MethodHoldCharge)
            {
                if (!charging) return;
                charging = false;
                PuttCharged();
                return;
            }
            if (puttingMethod == MethodSwing) aimLocked = false;
        }

        /// <summary>A power meter stopped below this putts nothing (a click or release at the very start).</summary>
        private const float MinChargePower = 0.02f;

        /// <summary>Lock the aim where the player looks and start the power meter.</summary>
        private void StartCharge()
        {
            charging = true;
            chargeStart = Time.time;
            lockedDir = Flatten(GetLookForward());
        }

        /// <summary>Putt along the locked aim at the power meter's power (a meter at nothing putts nothing).</summary>
        private void PuttCharged()
        {
            if (!CanPutt()) return;
            float power = GetChargePower();
            if (power < MinChargePower) return;
            kit.TakeStroke(lockedDir * (power * manager.desktopMaxBallSpeed));
            cooldownUntil = Time.time + manager.hitCooldown;
        }

        // The length follows the owner's avatar size (Auto and Fit are shares of eye height):
        // VRChat's avatar events say when it changes, so nothing polls for it. A swapped avatar
        // can report its eye height a moment late, so the size is read again once shortly after.
        private const float AvatarSettleSeconds = 1f;
        private bool avatarRecheckQueued;

        public override void OnAvatarEyeHeightChanged(VRCPlayerApi player, float prevEyeHeightAsMeters)
        {
            FollowAvatar(player);
        }

        public override void OnAvatarChanged(VRCPlayerApi player)
        {
            FollowAvatar(player);
        }

        private void FollowAvatar(VRCPlayerApi player)
        {
            if (player == null || !player.isLocal || !ownerIsLocal || kit == null) return;
            ResizeToAvatar();
            if (avatarRecheckQueued) return;
            avatarRecheckQueued = true;
            SendCustomEventDelayedSeconds(nameof(_AvatarSettled), AvatarSettleSeconds);
        }

        /// <summary>Owner: a moment after the avatar changed, size the putter to it again.</summary>
        public void _AvatarSettled()
        {
            avatarRecheckQueued = false;
            if (ownerIsLocal && kit != null) ResizeToAvatar();
        }

        /// <summary>
        /// Owner: size the putter to the avatar now, and tell everyone only if its length really
        /// changed (a swap raises both avatar events, and each apply re-sends the kit's synced state).
        /// </summary>
        private void ResizeToAvatar()
        {
            float before = currentLength;
            _ApplySize();
            if (currentLength != before) kit._ApplyPutterSize();
        }

        // ---- Per-frame, while held ------------------------------------------
        // The putter has no per-frame event (Udon would call every player's putter every frame,
        // held or not). Picking it up starts this frame loop, after the hands have moved; letting
        // go ends it, so a putter at rest does nothing per frame (the guide is hidden on drop).

        /// <summary>One frame of a held putter: the swing, the aim guide and the Putt panels.</summary>
        public void _HeldFrame()
        {
            if (!isHeld)
            {
                heldFrameRunning = false;
                return;
            }
            SendCustomEventDelayedFrames(nameof(_HeldFrame), 1, EventTiming.PostLateUpdate);
            if (measureGrab) MeasureGrab();
            if (kit == null || face == null) return;
            if (manager == null) manager = kit.manager;
            if (manager == null) return;

            float now = Time.time;
            Vector3 facePos = face.position;
            Vector3 prevPos = histCount > 0 ? histPos[histHead] : facePos;
            PushHistory(facePos, now);

            UpdatePuttPanel();   // first: the VR panel's aim feeds the aim guide
            UpdateAimGuide();

            if (puttingMethod != MethodSwing) return;   // only a VR swing strikes the ball
            if (histCount < 2 || now < cooldownUntil) return;

            GolfBall ball = kit.ball;
            if (ball == null || !ball.IsAtRest() || kit.IsHoleFinished()) return;

            Vector3 c = ball.GetCentre();
            float hitR = ball.radius + faceRadius * GetHeadScale();

            // Only a face that was clear of the ball and swept into it counts,
            // so resting the putter against the ball while lining up does nothing.
            if ((prevPos - c).sqrMagnitude <= hitR * hitR) return;
            if (DistancePointSegment(c, prevPos, facePos) > hitR) return;

            Vector3 launch = SwingLaunch(GetAverageVelocity(now), c - prevPos, face.forward, aimLocked && !kit.freeSwing, lockedDir,
                manager.freeSwingFaceWeight, manager.minHitSpeed, manager.powerMultiplier, manager.maxBallSpeed);
            if (launch == Vector3.zero) return;
            kit.TakeStroke(launch);
            cooldownUntil = now + manager.hitCooldown;
        }

        /// <summary>
        /// The ball's launch velocity from a swing whose face swept into it (zero: no putt): from
        /// the face's velocity, the way from where the face was to the ball, the face's forward,
        /// and the aim lock (the locked line, when locked). Only the face marker counts, never
        /// the head's art, so every putter head putts the same.
        /// </summary>
        public static Vector3 SwingLaunch(Vector3 faceVelocity, Vector3 faceToBall, Vector3 faceForward, bool lineLocked, Vector3 lockedLine,
            float faceWeight, float minHitSpeed, float powerMultiplier, float maxBallSpeed)
        {
            Vector3 flatVel = FlatRaw(faceVelocity);
            if (Vector3.Dot(flatVel, FlatRaw(faceToBall)) <= 0f) return Vector3.zero;  // moving away from the ball

            Vector3 dir;
            if (lineLocked)
            {
                // The lock sets the line; the swing picks which way along it,
                // so the blade works from either side (left- or right-handed).
                dir = AlongLine(flatVel, lockedLine);
            }
            else
            {
                Vector3 velDir = flatVel.normalized;
                Vector3 faceDir = FaceAim(faceForward);
                // A backwards face (hitting with the back), or one with no aim (pointing at the
                // ground or the sky), follows the swing instead.
                if (faceDir.sqrMagnitude < 0.0001f || Vector3.Dot(faceDir, velDir) < 0f) faceDir = velDir;
                dir = Vector3.Lerp(velDir, faceDir, faceWeight);
                if (dir.sqrMagnitude < 0.0001f) dir = velDir;
                dir = dir.normalized;
            }

            float swingSpeed = Vector3.Dot(flatVel, dir);  // only speed along the line counts
            if (swingSpeed < minHitSpeed) return Vector3.zero;

            return dir * Mathf.Min(swingSpeed * powerMultiplier, maxBallSpeed);
        }

        // ---- Aim guide -----------------------------------------------------

        private void UpdateAimGuide()
        {
            if (aimGuide == null) return;
            GolfBall ball = kit.ball;
            bool allowed = manager.allowAimGuide && kit.showAimGuide;
            if (!allowed || ball == null || !ball.IsAtRest() || kit.IsHoleFinished())
            {
                SetGuideVisible(false);
                return;
            }

            // One side only, in every input mode: from the ball the way the putt would go.
            Vector3 dir;
            float len = manager.aimGuideLength;
            if (puttingMethod != MethodSwing)
            {
                if (!CanPutt())
                {
                    SetGuideVisible(false);
                    return;
                }
                if (puttingMethod == MethodTouchPanel)
                {
                    dir = Flatten(GetLookForward());
                    len = AimGuideLength(len, PowerOn(puttPower));
                }
                else if (puttingMethod == MethodVRPanel)
                {
                    dir = vrAim;
                    len = AimGuideLength(len, PowerOn(vrPuttPower));
                }
                else
                {
                    dir = charging ? lockedDir : Flatten(GetLookForward());
                    if (charging) len = AimGuideLength(len, GetChargePower());
                }
            }
            else
            {
                // VR swing: the face's side. Not locked it is shorter, so locking reads as "set".
                bool locked = aimLocked && !kit.freeSwing;
                dir = SwingAimGuideDirection(face.forward, locked, lockedDir);
                if (!locked) len *= 0.5f;
            }
            if (dir.sqrMagnitude < 0.0001f)
            {
                SetGuideVisible(false);
                return;
            }

            Vector3 start = ball.GetCentre() - Vector3.up * (ball.radius * 0.8f);
            SetGuideVisible(true);
            // Its width tapers from the ball (position 0) to a point at the far end.
            aimGuide.SetPosition(0, start);
            aimGuide.SetPosition(1, start + dir * len);
        }

        private void SetGuideVisible(bool visible)
        {
            if (aimGuide != null && aimGuide.enabled != visible) aimGuide.enabled = visible;
        }

        // ---- Putt panels (touch and VR) -------------------------------------

        /// <summary>A Putt button: putt where the player aims (looks), at the panel's slider power.</summary>
        public void _PuttPanelPutt()
        {
            if (!isHeld || !IsPanelMethod(puttingMethod) || !CanPutt()) return;
            bool vr = puttingMethod == MethodVRPanel;
            Vector3 dir = vr ? vrAim : Flatten(GetLookForward());
            if (dir.sqrMagnitude < 0.0001f) return;
            float power = PowerOn(vr ? vrPuttPower : puttPower);
            kit.TakeStroke(dir * PanelLaunchSpeed(power, manager.desktopMaxBallSpeed));
            cooldownUntil = Time.time + manager.hitCooldown;
        }

        /// <summary>Show or hide the Putt panel. The slider keeps its value either way.</summary>
        public void SetPuttPanelShown(bool shown)
        {
            if (puttPanel == null || puttPanel.activeSelf == shown) return;
            puttPanel.SetActive(shown);
        }

        /// <summary>Place the Putt panel for a screen of this resolution (portrait or landscape).</summary>
        public void LayOutPuttPanel(Vector2 resolution)
        {
            if (puttPanelFrame == null) return;
            Vector4 a = PuttPanelAnchors(resolution);
            puttPanelFrame.anchorMin = new Vector2(a.x, a.y);
            puttPanelFrame.anchorMax = new Vector2(a.z, a.w);
        }

        public override void OnScreenUpdate(ScreenUpdateData data)
        {
            if (ownerIsLocal) LayOutPuttPanel(data.resolution);
        }

        /// <summary>Held: show the player's Putt panel while the rules say so (ShowsPuttPanel).</summary>
        private void UpdatePuttPanel()
        {
            GolfBall ball = kit.ball;
            bool show = ShowsPuttPanel(puttingMethod, isHeld, ball != null && ball.IsAtRest(), !kit.IsHoleFinished(), DistanceToBall(), manager.desktopReach);
            if (puttingMethod == MethodVRPanel)
            {
                UpdateVRPuttPanel(show, ball);
                return;
            }
            if (puttPanel == null) return;
            // The kit may have been made after the first screen update, so lay out on showing too.
            if (show && !puttPanel.activeSelf) LayOutPuttPanel(ScreenResolution());
            SetPuttPanelShown(show);
        }

        /// <summary>The power on a Putt panel's slider, 0 to 1.</summary>
        private static float PowerOn(Slider power)
        {
            return power != null ? power.normalizedValue : 0.5f;
        }

        /// <summary>Show or hide the VR Putt panel. Its slider keeps its value either way.</summary>
        public void SetVRPuttPanelShown(bool shown)
        {
            if (vrPuttPanel == null || vrPuttPanel.activeSelf == shown) return;
            vrPuttPanel.SetActive(shown);
        }

        /// <summary>
        /// Held, VR: while the panel shows, keep it beside the ball facing the player, aim where
        /// they look along the putt (holding while they look down at the ball or the panel), and
        /// take fingertip presses.
        /// </summary>
        private void UpdateVRPuttPanel(bool show, GolfBall ball)
        {
            if (vrPuttPanel == null) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!show || local == null)
            {
                SetVRPuttPanelShown(false);
                return;
            }
            VRCPlayerApi.TrackingData headData = local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 head = headData.position;
            Vector3 forward = headData.rotation * Vector3.forward;
            if (!vrPuttPanel.activeSelf)
            {
                // Start aiming where they look (or along their line to the ball, looking straight down).
                vrAim = Flatten(forward);
                if (vrAim.sqrMagnitude < 0.0001f) vrAim = Flatten(ball.GetCentre() - head);
                // A fingertip already on Putt (say, still there from the last putt) must lift and press again.
                wasPokingPutt = true;
                PlaceVRPuttPanel(ball.GetCentre(), head);
                SetVRPuttPanelShown(true);
            }
            else if (VRPuttPanelNeedsMove(vrPanelPlacedFrom, head))
            {
                PlaceVRPuttPanel(ball.GetCentre(), head);
            }
            vrAim = VRPanelAim(vrAim, Flatten(forward), HoldsVRAim(head, forward, ball.GetCentre(), vrPuttPanel.transform.position));
            PokeVRPuttPanel(local);
        }

        private void PlaceVRPuttPanel(Vector3 ballCentre, Vector3 head)
        {
            vrPanelPlacedFrom = head;
            Vector3 spot = VRPuttPanelSpot(ballCentre, head);
            vrPuttPanel.transform.SetPositionAndRotation(spot, VRPuttPanelFacing(spot, head));
        }

        /// <summary>Fingertips on the VR panel: one on the slider sets the power; one arriving on Putt putts.</summary>
        private void PokeVRPuttPanel(VRCPlayerApi local)
        {
            Vector3 left = local.GetBonePosition(HumanBodyBones.LeftIndexDistal);
            Vector3 right = local.GetBonePosition(HumanBodyBones.RightIndexDistal);
            if (vrPuttPower != null)
            {
                RectTransform area = vrPuttPower.GetComponent<RectTransform>();
                PokeSlider(area, left);
                PokeSlider(area, right);
            }
            bool poking = PokesControl(vrPuttButton, left) || PokesControl(vrPuttButton, right);
            if (poking && !wasPokingPutt) _PuttPanelPutt();
            wasPokingPutt = poking;
        }

        /// <summary>A fingertip (a bone position; zero when the avatar has no such bone) presses this control.</summary>
        private static bool PokesControl(RectTransform control, Vector3 tip)
        {
            if (control == null || tip == Vector3.zero) return false;
            Vector3 local = control.InverseTransformPoint(tip);
            Vector3 scale = control.lossyScale;
            Rect r = control.rect;
            // A canvas faces the player along -forward, so in front of it is negative local z.
            return IsPoking(new Vector2(local.x * scale.x, local.y * scale.y), -local.z * scale.z,
                new Vector2(r.xMin * scale.x, r.yMin * scale.y), new Vector2(r.xMax * scale.x, r.yMax * scale.y));
        }

        private void PokeSlider(RectTransform area, Vector3 tip)
        {
            if (!PokesControl(area, tip)) return;
            Rect r = area.rect;
            vrPuttPower.normalizedValue = SliderPowerAt(area.InverseTransformPoint(tip).x, r.xMin, r.xMax);
        }

        private static Vector2 ScreenResolution()
        {
            VRCCameraSettings screen = VRCCameraSettings.ScreenCamera;
            if (screen == null) return Vector2.zero;
            return new Vector2(screen.PixelWidth, screen.PixelHeight);
        }

        // ---- Size (ADR-0005) -----------------------------------------------
        // A putter's length runs along its straight shaft, from the top of the putter to the
        // bottom of its head. Auto makes it a share of the avatar's eye height (the world's
        // Length Per Eye Height, 0.5 by default). Fit measures it from where the player holds
        // their hand, sitting or standing, and keeps it as a share of eye height too, so both
        // follow the avatar when it is swapped or resized; Longer and Shorter fine-tune it the
        // same way. A fixed length (saved before Fit existed) stays as it is. Every length is
        // kept within the world's limits.

        /// <summary>How far below the putter's top the fixed grip (desktop and phone) holds it, metres: the Exact Grip's place.</summary>
        public const float FixedGripFromTop = 0.06f;
        /// <summary>
        /// How far from upright a VR player's putter leans out of their hand as they putt, degrees:
        /// Fit leaves enough shaft for it, so the head still reaches the ball. Not in VR the
        /// putter hangs straight down from the hand.
        /// </summary>
        public const float VRLeanDegrees = 20f;

        /// <summary>No hand holds the putter (VRC_Pickup.PickupHand.None, as an int).</summary>
        public const int HandNone = 0;
        /// <summary>VRC_Pickup.PickupHand.Left, as an int.</summary>
        public const int HandLeft = 1;
        /// <summary>VRC_Pickup.PickupHand.Right, as an int.</summary>
        public const int HandRight = 2;

        /// <summary>
        /// The length that brings the head down to the ground from a hand this high above the
        /// feet, held this far below the putter's top, with the putter leaning this far from
        /// upright. 0 when the hand is not above the feet.
        /// </summary>
        public static float FitLength(float handHeight, float gripFromTop, float leanDegrees)
        {
            if (handHeight <= 0f) return 0f;
            return handHeight / Mathf.Cos(leanDegrees * Mathf.Deg2Rad) + gripFromTop;
        }

        /// <summary>The hand Fit measures, by its height above the feet: the one holding the putter, or else the lower one.</summary>
        public static float FitHandHeight(float leftHandHeight, float rightHandHeight, int holdingHand)
        {
            if (holdingHand == HandLeft) return leftHandHeight;
            if (holdingHand == HandRight) return rightHandHeight;
            return Mathf.Min(leftHandHeight, rightHandHeight);
        }

        /// <summary>A length as a share of eye height (how a fitted length is kept); 0 when the eye height isn't known.</summary>
        public static float LengthPerEyeHeight(float length, float eyeHeight)
        {
            return eyeHeight > 0f ? length / eyeHeight : 0f;
        }

        /// <summary>
        /// The putter's length: auto (the world's share of eye height), fitted (the player's own
        /// share, when they have one) or the fixed length, within the world's limits. With no
        /// eye height known yet, the fixed length.
        /// </summary>
        public static float PutterLength(bool autoSize, float fitPerEyeHeight, float fixedLength, float worldPerEyeHeight,
            float eyeHeight, float minLength, float maxLength)
        {
            float length = fixedLength;
            if (eyeHeight > 0f)
            {
                if (autoSize) length = eyeHeight * worldPerEyeHeight;
                else if (fitPerEyeHeight > 0f) length = eyeHeight * fitPerEyeHeight;
            }
            return Mathf.Clamp(length, minLength, maxLength);
        }

        /// <summary>Longer or Shorter: the length this much longer (or shorter), within the limits, as a share of eye height.</summary>
        public static float NudgedLengthPerEyeHeight(float length, float delta, float eyeHeight, float minLength, float maxLength)
        {
            return LengthPerEyeHeight(Mathf.Clamp(length + delta, minLength, maxLength), eyeHeight);
        }

        /// <summary>Re-apply length and head size from the kit's settings.</summary>
        public void _ApplySize()
        {
            if (kit == null) return;
            if (manager == null) manager = kit.manager;
            if (manager == null) return;

            VRCPlayerApi local = Networking.LocalPlayer;
            float eyeHeight = local != null ? local.GetAvatarEyeHeightAsMeters() : 0f;
            float length = PutterLength(kit.autoSize, kit.GetFitPerEyeHeight(), kit.manualLength, manager.lengthPerEyeHeight,
                eyeHeight, manager.minLength, manager.maxLength);
            float headValue = Mathf.Clamp(kit.headScale, manager.minHeadScale, manager.maxHeadScale);
            SetVisualSize(length, headValue);
        }

        /// <summary>Everyone else: show the size the owner chose.</summary>
        public void ApplyRemoteSize(float length, float headScaleValue)
        {
            if (ownerIsLocal) return;
            SetVisualSize(length, headScaleValue);
        }

        private void SetVisualSize(float length, float headScaleValue)
        {
            currentLength = length;
            currentHeadScale = headScaleValue;
            if (shaft != null)
            {
                Vector3 s = shaft.localScale;
                shaft.localScale = new Vector3(s.x, currentLength, s.z);
            }
            if (head != null)
            {
                Vector3 hp = head.localPosition;
                head.localPosition = new Vector3(hp.x, -currentLength, hp.z);
                head.localScale = new Vector3(currentHeadScale, currentHeadScale, currentHeadScale);
            }
            SizeGrabArea();
        }

        public float GetLength()
        {
            return currentLength;
        }

        public float GetHeadScale()
        {
            return currentHeadScale;
        }

        // ---- Helpers -------------------------------------------------------

        private bool CanPutt()
        {
            if (kit == null || manager == null) return false;
            GolfBall ball = kit.ball;
            if (ball == null || !ball.IsAtRest() || kit.IsHoleFinished()) return false;
            if (Time.time < cooldownUntil) return false;
            if (puttingMethod == MethodSwing) return true;
            return DistanceToBall() <= manager.desktopReach;
        }

        /// <summary>How far the local player stands from the ball, along the ground.</summary>
        private float DistanceToBall()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null || kit == null || kit.ball == null) return float.MaxValue;
            return FlatRaw(kit.ball.GetCentre() - local.GetPosition()).magnitude;
        }

        private float GetChargePower()
        {
            // Rises to full, then falls back: hold too long and you lose power.
            float t = (Time.time - chargeStart) / Mathf.Max(0.05f, manager.desktopChargeTime);
            return Mathf.PingPong(t, 1f);
        }

        private Vector3 GetLookForward()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (local == null) return transform.forward;
            return local.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).rotation * Vector3.forward;
        }

        private void ClearHistory()
        {
            histCount = 0;
            histHead = 0;
        }

        private void PushHistory(Vector3 p, float t)
        {
            histHead = (histHead + 1) % HistorySize;
            histPos[histHead] = p;
            histTime[histHead] = t;
            if (histCount < HistorySize) histCount++;
        }

        /// <summary>Face velocity averaged over the speed window, using real timestamps.</summary>
        private Vector3 GetAverageVelocity(float now)
        {
            Vector3 newest = histPos[histHead];
            int idx = histHead;
            float oldestTime = now;
            Vector3 oldestPos = newest;
            for (int i = 1; i < histCount; i++)
            {
                idx = (histHead - i + HistorySize) % HistorySize;
                oldestTime = histTime[idx];
                oldestPos = histPos[idx];
                if (now - oldestTime >= manager.speedWindow) break;
            }
            float dt = now - oldestTime;
            if (dt <= 0.0001f) return Vector3.zero;
            return (newest - oldestPos) / dt;
        }

        /// <summary>Drop the vertical part, keep the length.</summary>
        private static Vector3 FlatRaw(Vector3 v)
        {
            return new Vector3(v.x, 0f, v.z);
        }

        /// <summary>Drop the vertical part and normalise (zero if straight up/down).</summary>
        private static Vector3 Flatten(Vector3 v)
        {
            Vector3 f = new Vector3(v.x, 0f, v.z);
            float m = f.magnitude;
            return m > 0.0001f ? f / m : Vector3.zero;
        }

        private static float DistancePointSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.0000001f) return (p - a).magnitude;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return (p - (a + ab * t)).magnitude;
        }
    }
}
