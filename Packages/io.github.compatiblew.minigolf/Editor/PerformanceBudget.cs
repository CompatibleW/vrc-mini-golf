using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// The published performance budget for the prefab's own parts, on a Quest 2 at 80 players and
    /// 72 Hz, and what art costs against it. A miss means fixing the art or the code, never raising
    /// a number.
    ///
    /// Draw calls are counted as the spec's asset test counts them: one per material the art uses.
    /// That is what batching reaches when it can: the pieces and the hole's and course's own art
    /// are static and share materials, and every shipped material has GPU instancing on for copies
    /// of one mesh. Not everything batches, though: a kit moves, its parts are different meshes,
    /// its ball and tinted area carry the player's colour, and each text is a mesh of its own, so
    /// on a Quest a kit costs more calls than this count (one per renderer at worst). The stress
    /// scene's profile on a Quest 2 is where the real cost is read; this count keeps the art from
    /// growing materials. Triangles are the meshes', two for each letter of text (text filled in
    /// as the game runs at its longest), and each trail's at its longest. The trail allowance is
    /// <see cref="CosmeticBudget"/>'s, counted per trail since trails never batch. The download
    /// leaves out TextMesh Pro's font, which the world's project brings.
    /// </summary>
    public static class PerformanceBudget
    {
        /// <summary>A kit: what every player sees of one during its owner's round (its ball, its putter with any head, its status label).</summary>
        public const int KitDrawCalls = 3;
        public const int KitTriangles = 2000;
        /// <summary>A hole's own art: its tee, cup, flag and tee panel.</summary>
        public const int HoleDrawCalls = 3;
        public const int HoleTriangles = 1000;
        /// <summary>A course's own art: its start station with the putter rack, and its scoreboard.</summary>
        public const int CourseDrawCalls = 6;
        public const int CourseTriangles = 5000;
        /// <summary>
        /// A course built from starter pieces, with every one of its holes: however many holes and
        /// pieces, they batch, so it draws in this many calls. Its own art, the pieces' three surfaces,
        /// and the holes' still art, whose cups (a real-looking hole, #76) draw together in one.
        /// </summary>
        public const int BuiltCourseDrawCalls = 7;
        /// <summary>What the prefab adds to a world's download, with the starter catalog: 10 MB.</summary>
        public const long DownloadBytes = 10L * 1000 * 1000;

        public static readonly Cost KitLimit = new Cost(KitDrawCalls, KitTriangles);
        public static readonly Cost HoleLimit = new Cost(HoleDrawCalls, HoleTriangles);
        public static readonly Cost CourseLimit = new Cost(CourseDrawCalls, CourseTriangles);

        /// <summary>What some art costs to draw.</summary>
        public readonly struct Cost
        {
            public readonly int DrawCalls;
            public readonly int Triangles;

            public Cost(int drawCalls, int triangles)
            {
                DrawCalls = drawCalls;
                Triangles = triangles;
            }

            /// <summary>No more draw calls and no more triangles than the limit.</summary>
            public bool Within(Cost limit) => DrawCalls <= limit.DrawCalls && Triangles <= limit.Triangles;

            public override string ToString() => DrawCalls + " draw calls, " + Triangles + " triangles";
        }

        /// <summary>What these objects and everything in them cost to draw, shown or hidden.</summary>
        public static Cost Of(params GameObject[] art) => Of((IEnumerable<GameObject>)art);

        public static Cost Of(IEnumerable<GameObject> art)
        {
            return Of(art.Where(go => go != null).SelectMany(go => go.GetComponentsInChildren<Renderer>(true)));
        }

        /// <summary>What these renderers cost to draw: one call per material, and their triangles.</summary>
        public static Cost Of(IEnumerable<Renderer> renderers)
        {
            var materials = new HashSet<Material>();
            int triangles = 0;
            foreach (Renderer r in renderers.Distinct())
            {
                if (r == null) continue;
                foreach (Material m in r.sharedMaterials)
                    if (m != null) materials.Add(m);
                triangles += Triangles(r);
            }
            return new Cost(materials.Count, triangles);
        }

        /// <summary>
        /// What every player sees of a kit during its owner's round: its ball, its putter with this
        /// head's art (null: the standard head) and its status label. Not its trail, which has an
        /// allowance of its own, nor what only the owner sees (the aim guide and the Putt panels).
        /// </summary>
        public static Cost Kit(GolfPlayerKit kit, GameObject head)
        {
            var renderers = new List<Renderer>();
            if (kit == null) return new Cost(0, 0);
            if (kit.ball != null)
                renderers.AddRange(kit.ball.GetComponentsInChildren<Renderer>(true).Where(r => !(r is TrailRenderer)));
            GolfPutter putter = kit.putter;
            if (putter != null)
            {
                GolfPutterHead heads = putter.head != null ? putter.head.GetComponent<GolfPutterHead>() : null;
                GameObject[] standard = heads != null && heads.standardArt != null ? heads.standardArt : new GameObject[0];
                foreach (Renderer r in putter.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == putter.aimGuide) continue;
                    if (head != null && standard.Any(s => s != null && r.transform.IsChildOf(s.transform))) continue;
                    renderers.Add(r);
                }
                if (head != null) renderers.AddRange(head.GetComponentsInChildren<Renderer>(true));
            }
            if (kit.statusText != null) renderers.Add(kit.statusText.GetComponent<Renderer>());
            return Of(renderers);
        }

        // ---- Text filled in as the game runs, counted at its longest -----------------------------

        /// <summary>
        /// The most letters a kit's status label shows: a full VRChat display name, then for
        /// example "Hole 18/18  Par 5" and "Strokes 12   Total 120".
        /// </summary>
        public const int StatusLabelLetters = 15 + 13 + 18;

        /// <summary>The most letters a start station's info line shows (settings, best score, what to do next).</summary>
        public const int PanelInfoLetters = 150;

        /// <summary>
        /// The most letters a scoreboard shows: the course name, the hole and par rows, and a row
        /// per player shown (up to maxRows, and your own), each a dot, a name cut at 13 letters,
        /// a score per hole on the page, the total and the score to par.
        /// </summary>
        public static int ScoreboardLetters(GolfScoreboard board)
        {
            int holes = Mathf.Max(1, board.holesPerPage);
            int perRow = 1 + 13 + 2 * holes + 3 + 3;
            return 30 + (4 + 2 * holes + 6) + (3 + 2 * holes + 3) + (Mathf.Max(0, board.maxRows) + 1) * perRow;
        }

        /// <summary>The longest How to play text, for any way of putting.</summary>
        private static int HowToPlayLetters()
        {
            int most = 0;
            foreach (int method in new[] { GolfPutter.MethodSwing, GolfPutter.MethodVRPanel, GolfPutter.MethodClickCharge, GolfPutter.MethodTouchPanel, GolfPutter.MethodHoldCharge })
                foreach (bool freeSwing in new[] { false, true })
                    most = Mathf.Max(most, Letters(GolfPanel.HowToPlayText(method, freeSwing)));
            return most;
        }

        /// <summary>The most letters a text can show: its own, or as many as the game fills it with.</summary>
        private static int TextLetters(TMP_Text text)
        {
            int letters = Letters(text.text);
            GolfPlayerKit kit = text.GetComponentInParent<GolfPlayerKit>(true);
            if (kit != null && kit.statusText == text) letters = Mathf.Max(letters, StatusLabelLetters);
            GolfScoreboard board = text.GetComponentInParent<GolfScoreboard>(true);
            if (board != null && board.table == text) letters = Mathf.Max(letters, ScoreboardLetters(board));
            GolfPanel panel = text.GetComponentInParent<GolfPanel>(true);
            if (panel != null && panel.infoText == text) letters = Mathf.Max(letters, PanelInfoLetters);
            if (panel != null && panel.howToPlayText == text) letters = Mathf.Max(letters, HowToPlayLetters());
            return letters;
        }

        // ---- Triangles ---------------------------------------------------------------------------

        private static int Triangles(Renderer r)
        {
            switch (r)
            {
                case TrailRenderer t:
                    return CosmeticBudget.TrailTriangles(t.time, t.minVertexDistance, t.numCornerVertices, t.numCapVertices);
                case LineRenderer l:
                    return 2 * Mathf.Max(0, l.positionCount - 1);
                case SkinnedMeshRenderer s:
                    return MeshTriangles(s.sharedMesh);
            }
            TMP_Text text = r.GetComponent<TMP_Text>();
            if (text != null) return 2 * TextLetters(text);
            MeshFilter f = r.GetComponent<MeshFilter>();
            return f != null ? MeshTriangles(f.sharedMesh) : 0;
        }

        private static int MeshTriangles(Mesh mesh)
        {
            if (mesh == null) return 0;
            long indices = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            return (int)(indices / 3);
        }

        private static readonly Regex Tag = new Regex("<[^>]*>");

        /// <summary>The letters a text draws (two triangles each): rich-text tags and spaces draw nothing.</summary>
        private static int Letters(string text)
        {
            string shown = Tag.Replace(text ?? "", "");
            return shown.Count(c => !char.IsWhiteSpace(c));
        }

        // ---- Download ----------------------------------------------------------------------------

        /// <summary>
        /// At most what the package adds to a world's download, starter catalog and sounds
        /// included: every runtime asset at its size on disk (text assets and uncompressed sounds
        /// are bigger than what is uploaded), and each texture at its full uncompressed size with
        /// mipmaps. Scripts aren't uploaded; their compiled programs are.
        /// </summary>
        public static long DownloadUpperBound()
        {
            string root = MiniGolfSetup.PackageRoot + "/Runtime";
            long total = 0;
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.EndsWith(".meta") || path.EndsWith(".cs")) continue;
                if (AssetDatabase.LoadMainAssetAtPath(path) is Texture2D texture)
                    total += (long)texture.width * texture.height * 4 * 4 / 3;
                else
                    total += new FileInfo(path).Length;
            }
            return total;
        }
    }
}
