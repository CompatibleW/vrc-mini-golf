using System.Collections.Generic;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Plays one putt through GolfBall.StepBall, standing in for PhysX the way GolfBall's
    /// FixedUpdate uses it: each step it moves the ball by the velocity the step asked for,
    /// keeps it on the green (dropping any speed into the ground, as a contact with no bounce
    /// does) and out of the rails (reporting the hit to the next step, as OnCollisionEnter
    /// does). The green runs along +z: flat, then an optional uphill slope band, then flat.
    /// </summary>
    internal class BallRun
    {
        private const int MaxSteps = 100000;

        private struct Rail
        {
            public Vector3 Point;
            public Vector3 Normal;       // into the play area
            public float Restitution;
            public float Friction;
        }

        public readonly float Dt;
        public readonly float[] Settings = GolfBall.DefaultSettings();
        public float GreenFriction = 0.35f;     // the shipped Green material

        private float slopeFrom = float.MaxValue;
        private float slopeTo = float.MaxValue;
        private float slopeDegrees;
        private readonly List<Rail> rails = new List<Rail>();

        // Results
        public int Events { get; private set; }
        public int LastEvents { get; private set; }
        public float Distance { get; private set; }
        public float SkidDistance { get; private set; }
        public float SkidTime { get; private set; }
        public float Time { get; private set; }
        public Vector3 Position { get; private set; }
        public Vector3 Velocity { get; private set; }
        public float FurthestZ { get; private set; }
        /// <summary>Speed along the green when the ball first rolled without slipping.</summary>
        public float RollingStartSpeed { get; private set; }
        public float WallHitStrength { get; private set; }
        /// <summary>Velocity just after the first rail hit was resolved by the step.</summary>
        public Vector3 VelocityOffRail { get; private set; }
        /// <summary>
        /// For a putt along +z over the cup: the velocity the step returned once the ball's centre
        /// was past the cup's far side (so after the far rim caught it), or zero if it never got there.
        /// </summary>
        public Vector3 VelocityPastCup { get; private set; }
        /// <summary>For a putt along +z: the highest the ball got off the green once it reached the cup (the green is flat, so only the cup lifts it).</summary>
        public float HighestHopFromCup { get; private set; }

        private Vector3 cupCentre;
        private float cupRadius;

        private BallRun(float dt)
        {
            Dt = dt;
        }

        public static BallRun Flat(float dt)
        {
            return new BallRun(dt);
        }

        public float Radius { get { return Settings[GolfBall.SettingBallRadius]; } }

        public BallRun WithGreenSpeed(float greenSpeed)
        {
            Settings[GolfBall.SettingGreenSpeed] = greenSpeed;
            return this;
        }

        public BallRun WithMaxSpin(float radiansPerSecond)
        {
            Settings[GolfBall.SettingMaxSpin] = radiansPerSecond;
            return this;
        }

        /// <summary>A cup on the flat green, centred at x, z.</summary>
        public BallRun WithCup(float x, float z, float radius)
        {
            cupCentre = new Vector3(x, 0f, z);
            cupRadius = radius;
            Settings[GolfBall.SettingCupRadius] = radius;
            Settings[GolfBall.SettingCupX] = x;
            Settings[GolfBall.SettingCupY] = 0f;
            Settings[GolfBall.SettingCupZ] = z;
            return this;
        }

        /// <summary>An uphill band from z = from to z = to.</summary>
        public BallRun WithSlope(float from, float to, float degrees)
        {
            slopeFrom = from;
            slopeTo = to;
            slopeDegrees = degrees;
            return this;
        }

        /// <summary>A rail along the plane through point, facing the play area along normal.</summary>
        public BallRun WithRail(Vector3 point, Vector3 normal, float restitution, float friction)
        {
            rails.Add(new Rail { Point = point, Normal = normal.normalized, Restitution = restitution, Friction = friction });
            return this;
        }

        public bool EndedWith(int ballEvent)
        {
            return (LastEvents & ballEvent) != 0;
        }

        public bool Had(int ballEvent)
        {
            return (Events & ballEvent) != 0;
        }

        /// <summary>Putt from the start of the green (or from start) and play it out.</summary>
        public BallRun Putt(Vector3 velocity)
        {
            return PuttFrom(new Vector3(0f, Radius, 0f), velocity);
        }

        public BallRun PuttFrom(Vector3 start, Vector3 velocity)
        {
            float r = Radius;
            Vector3 pos = start;
            Vector3 vel = velocity;
            Vector3[] ball = GolfBall.LaunchedBall(pos, vel);
            Vector3 groundNormal = GroundNormalUnder(pos, r);
            List<Rail> hits = new List<Rail>();
            bool hitRail = false;
            bool rolled = false;
            bool reachedCup = false;
            FurthestZ = pos.z;

            for (int i = 0; i < MaxSteps; i++)
            {
                Vector3[] touch = GolfBall.Touch(groundNormal, GreenFriction, GolfBall.ZoneInPlay);
                foreach (Rail hit in hits) touch = GolfBall.AddWallHit(touch, hit.Normal, hit.Restitution, hit.Friction);
                ball = GolfBall.StepBall(ball, pos, vel, touch, Settings, Dt);
                Time += Dt;
                int events = GolfBall.BallEvents(ball);
                Events |= events;
                LastEvents = events;
                if ((events & GolfBall.BallWallHit) != 0 && !hitRail)
                {
                    hitRail = true;
                    WallHitStrength = GolfBall.BallWallHitStrength(ball);
                    VelocityOffRail = GolfBall.BallVelocity(ball);
                }
                if (cupRadius > 0f)
                {
                    if (pos.z >= cupCentre.z - cupRadius) reachedCup = true;
                    if (pos.z > cupCentre.z + cupRadius && VelocityPastCup == Vector3.zero) VelocityPastCup = GolfBall.BallVelocity(ball);
                }
                if ((events & (GolfBall.BallAtRest | GolfBall.BallSunk | GolfBall.BallStuck | GolfBall.BallHazard | GolfBall.BallOutOfBounds)) != 0) break;

                vel = GolfBall.BallVelocity(ball);
                bool skidding = false;
                if (groundNormal != Vector3.zero)
                {
                    Vector3 vt = vel - Vector3.Dot(vel, groundNormal) * groundNormal;
                    Vector3 rolling = r * Vector3.Cross(GolfBall.BallSpin(ball), groundNormal);
                    skidding = (vt - rolling).magnitude > 0.01f;
                    if (!skidding && !rolled)
                    {
                        rolled = true;
                        RollingStartSpeed = vt.magnitude;
                    }
                }

                // PhysX's part: move, then resolve contacts with no bounce and no friction.
                Vector3 before = pos;
                pos += vel * Dt;
                hits.Clear();
                foreach (Rail rail in rails)
                {
                    float d = Vector3.Dot(pos - rail.Point, rail.Normal);
                    if (d >= r) continue;
                    pos += (r - d) * rail.Normal;
                    float into = Vector3.Dot(vel, rail.Normal);
                    if (into < 0f)
                    {
                        vel -= into * rail.Normal;
                        hits.Add(rail);
                    }
                }
                groundNormal = Vector3.zero;
                Vector3 n;
                Vector3 onPlane;
                GreenPlaneUnder(pos, out onPlane, out n);
                float h = Vector3.Dot(pos - onPlane, n);
                if (h < r)
                {
                    pos += (r - h) * n;
                    h = r;
                    float intoGround = Vector3.Dot(vel, n);
                    if (intoGround < 0f) vel -= intoGround * n;
                }
                if (h <= r + 0.01f) groundNormal = n;

                float moved = (pos - before).magnitude;
                Distance += moved;
                if (skidding)
                {
                    SkidDistance += moved;
                    SkidTime += Dt;
                }
                FurthestZ = Mathf.Max(FurthestZ, pos.z);
                if (reachedCup) HighestHopFromCup = Mathf.Max(HighestHopFromCup, h - r);
            }
            Position = pos;
            Velocity = vel;
            return this;
        }

        private Vector3 GroundNormalUnder(Vector3 pos, float r)
        {
            Vector3 onPlane, n;
            GreenPlaneUnder(pos, out onPlane, out n);
            return Vector3.Dot(pos - onPlane, n) <= r + 0.01f ? n : Vector3.zero;
        }

        /// <summary>The plane of the green under a point: a point on it and its normal.</summary>
        private void GreenPlaneUnder(Vector3 pos, out Vector3 onPlane, out Vector3 normal)
        {
            float tan = Mathf.Tan(slopeDegrees * Mathf.Deg2Rad);
            if (pos.z < slopeFrom)
            {
                onPlane = Vector3.zero;
                normal = Vector3.up;
            }
            else if (pos.z < slopeTo)
            {
                onPlane = new Vector3(0f, 0f, slopeFrom);
                normal = new Vector3(0f, 1f, -tan).normalized;
            }
            else
            {
                onPlane = new Vector3(0f, (slopeTo - slopeFrom) * tan, slopeTo);
                normal = Vector3.up;
            }
        }
    }
}
