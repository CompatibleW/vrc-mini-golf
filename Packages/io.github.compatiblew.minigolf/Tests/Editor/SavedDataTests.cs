using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Saved data (ADR-0005, ADR-0009): each course's saved round and personal best, stored
    /// in PlayerData under its Course ID, encoded and decoded by the kit's static methods.
    /// </summary>
    public class SavedDataTests
    {
        private const int Max = 10;
        private const int Layout = 1;

        private static int[] Step(int[] round, int roundEvent, bool skipScoresMax = true)
        {
            return GolfPlayerKit.StepRound(round, roundEvent, Max, skipScoresMax);
        }

        /// <summary>A three-hole round: hole 1 sunk in 3, hole 2 blank-skipped, two putts on hole 3.</summary>
        private static int[] RoundOnThirdHole()
        {
            int[] round = Step(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound);
            round = Step(Step(Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(round, GolfPlayerKit.EventNextHole);
            round = Step(Step(round, GolfPlayerKit.EventSkip, skipScoresMax: false), GolfPlayerKit.EventNextHole);
            return Step(Step(round, GolfPlayerKit.EventPutt), GolfPlayerKit.EventPutt);
        }

        [Test]
        public void A_saved_round_and_best_come_back_as_they_were_saved()
        {
            int[] round = RoundOnThirdHole();
            Vector3 rest = new Vector3(1.5f, 0.05f, -2.25f);
            string saved = GolfPlayerKit.EncodeCourseSave(Layout, 27, round, rest);

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(resumed));
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(resumed, 0));
            Assert.AreEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.RoundScore(resumed, 1));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(resumed, 2));
            Assert.AreEqual(27, GolfPlayerKit.DecodeBest(saved, Layout));
            Assert.That(Vector3.Distance(rest, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f));
        }

        /// <summary>The 1.0 format, frozen: every 1.x build must read this exactly so. Never edit it.</summary>
        private const string SaveV1Fixture = "1|3|27|2,4,1500,50,-2250,3,0,-1";

        [Test]
        public void The_frozen_1_0_save_still_decodes()
        {
            int[] resumed = GolfPlayerKit.DecodeSavedRound(SaveV1Fixture, 3, 3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(4, GolfPlayerKit.RoundStrokes(resumed));
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(resumed, 0));
            Assert.AreEqual(GolfPlayerKit.BlankSkip, GolfPlayerKit.RoundScore(resumed, 1));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(resumed, 2));
            Assert.AreEqual(27, GolfPlayerKit.DecodeBest(SaveV1Fixture, 3));
            Assert.That(Vector3.Distance(new Vector3(1.5f, 0.05f, -2.25f), GolfPlayerKit.DecodeSavedRest(SaveV1Fixture)), Is.LessThan(0.001f));
            Assert.AreEqual(1, GolfPlayerKit.CourseSaveFormat(SaveV1Fixture));
            Assert.IsFalse(GolfPlayerKit.IsCourseSaveReadOnly(SaveV1Fixture, 3));
        }

        [Test]
        public void This_build_writes_the_1_0_format()
        {
            int[] round = GolfPlayerKit.ResumedRound(new[] { 3, GolfPlayerKit.BlankSkip, GolfPlayerKit.NotPlayed }, 2, 4);
            Assert.AreEqual(SaveV1Fixture, GolfPlayerKit.EncodeCourseSave(3, 27, round, new Vector3(1.5f, 0.05f, -2.25f)));
        }

        [Test]
        public void Nothing_saved_means_no_round_to_resume_and_no_best()
        {
            foreach (string nothing in new[] { null, "", "not a save", "minigolf" })
            {
                Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(nothing, Layout, 3)), nothing);
                Assert.AreEqual(0, GolfPlayerKit.DecodeBest(nothing, Layout), nothing);
                Assert.IsFalse(GolfPlayerKit.IsCourseSaveReadOnly(nothing, Layout), nothing);
            }
        }

        [Test]
        public void A_saved_round_that_does_not_fit_the_course_is_not_offered()
        {
            string saved = GolfPlayerKit.EncodeCourseSave(Layout, 0, RoundOnThirdHole(), Vector3.zero);
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(saved, Layout, 4)));
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(saved, Layout, 2)));
        }

        [Test]
        public void A_save_from_a_newer_format_is_read_only()
        {
            // A later format adds fields at the end; the ones this build knows still read.
            string newer = "2|1|20|0,3,0,0,0,-1,-1|something new";
            Assert.IsTrue(GolfPlayerKit.IsCourseSaveReadOnly(newer, Layout));
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(newer, Layout, 2)), "no resume offered");
            Assert.AreEqual(20, GolfPlayerKit.DecodeBest(newer, Layout));

            int[] better = PlayedRound(2, sinkEachIn: 1);   // total 2, beats 20
            Assert.AreEqual(newer, GolfPlayerKit.NextCourseSave(newer, Layout, better, Vector3.zero), "never overwritten");
        }

        [Test]
        public void Raising_the_layout_version_resets_the_saved_round_and_best()
        {
            string saved = GolfPlayerKit.EncodeCourseSave(1, 27, RoundOnThirdHole(), Vector3.zero);
            Assert.AreEqual(0, GolfPlayerKit.DecodeBest(saved, 2));
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(saved, 2, 3)));
            Assert.IsFalse(GolfPlayerKit.IsCourseSaveReadOnly(saved, 2));

            int[] worse = PlayedRound(3, sinkEachIn: 10);   // total 30: worse than the old 27, but the old best no longer counts
            string next = GolfPlayerKit.NextCourseSave(saved, 2, worse, Vector3.zero);
            Assert.AreEqual(30, GolfPlayerKit.DecodeBest(next, 2));
        }

        [Test]
        public void A_save_from_a_newer_layout_version_is_read_only()
        {
            // An instance still running the previous upload must not wipe the new layout's best.
            string saved = GolfPlayerKit.EncodeCourseSave(2, 27, RoundOnThirdHole(), Vector3.zero);
            Assert.IsTrue(GolfPlayerKit.IsCourseSaveReadOnly(saved, 1));
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(saved, 1, 3)));
            Assert.AreEqual(0, GolfPlayerKit.DecodeBest(saved, 1));
            Assert.AreEqual(saved, GolfPlayerKit.NextCourseSave(saved, 1, PlayedRound(3, sinkEachIn: 1), Vector3.zero));
        }

        [Test]
        public void A_round_under_way_is_saved_alongside_the_best()
        {
            string saved = GolfPlayerKit.EncodeCourseSave(Layout, 27, GolfPlayerKit.NewRound(3), Vector3.zero);
            string next = GolfPlayerKit.NextCourseSave(saved, Layout, RoundOnThirdHole(), Vector3.zero);
            Assert.AreEqual(2, GolfPlayerKit.RoundHole(GolfPlayerKit.DecodeSavedRound(next, Layout, 3)));
            Assert.AreEqual(27, GolfPlayerKit.DecodeBest(next, Layout));
        }

        [Test]
        public void A_finished_round_clears_the_saved_round_and_may_set_the_best()
        {
            string saved = GolfPlayerKit.EncodeCourseSave(Layout, 27, RoundOnThirdHole(), Vector3.zero);

            string next = GolfPlayerKit.NextCourseSave(saved, Layout, PlayedRound(3, sinkEachIn: 2), Vector3.zero);
            Assert.AreEqual(0, GolfPlayerKit.RoundHoleCount(GolfPlayerKit.DecodeSavedRound(next, Layout, 3)));
            Assert.AreEqual(6, GolfPlayerKit.DecodeBest(next, Layout), "an eligible round beats the best");

            next = GolfPlayerKit.NextCourseSave(saved, Layout, PlayedRound(3, sinkEachIn: 10), Vector3.zero);
            Assert.AreEqual(27, GolfPlayerKit.DecodeBest(next, Layout), "a worse round keeps the best");
        }

        [Test]
        public void A_round_with_a_blank_skip_never_sets_the_best()
        {
            int[] round = Step(GolfPlayerKit.NewRound(1), GolfPlayerKit.EventStartRound);
            round = Step(Step(round, GolfPlayerKit.EventSkip, skipScoresMax: false), GolfPlayerKit.EventNextHole);
            string next = GolfPlayerKit.NextCourseSave("", Layout, round, Vector3.zero);
            Assert.AreEqual(0, GolfPlayerKit.DecodeBest(next, Layout));
        }

        // ---- When the save is written (#72, #83) ---------------------------
        // At each putt and once the ball is at rest, so leaving can't redo a hole or undo a putt.

        private static bool SaveDue(int[] round) { return GolfPlayerKit.HasOutcome(round, GolfPlayerKit.OutcomeSaveNow); }

        [Test]
        public void The_save_is_due_at_each_putt_and_once_the_ball_rests()
        {
            int[] round = Step(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound);
            int[] rolling = Step(round, GolfPlayerKit.EventPutt);
            Assert.IsTrue(SaveDue(rolling), "the putt itself counts the stroke");
            int[] atRest = Step(rolling, GolfPlayerKit.EventBallAtRest);
            Assert.IsTrue(SaveDue(atRest), "the ball came to rest after the putt");
            Assert.IsTrue(SaveDue(Step(atRest, GolfPlayerKit.EventPutt)), "the next putt");
        }

        [Test]
        public void A_penalty_that_moves_the_ball_makes_the_save_due()
        {
            foreach (int penalty in new[] { GolfPlayerKit.EventOutOfBounds, GolfPlayerKit.EventHazard, GolfPlayerKit.EventStuck, GolfPlayerKit.EventReset })
            {
                int[] rolling = Step(Step(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound), GolfPlayerKit.EventPutt);
                Assert.IsTrue(SaveDue(Step(rolling, penalty)), "penalty event " + penalty);
            }
        }

        [Test]
        public void The_save_is_due_when_a_round_starts_a_hole_finishes_and_the_round_ends_or_is_abandoned()
        {
            int[] started = Step(GolfPlayerKit.NewRound(2), GolfPlayerKit.EventStartRound);
            Assert.IsTrue(SaveDue(started), "a new round replaces the saved one");
            int[] sunk = Step(Step(started, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.IsTrue(SaveDue(sunk), "sunk");
            Assert.IsTrue(SaveDue(Step(started, GolfPlayerKit.EventSkip)), "skipped");
            Assert.IsTrue(SaveDue(Step(sunk, GolfPlayerKit.EventAbandon)), "abandoned");
            int[] lastHole = Step(sunk, GolfPlayerKit.EventNextHole);
            Assert.IsFalse(SaveDue(lastHole), "the finished hole's save already resumes on this tee");
            Assert.IsTrue(SaveDue(Step(Step(lastHole, GolfPlayerKit.EventSkip), GolfPlayerKit.EventNextHole)), "the round is over");
        }

        [Test]
        public void A_step_the_round_ignores_is_not_a_save()
        {
            int[] sunk = Step(Step(Step(GolfPlayerKit.NewRound(2), GolfPlayerKit.EventStartRound), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.IsFalse(SaveDue(Step(sunk, GolfPlayerKit.EventBallAtRest)), "no hole is being played");
            Assert.IsFalse(SaveDue(Step(sunk, GolfPlayerKit.EventHazard)));
            Assert.IsFalse(SaveDue(Step(GolfPlayerKit.NewRound(2), GolfPlayerKit.EventBallAtRest)), "no round");
        }

        [Test]
        public void A_save_that_already_holds_the_round_is_not_rewritten()
        {
            int[] round = Step(Step(Step(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound), GolfPlayerKit.EventPutt), GolfPlayerKit.EventBallAtRest);
            Vector3 rest = new Vector3(0.75f, 0.02f, 1.5f);
            string saved = GolfPlayerKit.NextCourseSave("", Layout, round, rest);
            Assert.AreEqual(saved, GolfPlayerKit.NextCourseSave(saved, Layout, Step(round, GolfPlayerKit.EventBallAtRest), rest), "unchanged: nothing to write");
            Assert.AreNotEqual(saved, GolfPlayerKit.NextCourseSave(saved, Layout, round, rest + Vector3.right * 0.1f), "the ball moved");
        }

        /// <summary>One step of play as the kit saves it: the course's save is rewritten only when the step makes it due.</summary>
        private static string Play(ref int[] round, int roundEvent, string saved, Vector3 rest)
        {
            round = Step(round, roundEvent);
            return SaveDue(round) ? GolfPlayerKit.NextCourseSave(saved, Layout, round, rest) : saved;
        }

        [Test]
        public void A_mid_hole_save_round_trips_its_hole_strokes_scores_and_rest_spot()
        {
            int[] round = Step(Step(Step(GolfPlayerKit.NewRound(3), GolfPlayerKit.EventStartRound), GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            round = Step(Step(Step(round, GolfPlayerKit.EventNextHole), GolfPlayerKit.EventPutt), GolfPlayerKit.EventBallAtRest);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(round), "a hole being played, not abandoned");
            Vector3 rest = new Vector3(-0.625f, 0.021f, 3.75f);

            string saved = GolfPlayerKit.NextCourseSave("", Layout, round, rest);
            Assert.AreEqual("1|1|0|1,1,-625,21,3750,1,-1,-1", saved, "the 1.0 format holds a mid-hole round as is");
            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(resumed));
            Assert.AreEqual(1, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(1, GolfPlayerKit.RoundStrokes(resumed));
            Assert.AreEqual(1, GolfPlayerKit.RoundScore(resumed, 0));
            Assert.AreEqual(GolfPlayerKit.NotPlayed, GolfPlayerKit.RoundScore(resumed, 1));
            Assert.That(Vector3.Distance(rest, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f));
        }

        [Test]
        public void Leaving_after_two_putts_resumes_at_the_second_rest_spot_with_both_strokes()
        {
            Vector3 tee = new Vector3(0f, 0.02f, 0f), first = new Vector3(0.4f, 0.02f, 1.1f), second = new Vector3(0.1f, 0.02f, 2.3f);
            int[] round = GolfPlayerKit.NewRound(3);
            string saved = Play(ref round, GolfPlayerKit.EventStartRound, "", tee);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
            saved = Play(ref round, GolfPlayerKit.EventBallAtRest, saved, first);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, first);
            saved = Play(ref round, GolfPlayerKit.EventBallAtRest, saved, second);
            // The player leaves the instance here: nothing more is written.

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 3);
            Assert.AreEqual(0, GolfPlayerKit.RoundHole(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(resumed), "the strokes are kept, so the hole can't be redone");
            Assert.That(Vector3.Distance(second, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f), "the ball waits where it stopped, not on the tee");

            resumed = Step(Step(resumed, GolfPlayerKit.EventPutt), GolfPlayerKit.EventSink);
            Assert.AreEqual(3, GolfPlayerKit.RoundScore(resumed, 0), "play carries on from the saved strokes");
        }

        [Test]
        public void Leaving_mid_roll_resumes_at_the_putts_start_spot_with_the_stroke_counted()
        {
            Vector3 tee = new Vector3(0f, 0.02f, 0f), first = new Vector3(0.4f, 0.02f, 1.1f);
            int[] round = GolfPlayerKit.NewRound(3);
            string saved = Play(ref round, GolfPlayerKit.EventStartRound, "", tee);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
            saved = Play(ref round, GolfPlayerKit.EventBallAtRest, saved, first);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, first);   // the ball's rest spot is still where the putt was taken from
            // The player leaves the instance here, with the ball still rolling.

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 3);
            Assert.AreEqual(GolfPlayerKit.PhasePlaying, GolfPlayerKit.RoundPhase(resumed));
            Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(resumed), "the putt that was rolling counts");
            Assert.That(Vector3.Distance(first, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f), "the ball waits where that putt was taken from");
        }

        [Test]
        public void Leaving_mid_roll_on_the_putt_that_reaches_max_strokes_resumes_into_the_cap()
        {
            Vector3 tee = new Vector3(0f, 0.02f, 0f);
            int[] round = GolfPlayerKit.NewRound(2);
            string saved = Play(ref round, GolfPlayerKit.EventStartRound, "", tee);
            for (int i = 0; i < Max - 1; i++)
            {
                saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
                saved = Play(ref round, GolfPlayerKit.EventBallAtRest, saved, tee);
            }
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
            // The player leaves the instance here, with the last allowed putt still rolling.

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 2);
            Assert.AreEqual(Max, GolfPlayerKit.RoundStrokes(resumed), "the last allowed putt counts");
            // The resumed ball waits at rest, so the kit steps the round as at rest: the max-stroke cap ends the hole.
            int[] capped = Step(resumed, GolfPlayerKit.EventBallAtRest);
            Assert.IsTrue(GolfPlayerKit.HasOutcome(capped, GolfPlayerKit.OutcomeStrokeCapped), "no putt is left");
            Assert.AreEqual(Max, GolfPlayerKit.RoundScore(capped, 0));
        }

        [Test]
        public void A_penalty_mid_roll_adds_one_stroke_to_the_putt()
        {
            foreach (int penalty in new[] { GolfPlayerKit.EventOutOfBounds, GolfPlayerKit.EventHazard, GolfPlayerKit.EventStuck, GolfPlayerKit.EventReset })
            {
                Vector3 tee = new Vector3(0f, 0.02f, 0f);
                int[] round = GolfPlayerKit.NewRound(2);
                string saved = Play(ref round, GolfPlayerKit.EventStartRound, "", tee);
                saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
                saved = Play(ref round, penalty, saved, tee);   // back to where the putt was taken from

                int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 2);
                Assert.AreEqual(2, GolfPlayerKit.RoundStrokes(resumed), "the putt and one penalty, event " + penalty);
                Assert.That(Vector3.Distance(tee, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f));
            }
        }

        [Test]
        public void Leaving_after_a_penalty_resumes_where_the_penalty_put_the_ball_with_the_penalty_counted()
        {
            Vector3 tee = new Vector3(0f, 0.02f, 0f), first = new Vector3(0.4f, 0.02f, 1.1f);
            int[] round = GolfPlayerKit.NewRound(2);
            string saved = Play(ref round, GolfPlayerKit.EventStartRound, "", tee);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, tee);
            saved = Play(ref round, GolfPlayerKit.EventBallAtRest, saved, first);
            saved = Play(ref round, GolfPlayerKit.EventPutt, saved, first);
            saved = Play(ref round, GolfPlayerKit.EventOutOfBounds, saved, first);   // back to where the putt was taken from

            int[] resumed = GolfPlayerKit.DecodeSavedRound(saved, Layout, 2);
            Assert.AreEqual(3, GolfPlayerKit.RoundStrokes(resumed), "two putts and the penalty");
            Assert.That(Vector3.Distance(first, GolfPlayerKit.DecodeSavedRest(saved)), Is.LessThan(0.001f));
        }

        [Test]
        public void With_nothing_to_save_nothing_is_written()
        {
            Assert.AreEqual("", GolfPlayerKit.NextCourseSave("", Layout, GolfPlayerKit.NewRound(3), Vector3.zero));
            Assert.AreEqual("", GolfPlayerKit.NextCourseSave(null, Layout, null, Vector3.zero));
        }

        private GameObject courses;

        [SetUp]
        public void MakeCourseParent() { courses = new GameObject("Courses"); }

        [TearDown]
        public void RemoveCourses() { Object.DestroyImmediate(courses); }

        private GolfCourse NewCourse(string courseName, string courseId)
        {
            GameObject go = new GameObject(courseName);
            go.transform.SetParent(courses.transform);
            GolfCourse course = go.AddComponent<GolfCourse>();
            course.courseName = courseName;
            course.courseId = courseId;
            return course;
        }

        [Test]
        public void Each_course_keeps_its_own_save_even_with_the_same_name()
        {
            string a = GolfPlayerKit.CourseSaveKey(NewCourse("Front Nine", "0123456789abcdef0123456789abcdef"));
            string b = GolfPlayerKit.CourseSaveKey(NewCourse("Front Nine", "fedcba9876543210fedcba9876543210"));
            Assert.AreNotEqual(a, b);
            StringAssert.StartsWith(GolfPlayerKit.SaveKeyPrefix, a);
        }

        [Test]
        public void A_course_with_no_Course_ID_is_not_saved()
        {
            Assert.AreEqual("", GolfPlayerKit.CourseSaveKey(NewCourse("Front Nine", "")));
            Assert.AreEqual("", GolfPlayerKit.CourseSaveKey(null));
        }

        [Test]
        public void Renaming_a_course_keeps_its_save()
        {
            GolfCourse course = NewCourse("Windmill Way", "0123456789abcdef0123456789abcdef");
            string key = GolfPlayerKit.CourseSaveKey(course);
            course.courseName = "Windmill Lane";
            Assert.AreEqual(key, GolfPlayerKit.CourseSaveKey(course));
        }

        /// <summary>A finished round on a course with this many holes, each sunk in the same number of putts.</summary>
        private static int[] PlayedRound(int holeCount, int sinkEachIn)
        {
            int[] round = Step(GolfPlayerKit.NewRound(holeCount), GolfPlayerKit.EventStartRound);
            for (int h = 0; h < holeCount; h++)
            {
                for (int i = 0; i < sinkEachIn; i++) round = Step(round, GolfPlayerKit.EventPutt);
                round = Step(Step(round, GolfPlayerKit.EventSink), GolfPlayerKit.EventNextHole);
            }
            Assert.AreEqual(GolfPlayerKit.PhaseRoundFinished, GolfPlayerKit.RoundPhase(round));
            return round;
        }
    }
}
