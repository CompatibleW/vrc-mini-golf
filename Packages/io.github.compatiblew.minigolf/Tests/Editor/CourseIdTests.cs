using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>The Course ID: set once by the editor when a course is created, then never changed.</summary>
    public class CourseIdTests
    {
        private GameObject root;

        [SetUp]
        public void MakeRoot() { root = new GameObject("Courses"); }

        [TearDown]
        public void RemoveRoot() { Object.DestroyImmediate(root); }

        private GolfCourse NewCourse(string courseName)
        {
            GameObject go = new GameObject(courseName);
            go.transform.SetParent(root.transform);
            GolfCourse course = go.AddComponent<GolfCourse>();
            course.courseName = courseName;
            return course;
        }

        [Test]
        public void A_new_course_gets_a_Course_ID()
        {
            GolfCourse course = NewCourse("Front Nine");
            GolfRefresh.EnsureCourseId(course);
            Assert.IsFalse(string.IsNullOrEmpty(course.courseId));
        }

        [Test]
        public void Every_new_course_gets_its_own_Course_ID()
        {
            GolfCourse a = NewCourse("Front Nine");
            GolfCourse b = NewCourse("Front Nine");
            GolfRefresh.EnsureCourseId(a);
            GolfRefresh.EnsureCourseId(b);
            Assert.AreNotEqual(a.courseId, b.courseId);
        }

        [Test]
        public void A_course_keeps_its_Course_ID_when_renamed_or_refreshed()
        {
            GolfCourse course = NewCourse("Front Nine");
            GolfRefresh.EnsureCourseId(course);
            string id = course.courseId;

            course.courseName = "Back Nine";
            GolfRefresh.EnsureCourseId(course);
            GolfRefresh.RefreshCourse(course);
            Assert.AreEqual(id, course.courseId);
        }

        [Test]
        public void Refreshing_a_course_with_no_Course_ID_gives_it_one()
        {
            GolfCourse course = NewCourse("Front Nine");
            GolfRefresh.RefreshCourse(course);
            Assert.IsFalse(string.IsNullOrEmpty(course.courseId));
        }
    }
}
