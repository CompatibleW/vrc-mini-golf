using NUnit.Framework;
using UnityEngine;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Cosmetic resolution (ADR-0005): a player's choice in each slot is a Cosmetic ID, and the
    /// catalog turns it into what their ball shows. A slot with nothing chosen, or whose choice is
    /// no longer in the catalog, shows its default.
    /// </summary>
    public class CosmeticTests
    {
        private GameObject root;

        [SetUp]
        public void MakeRoot() { root = new GameObject("Cosmetics"); }

        [TearDown]
        public void RemoveRoot() { Object.DestroyImmediate(root); }

        private static readonly Color Red = new Color(0.9f, 0.2f, 0.2f);
        private static readonly Color Blue = new Color(0.2f, 0.3f, 0.9f);

        /// <summary>A catalog with the four defaults, two colours and one pattern.</summary>
        private GolfCatalog NewCatalog()
        {
            var catalog = new GameObject("Catalog").AddComponent<GolfCatalog>();
            catalog.transform.SetParent(root.transform);
            catalog.colourIds = new[] { GolfCatalog.DefaultColourId, "colour-red", "colour-blue" };
            catalog.colourNames = new[] { "Automatic", "Red", "Blue" };
            catalog.colours = new[] { Color.white, Red, Blue };
            catalog.patternIds = new[] { GolfCatalog.DefaultPatternId, "pattern-stripes" };
            catalog.patternNames = new[] { "Plain", "Stripes" };
            catalog.patternMasks = new[] { null, Texture2D.grayTexture };
            catalog.trailIds = new[] { GolfCatalog.DefaultTrailId };
            catalog.trailNames = new[] { "No trail" };
            catalog.trailArt = new GameObject[1];
            catalog.headIds = new[] { GolfCatalog.DefaultHeadId };
            catalog.headNames = new[] { "Standard" };
            catalog.headArt = new GameObject[1];
            return catalog;
        }

        // ---- Resolution ------------------------------------------------------------------------

        [Test]
        public void A_chosen_colour_in_the_catalog_is_the_balls_colour()
        {
            GolfCatalog catalog = NewCatalog();
            Assert.AreEqual(Blue, catalog.ColourOf("colour-blue", 7));
            Assert.AreEqual("Blue", catalog.NameOf(GolfCatalog.SlotColour, "colour-blue"));
        }

        [Test]
        public void With_no_colour_chosen_the_ball_has_its_automatic_colour_from_the_player_id()
        {
            GolfCatalog catalog = NewCatalog();
            Assert.AreEqual(GolfCatalog.AutomaticColour(7), catalog.ColourOf("", 7));
            Assert.AreEqual(GolfCatalog.AutomaticColour(7), catalog.ColourOf(GolfCatalog.DefaultColourId, 7), "Automatic chosen on purpose");
            Assert.AreEqual("Automatic", catalog.NameOf(GolfCatalog.SlotColour, ""));
        }

        [Test]
        public void Players_get_different_automatic_colours()
        {
            Assert.AreNotEqual(GolfCatalog.AutomaticColour(1), GolfCatalog.AutomaticColour(2));
            Assert.AreEqual(GolfCatalog.AutomaticColour(3), GolfCatalog.AutomaticColour(3), "the same player always gets the same one");
        }

        [Test]
        public void A_colour_no_longer_in_the_catalog_shows_the_default()
        {
            GolfCatalog catalog = NewCatalog();
            Assert.AreEqual(GolfCatalog.AutomaticColour(7), catalog.ColourOf("colour-removed", 7));
            Assert.AreEqual("Automatic", catalog.NameOf(GolfCatalog.SlotColour, "colour-removed"));
        }

        [Test]
        public void A_chosen_pattern_is_its_mask_and_Plain_or_a_missing_pattern_shows_the_balls_own_art()
        {
            GolfCatalog catalog = NewCatalog();
            Assert.AreSame(Texture2D.grayTexture, catalog.PatternOf("pattern-stripes"));
            Assert.IsNull(catalog.PatternOf(GolfCatalog.DefaultPatternId), "Plain shows the ball's own art");
            Assert.IsNull(catalog.PatternOf(""), "nothing chosen");
            Assert.IsNull(catalog.PatternOf("pattern-removed"), "no longer in the catalog");
        }

        [Test]
        public void A_slot_resolves_to_its_default_entry_when_the_choice_is_missing()
        {
            string[] ids = { "colour-automatic", "colour-red", "colour-blue" };
            Assert.AreEqual(2, GolfCatalog.EntryIndex(ids, "colour-blue"));
            Assert.AreEqual(0, GolfCatalog.EntryIndex(ids, ""));
            Assert.AreEqual(0, GolfCatalog.EntryIndex(ids, null));
            Assert.AreEqual(0, GolfCatalog.EntryIndex(ids, "colour-removed"));
            Assert.AreEqual(0, GolfCatalog.EntryIndex(null, "colour-red"), "a world without a catalog");
        }

        // ---- Picking -----------------------------------------------------------------------------

        [Test]
        public void Next_and_previous_step_through_the_slot_and_wrap_around()
        {
            string[] ids = { "colour-automatic", "colour-red", "colour-blue" };
            Assert.AreEqual("colour-red", GolfCatalog.SteppedId(ids, "colour-automatic", 1));
            Assert.AreEqual("colour-automatic", GolfCatalog.SteppedId(ids, "colour-blue", 1), "past the last comes the default");
            Assert.AreEqual("colour-blue", GolfCatalog.SteppedId(ids, "colour-automatic", -1));
            Assert.AreEqual("colour-red", GolfCatalog.SteppedId(ids, "", 1), "nothing chosen counts as the default");
            Assert.AreEqual("colour-red", GolfCatalog.SteppedId(ids, "colour-removed", 1), "a missing choice counts as the default");
        }

        [Test]
        public void A_slot_with_only_its_default_keeps_the_choice()
        {
            string[] ids = { "trail-none" };
            Assert.AreEqual("trail-none", GolfCatalog.SteppedId(ids, "", 1));
            Assert.AreEqual("", GolfCatalog.SteppedId(null, "", 1), "a world without a catalog changes nothing");
        }

        // ---- The ball's look --------------------------------------------------------------------

        private Renderer NewBallArt(Material shared)
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.transform.SetParent(root.transform);
            var r = ball.GetComponent<Renderer>();
            r.sharedMaterial = shared;
            return r;
        }

        /// <summary>A property block keeps colours in the project's colour space, so they come back a hair off.</summary>
        private static void AssertSameColour(Color expected, Color actual)
        {
            Assert.That(((Vector4)(expected - actual)).magnitude, Is.LessThan(0.001f), "expected " + expected + ", was " + actual);
        }

        [Test]
        public void Every_ball_shares_one_material_and_shows_its_own_colour_and_pattern()
        {
            var shared = new Material(Shader.Find("Standard"));
            Renderer mine = NewBallArt(shared), theirs = NewBallArt(shared);
            var block = new MaterialPropertyBlock();

            GolfBall.ApplyLook(mine, block, Red, Texture2D.grayTexture);
            GolfBall.ApplyLook(theirs, block, Blue, null);

            Assert.AreSame(shared, mine.sharedMaterial, "no material per player");
            Assert.AreSame(shared, theirs.sharedMaterial, "no material per player");
            var read = new MaterialPropertyBlock();
            mine.GetPropertyBlock(read);
            AssertSameColour(Red, read.GetColor("_Color"));
            Assert.AreSame(Texture2D.grayTexture, read.GetTexture("_MainTex"), "the pattern's mask");
            theirs.GetPropertyBlock(read);
            AssertSameColour(Blue, read.GetColor("_Color"));
            Assert.IsFalse(read.HasTexture("_MainTex"), "Plain keeps the material's own art");
            Object.DestroyImmediate(shared);
        }

        [Test]
        public void Changing_back_to_Plain_drops_the_pattern()
        {
            var shared = new Material(Shader.Find("Standard"));
            Renderer ball = NewBallArt(shared);
            var block = new MaterialPropertyBlock();
            GolfBall.ApplyLook(ball, block, Red, Texture2D.grayTexture);

            GolfBall.ApplyLook(ball, block, Red, null);

            var read = new MaterialPropertyBlock();
            ball.GetPropertyBlock(read);
            Assert.IsFalse(read.HasTexture("_MainTex"));
            Object.DestroyImmediate(shared);
        }

        [Test]
        public void A_kit_shows_its_choices_through_the_catalog_or_the_defaults_without_one()
        {
            GolfCatalog catalog = NewCatalog();
            string[] chosen = { "colour-red", "pattern-stripes", "", "" };

            Assert.AreEqual(Red, GolfPlayerKit.ChosenColour(catalog, chosen, 4));
            Assert.AreSame(Texture2D.grayTexture, GolfPlayerKit.ChosenPattern(catalog, chosen));
            Assert.AreEqual(GolfCatalog.AutomaticColour(4), GolfPlayerKit.ChosenColour(null, chosen, 4), "a world with no catalog yet");
            Assert.IsNull(GolfPlayerKit.ChosenPattern(null, chosen));
        }

        // ---- Trails and putter heads ------------------------------------------------------------

        /// <summary>The test catalog with one trail and one putter head besides the defaults.</summary>
        private GolfCatalog CatalogWithTrailAndHead(out GameObject trail, out GameObject head)
        {
            GolfCatalog catalog = NewCatalog();
            trail = new GameObject("Streak");
            trail.transform.SetParent(root.transform);
            head = new GameObject("Mallet");
            head.transform.SetParent(root.transform);
            catalog.trailIds = new[] { GolfCatalog.DefaultTrailId, "trail-streak" };
            catalog.trailNames = new[] { "No trail", "Streak" };
            catalog.trailArt = new[] { null, trail };
            catalog.headIds = new[] { GolfCatalog.DefaultHeadId, "head-mallet" };
            catalog.headNames = new[] { "Standard", "Mallet" };
            catalog.headArt = new[] { null, head };
            return catalog;
        }

        [Test]
        public void A_chosen_trail_is_its_art_and_No_trail_or_a_missing_trail_draws_none()
        {
            GolfCatalog catalog = CatalogWithTrailAndHead(out GameObject trail, out _);
            Assert.AreSame(trail, GolfPlayerKit.ChosenTrail(catalog, new[] { "", "", "trail-streak", "" }, true));
            Assert.IsNull(GolfPlayerKit.ChosenTrail(catalog, new[] { "", "", GolfCatalog.DefaultTrailId, "" }, true), "No trail");
            Assert.IsNull(GolfPlayerKit.ChosenTrail(catalog, new[] { "", "", "", "" }, true), "nothing chosen");
            Assert.IsNull(GolfPlayerKit.ChosenTrail(catalog, new[] { "", "", "trail-removed", "" }, true), "no longer in the catalog");
            Assert.IsNull(GolfPlayerKit.ChosenTrail(null, new[] { "", "", "trail-streak", "" }, true), "a world with no catalog");
        }

        [Test]
        public void A_world_with_the_trail_slot_off_draws_no_trail_and_keeps_the_choice_saved()
        {
            GolfCatalog catalog = CatalogWithTrailAndHead(out _, out _);
            string[] chosen = { "", "", "trail-streak", "" };
            string saved = GolfPlayerKit.EncodeCosmetics(chosen);

            Assert.IsNull(GolfPlayerKit.ChosenTrail(catalog, chosen, false));
            Assert.AreEqual(saved, GolfPlayerKit.NextCosmeticsSave(saved, chosen), "the save is left as it is");
            Assert.AreEqual("trail-streak", GolfPlayerKit.DecodeCosmetics(saved)[GolfCatalog.SlotTrail], "so the trail comes back if the world turns trails on");
        }

        [Test]
        public void A_chosen_putter_head_is_its_art_and_the_standard_or_a_missing_head_is_the_putters_own()
        {
            GolfCatalog catalog = CatalogWithTrailAndHead(out _, out GameObject head);
            Assert.AreSame(head, GolfPlayerKit.ChosenHead(catalog, new[] { "", "", "", "head-mallet" }));
            Assert.IsNull(GolfPlayerKit.ChosenHead(catalog, new[] { "", "", "", GolfCatalog.DefaultHeadId }), "the standard head");
            Assert.IsNull(GolfPlayerKit.ChosenHead(catalog, new[] { "", "", "", "head-removed" }), "no longer in the catalog");
            Assert.IsNull(GolfPlayerKit.ChosenHead(null, new[] { "", "", "", "head-mallet" }), "a world with no catalog");
        }

        [Test]
        public void A_trail_and_putter_head_choice_comes_back_as_it_was_saved()
        {
            string[] chosen = { "colour-red", "", "trail-streak", "head-mallet" };
            string[] back = GolfPlayerKit.DecodeCosmetics(GolfPlayerKit.EncodeCosmetics(chosen));
            Assert.AreEqual("trail-streak", back[GolfCatalog.SlotTrail]);
            Assert.AreEqual("head-mallet", back[GolfCatalog.SlotHead]);
        }

        [Test]
        public void The_scoreboard_shows_a_dot_in_the_players_colour_before_their_name()
        {
            string cell = GolfScoreboard.NameCell("Alex", new Color(1f, 0.5f, 0f));

            StringAssert.StartsWith("<color=#FF8000>•</color>", cell);
            StringAssert.EndsWith("Alex", cell);
        }

        [Test]
        public void A_long_name_is_cut_on_the_scoreboard()
        {
            string cell = GolfScoreboard.NameCell("AVeryLongDisplayName", Color.white);

            StringAssert.EndsWith("AVeryLongDis…", cell);
        }

        [Test]
        public void The_scoreboard_dot_is_written_in_the_colour_as_hex()
        {
            Assert.AreEqual("FF8000", GolfCatalog.Hex(new Color(1f, 0.5f, 0f)));
            Assert.AreEqual("000000", GolfCatalog.Hex(Color.black));
            Assert.AreEqual("FFFFFF", GolfCatalog.Hex(new Color(2f, 1f, 1f)), "kept within a byte");
        }
    }
}
