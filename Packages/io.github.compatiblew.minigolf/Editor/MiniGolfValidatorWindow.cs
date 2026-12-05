using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The validator's results: every issue with its stable name (a link to its entry in the
    /// Validator reference), a Select button for the object at fault and, where the problem has
    /// one right fix, a Fix button.
    /// </summary>
    public class MiniGolfValidatorWindow : EditorWindow
    {
        private List<MiniGolfValidator.Issue> issues = new List<MiniGolfValidator.Issue>();
        private Vector2 scroll;
        private GUIStyle message;

        /// <summary>Refresh the lists, validate the open scenes and show the results.</summary>
        public static void Open()
        {
            var window = GetWindow<MiniGolfValidatorWindow>(false, "Mini Golf Validator");
            window.Revalidate();
            window.Show();
        }

        private void OnEnable()
        {
            // After a script reload the list is gone: show it again, without changing the scene.
            // The delay lets the scene finish loading first.
            EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                issues = MiniGolfValidator.Validate();
                Repaint();
            };
        }

        /// <summary>Validate again on the creator's request, refreshing the lists first as before a build.</summary>
        private void Revalidate()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) GolfRefresh.RefreshAll();
            issues = MiniGolfValidator.Validate();
            Repaint();
        }

        private void OnGUI()
        {
            if (message == null) message = new GUIStyle(EditorStyles.label) { wordWrap = true };
            int errors = issues.Count(i => i.IsError);
            int fixable = issues.Count(i => i.IsError && i.HasFix);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button("Validate again", EditorStyles.toolbarButton)) Revalidate();
                using (new EditorGUI.DisabledScope(fixable == 0))
                    if (GUILayout.Button("Fix all errors" + (fixable > 0 ? " (" + fixable + ")" : ""), EditorStyles.toolbarButton))
                    {
                        issues = MiniGolfValidator.FixErrors(issues);
                        GUIUtility.ExitGUI();
                    }
                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.LabelField(issues.Count == 0
                ? "No problems found."
                : errors + (errors == 1 ? " error" : " errors") + " (block the upload) and " + (issues.Count - errors) + (issues.Count - errors == 1 ? " warning." : " warnings."),
                EditorStyles.boldLabel);

            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (MiniGolfValidator.Issue issue in issues)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUIContent icon = EditorGUIUtility.IconContent(issue.IsError ? "console.erroricon" : "console.warnicon");
                    GUILayout.Label(icon, GUILayout.Width(36), GUILayout.Height(36));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        if (EditorGUILayout.LinkButton(new GUIContent(issue.Name, "Open this issue's entry in the Validator reference.")))
                            Application.OpenURL(MiniGolfDocs.ValidatorReferenceUrl(issue.Name));
                        EditorGUILayout.LabelField(issue.Message, message);
                    }
                    using (new EditorGUILayout.VerticalScope(GUILayout.Width(60)))
                    {
                        using (new EditorGUI.DisabledScope(issue.Target == null))
                            if (GUILayout.Button("Select"))
                            {
                                Selection.activeObject = issue.Target;
                                EditorGUIUtility.PingObject(issue.Target);
                            }
                        if (issue.HasFix && GUILayout.Button("Fix"))
                        {
                            Undo.SetCurrentGroupName("Fix: " + issue.Name);
                            issue.Fix();
                            Revalidate();
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
