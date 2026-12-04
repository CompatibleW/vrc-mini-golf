using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3.Editor;
using VRC.SDKBase.Editor;
using CourseLayout = Compatible.MiniGolf.Editor.LayoutFingerprint.CourseLayout;
using Object = UnityEngine.Object;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// Each course's layout as of its last successful upload, by world and Course ID (players'
    /// saves belong to a world, so a scene uploaded as two worlds keeps two). Kept in a small JSON
    /// file in the project's ProjectSettings folder: it stays with the project (and its version
    /// control) but never goes into the world players download, and uploading changes no scene.
    /// The file only changes when a course's uploaded layout does.
    /// </summary>
    public static class UploadedLayouts
    {
        /// <summary>Where the project keeps the uploaded layouts, relative to the project folder.</summary>
        public const string ProjectFile = "ProjectSettings/Packages/io.github.compatiblew.minigolf/UploadedLayouts.json";

        /// <summary>The file in use: <see cref="ProjectFile"/>, except while tests point it elsewhere.</summary>
        public static string FilePath = ProjectFile;

        // The layouts of the build being made, then of the last build that succeeded (what the SDK
        // uploads). Kept for the editor session, through script reloads; per file, so tests never
        // touch a real build's.
        private static string BuildingKey => "Compatible.MiniGolf.UploadedLayouts.Building:" + FilePath;
        private static string LastBuildKey => "Compatible.MiniGolf.UploadedLayouts.LastBuild:" + FilePath;

        [Serializable]
        private sealed class World
        {
            public string worldId = "";
            public List<CourseLayout> courses = new List<CourseLayout>();
        }

        [Serializable]
        private sealed class LayoutFile
        {
            public List<World> worlds = new List<World>();
        }

        /// <summary>The open scene's VRChat world ID, or "" before its first upload.</summary>
        public static string SceneWorldId()
        {
            PipelineManager pm = Object.FindObjectOfType<PipelineManager>(true);
            return pm != null && pm.blueprintId != null ? pm.blueprintId : "";
        }

        /// <summary>Each course's layout at its last successful upload to the world, by Course ID.</summary>
        public static Dictionary<string, CourseLayout> InWorld(string worldId)
        {
            World world = Read().worlds.FirstOrDefault(w => w.worldId == worldId);
            var layouts = new Dictionary<string, CourseLayout>();
            if (world != null)
                foreach (CourseLayout c in world.courses)
                    if (!string.IsNullOrEmpty(c.courseId)) layouts[c.courseId] = c;
            return layouts;
        }

        // ---- The upload, step by step (see UploadedLayoutsListener) -----------------------------

        /// <summary>A VRChat build was requested and the validator let it go ahead: take every course's layout as built.</summary>
        public static void BuildRequested()
        {
            var building = new World();
            foreach (GolfCourse course in Object.FindObjectsOfType<GolfCourse>(true))
            {
                CourseLayout layout = LayoutFingerprint.Of(course);
                if (layout != null) building.courses.Add(layout);
            }
            SessionState.SetString(BuildingKey, JsonUtility.ToJson(building));
        }

        /// <summary>The build succeeded: its layouts are what an upload of it would upload. A build that fails changes nothing.</summary>
        public static void BuildSucceeded()
        {
            string building = SessionState.GetString(BuildingKey, "");
            SessionState.EraseString(BuildingKey);
            if (building.Length > 0) SessionState.SetString(LastBuildKey, building);
        }

        /// <summary>
        /// How each course in the last build changed since its last upload to the world, without
        /// its layout version being raised: the creator is asked about these before it's uploaded.
        /// </summary>
        public static List<string> UnraisedChanges(string worldId)
        {
            var changes = new List<string>();
            World lastBuild = LastBuild();
            if (lastBuild == null) return changes;
            Dictionary<string, CourseLayout> uploaded = InWorld(worldId);
            foreach (CourseLayout built in lastBuild.courses)
            {
                uploaded.TryGetValue(built.courseId, out CourseLayout was);
                string change = LayoutFingerprint.ChangeSinceUpload(was, built);
                if (change != null) changes.Add("'" + CourseName(built.courseId) + "': " + change);
            }
            return changes;
        }

        /// <summary>The VRChat SDK uploaded the last build to the world: keep its layouts.</summary>
        public static void UploadSucceeded(string worldId)
        {
            World lastBuild = LastBuild();
            if (lastBuild == null || lastBuild.courses.Count == 0) return;   // no file for a world without courses

            LayoutFile file = Read();
            World world = file.worlds.FirstOrDefault(w => w.worldId == worldId);
            if (world == null) file.worlds.Add(world = new World { worldId = worldId ?? "" });
            foreach (CourseLayout built in lastBuild.courses)
            {
                int i = world.courses.FindIndex(c => c.courseId == built.courseId);
                if (i < 0) world.courses.Add(built);
                else world.courses[i] = LayoutFingerprint.AfterUpload(world.courses[i], built);
            }
            world.courses.Sort((a, b) => string.CompareOrdinal(a.courseId, b.courseId));
            file.worlds.Sort((a, b) => string.CompareOrdinal(a.worldId, b.worldId));
            Write(file);
        }

        // ---- Helpers -------------------------------------------------------------------------

        private static World LastBuild()
        {
            string json = SessionState.GetString(LastBuildKey, "");
            return json.Length == 0 ? null : JsonUtility.FromJson<World>(json);
        }

        private static string CourseName(string courseId)
        {
            GolfCourse course = Object.FindObjectsOfType<GolfCourse>(true).FirstOrDefault(c => c.courseId == courseId);
            return course != null ? course.courseName : courseId;
        }

        private static LayoutFile Read()
        {
            try
            {
                if (!File.Exists(FilePath)) return new LayoutFile();
                return JsonUtility.FromJson<LayoutFile>(File.ReadAllText(FilePath)) ?? new LayoutFile();
            }
            catch (Exception e) when (e is ArgumentException || e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[VRC Mini Golf] Couldn't read " + FilePath + ", so layout changes since the last upload aren't checked: " + e.Message);
                return new LayoutFile();
            }
        }

        /// <summary>Write the file only when its text changes, so it never shows up as a change on its own.</summary>
        private static void Write(LayoutFile file)
        {
            string json = JsonUtility.ToJson(file, true) + "\n";
            try
            {
                if (File.Exists(FilePath) && File.ReadAllText(FilePath) == json) return;
                string folder = Path.GetDirectoryName(FilePath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.WriteAllText(FilePath, json);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("[VRC Mini Golf] Couldn't save the uploaded courses' layouts to " + FilePath + ", so the next layout check compares against an older upload: " + e.Message);
            }
        }
    }

    /// <summary>
    /// Follows the VRChat SDK's builds and uploads while its Builder panel is open (where they
    /// start), so <see cref="UploadedLayouts"/> keeps only layouts that were built and uploaded,
    /// and asks before uploading holes that changed without a raised layout version.
    /// </summary>
    [InitializeOnLoad]
    internal static class UploadedLayoutsListener
    {
        static UploadedLayoutsListener()
        {
            VRCSdkControlPanel.OnSdkPanelEnable += (sender, e) => Listen();
            EditorApplication.delayCall += Listen;   // the panel was already open before a script reload
        }

        private static void Listen()
        {
            if (VRCSdkControlPanel.window == null) return;
            if (!VRCSdkControlPanel.TryGetBuilder(out IVRCSdkWorldBuilderApi builder)) return;
            builder.OnSdkBuildSuccess -= BuildSucceeded;
            builder.OnSdkBuildSuccess += BuildSucceeded;
            builder.OnSdkUploadStart -= UploadStarting;
            builder.OnSdkUploadStart += UploadStarting;
            builder.OnSdkUploadSuccess -= UploadSucceeded;
            builder.OnSdkUploadSuccess += UploadSucceeded;
        }

        private static void BuildSucceeded(object sender, string bundlePath) => UploadedLayouts.BuildSucceeded();

        private static void UploadSucceeded(object sender, string worldId) => UploadedLayouts.UploadSucceeded(worldId);

        /// <summary>
        /// The validator's layout warning, as a question before the upload: the build already holds
        /// the layout version, so raising it means cancelling and building again. Never raises it.
        /// </summary>
        private static void UploadStarting(object sender, EventArgs e)
        {
            if (Application.isBatchMode) return;
            List<string> changes = UploadedLayouts.UnraisedChanges(UploadedLayouts.SceneWorldId());
            if (changes.Count == 0) return;
            string text = (changes.Count == 1 ? "A course has" : "Some courses have") + " changed since the last upload, but the layout version wasn't raised:\n"
                + string.Join("\n", changes.Select(c => "• " + c))
                + "\n\nIf players' saved rounds and personal bests no longer fit the holes, cancel, raise the course's layout version (which resets them) and upload again. If they still fit, upload as it is.";
            if (!EditorUtility.DisplayDialog("VRC Mini Golf: raise the layout version?", text, "Upload as it is", "Cancel upload"))
                (sender as IVRCSdkBuilderApi)?.CancelUpload();
        }
    }
}
