using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Compatible.MiniGolf
{
    /// <summary>
    /// World-space scoreboard for one course. Reads every player's kit once a
    /// second; nothing is synced by the board itself. Players who leave stay
    /// on the board marked "away" until the instance empties.
    /// Pure view: replace it with your own UI that reads the same kit getters.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GolfScoreboard : UdonSharpBehaviour
    {
        public GolfManager manager;
        public GolfCourse course;
        public TextMeshPro table;
        [Tooltip("Rows shown at once; your own row is always added if it would be cut.")]
        public int maxRows = 16;
        [Tooltip("Courses with more holes than this page through front/back halves.")]
        public int holesPerPage = 12;

        private const int CacheSize = 96;
        private string[] cacheName = new string[CacheSize];
        private int[] cacheScores = new int[CacheSize * 36];
        private int[] cacheCurrentHole = new int[CacheSize];
        private bool[] cachePresent = new bool[CacheSize];
        private bool[] cacheUsed = new bool[CacheSize];
        private int[] cacheOrder = new int[CacheSize];

        private VRCPlayerApi[] players = new VRCPlayerApi[100];
        private float nextRefresh;
        private int page;
        private float nextPageFlip;

        private void Update()
        {
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + 1f;
            Refresh();
        }

        public void Refresh()
        {
            if (manager == null || course == null || table == null) return;
            int holes = Mathf.Min(course.GetHoleCount(), 36);

            for (int i = 0; i < CacheSize; i++) cachePresent[i] = false;

            int count = VRCPlayerApi.GetPlayerCount();
            VRCPlayerApi.GetPlayers(players);
            for (int p = 0; p < count && p < players.Length; p++)
            {
                VRCPlayerApi player = players[p];
                if (player == null || !Utilities.IsValid(player)) continue;
                GolfPlayerKit kit = manager.GetKit(player);
                if (kit == null || kit.GetCourse() != course) continue;
                if (kit.GetHolesPlayed() == 0 && !kit.IsRoundActive()) continue;

                int slot = FindOrAddSlot(player.displayName);
                if (slot < 0) continue;
                cachePresent[slot] = true;
                for (int h = 0; h < holes; h++) cacheScores[slot * 36 + h] = kit.GetHoleScore(h);
                cacheCurrentHole[slot] = kit.IsRoundActive() ? kit.GetHoleIndex() : -1;
            }

            int rows = SortRows(holes);
            table.text = BuildTable(holes, rows);
        }

        private int FindOrAddSlot(string name)
        {
            int free = -1;
            for (int i = 0; i < CacheSize; i++)
            {
                if (cacheUsed[i] && cacheName[i] == name) return i;
                if (!cacheUsed[i] && free < 0) free = i;
            }
            if (free < 0) return -1;
            cacheUsed[free] = true;
            cacheName[free] = name;
            for (int h = 0; h < 36; h++) cacheScores[free * 36 + h] = -1;
            return free;
        }

        // Order: most holes played first, then best score to par.
        private int SortRows(int holes)
        {
            int n = 0;
            for (int i = 0; i < CacheSize; i++)
            {
                if (cacheUsed[i]) cacheOrder[n++] = i;
            }
            for (int a = 1; a < n; a++)
            {
                int item = cacheOrder[a];
                int b = a - 1;
                while (b >= 0 && Before(item, cacheOrder[b], holes))
                {
                    cacheOrder[b + 1] = cacheOrder[b];
                    b--;
                }
                cacheOrder[b + 1] = item;
            }
            return n;
        }

        private bool Before(int x, int y, int holes)
        {
            int px = Played(x, holes), py = Played(y, holes);
            if (px != py) return px > py;
            return ToPar(x, holes) < ToPar(y, holes);
        }

        private int Played(int slot, int holes)
        {
            int n = 0;
            for (int h = 0; h < holes; h++) if (cacheScores[slot * 36 + h] >= 0) n++;
            return n;
        }

        private int Total(int slot, int holes)
        {
            int t = 0;
            for (int h = 0; h < holes; h++)
            {
                int s = cacheScores[slot * 36 + h];
                if (s > 0) t += s;
            }
            return t;
        }

        private int ToPar(int slot, int holes)
        {
            int d = 0;
            for (int h = 0; h < holes; h++)
            {
                int s = cacheScores[slot * 36 + h];
                if (s > 0 && course.holes[h] != null) d += s - course.holes[h].par;
            }
            return d;
        }

        private string BuildTable(int holes, int rowCount)
        {
            // Paging for long courses
            int first = 0, last = holes;
            if (holes > holesPerPage)
            {
                if (Time.time > nextPageFlip)
                {
                    page = 1 - page;
                    nextPageFlip = Time.time + 8f;
                }
                int half = (holes + 1) / 2;
                first = page == 0 ? 0 : half;
                last = page == 0 ? half : holes;
            }

            float nameW = 9f;
            float holeW = 2.2f;
            float totX = nameW + (last - first) * holeW + 0.6f;
            float parX = totX + 3f;

            string s = "<b>" + course.courseName + "</b>\n";
            s += "<pos=0em>Hole";
            for (int h = first; h < last; h++) s += "<pos=" + F(nameW + (h - first) * holeW) + "em>" + (h + 1);
            s += "<pos=" + F(totX) + "em>Tot<pos=" + F(parX) + "em>+/-\n";
            s += "<color=#aaaaaa><pos=0em>Par";
            int parTotal = 0;
            for (int h = first; h < last; h++)
            {
                int par = course.holes[h] != null ? course.holes[h].par : 0;
                s += "<pos=" + F(nameW + (h - first) * holeW) + "em>" + par;
            }
            for (int h = 0; h < holes; h++) if (course.holes[h] != null) parTotal += course.holes[h].par;
            s += "<pos=" + F(totX) + "em>" + parTotal + "</color>\n";

            string localName = Networking.LocalPlayer != null ? Networking.LocalPlayer.displayName : "";
            bool localShown = false;
            for (int r = 0; r < rowCount; r++)
            {
                int slot = cacheOrder[r];
                bool isLocal = cacheName[slot] == localName;
                if (r >= maxRows && !(isLocal && !localShown)) continue;
                if (isLocal) localShown = true;
                s += BuildRow(slot, first, last, holes, nameW, holeW, totX, parX, isLocal);
            }
            if (rowCount == 0) s += "\n<color=#aaaaaa>Pick up your putter to start.</color>";
            return s;
        }

        private string BuildRow(int slot, int first, int last, int holes, float nameW, float holeW, float totX, float parX, bool isLocal)
        {
            string name = cacheName[slot];
            if (name.Length > 14) name = name.Substring(0, 13) + "…";
            string row = isLocal ? "<color=#ffe680>" : (cachePresent[slot] ? "" : "<color=#888888>");
            row += "<pos=0em>" + name + (cachePresent[slot] ? "" : " (away)");
            for (int h = first; h < last; h++)
            {
                int sc = cacheScores[slot * 36 + h];
                string cell = sc > 0 ? sc.ToString() : (sc == 0 ? "-" : (cacheCurrentHole[slot] == h ? "•" : ""));
                if (sc == 1) cell = "<b>1</b>";
                row += "<pos=" + F(nameW + (h - first) * holeW) + "em>" + cell;
            }
            int tp = ToPar(slot, holes);
            string par = tp == 0 ? "E" : (tp > 0 ? "+" + tp : tp.ToString());
            row += "<pos=" + F(totX) + "em>" + Total(slot, holes) + "<pos=" + F(parX) + "em>" + par;
            if (isLocal || !cachePresent[slot]) row += "</color>";
            return row + "\n";
        }

        private string F(float v)
        {
            // Whole tenths, written without a decimal comma in any locale.
            int tenths = Mathf.RoundToInt(v * 10f);
            return (tenths / 10) + "." + (tenths % 10);
        }
    }
}
