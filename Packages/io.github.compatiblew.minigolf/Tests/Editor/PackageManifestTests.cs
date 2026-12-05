using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// package.json as the VCC listing and creators' projects read it: the release pipeline
    /// publishes it as is.
    /// </summary>
    public class PackageManifestTests
    {
        private const string ManifestPath = "Packages/io.github.compatiblew.minigolf/package.json";

        private static string ManifestText() { return File.ReadAllText(Path.GetFullPath(ManifestPath)); }

        private static PackageInfo Package() { return PackageInfo.FindForAssetPath(ManifestPath); }

        /// <summary>The range package.json asks of a vpmDependency, e.g. "3.10.x".</summary>
        private static string VpmDependency(string name)
        {
            Match vpm = Regex.Match(ManifestText(), "\"vpmDependencies\"\\s*:\\s*\\{([^}]*)\\}");
            Assert.IsTrue(vpm.Success, "package.json has no vpmDependencies.");
            Match dep = Regex.Match(vpm.Groups[1].Value, "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"([^\"]*)\"");
            Assert.IsTrue(dep.Success, "vpmDependencies has no " + name + ".");
            return dep.Groups[1].Value;
        }

        [Test]
        public void The_worlds_SDK_is_pinned_to_one_breaking_number_from_3_7_up()
        {
            // VRChat versions are Branding.Breaking.Bumps: 3.10.x takes every 3.10 bump and
            // no 3.11, which may break us. PlayerObjects (ADR-0002) need 3.7 or later.
            string range = VpmDependency("com.vrchat.worlds");
            Match pin = Regex.Match(range, @"^3\.(\d+)\.x$");
            Assert.IsTrue(pin.Success, "com.vrchat.worlds is \"" + range + "\"; pin it like \"3.10.x\".");
            Assert.GreaterOrEqual(int.Parse(pin.Groups[1].Value), 7);
        }

        [Test]
        public void The_worlds_SDK_this_project_tests_against_is_inside_the_pin()
        {
            string range = VpmDependency("com.vrchat.worlds");
            PackageInfo sdk = PackageInfo.FindForAssetPath("Packages/com.vrchat.worlds/package.json");
            Assert.IsNotNull(sdk, "The worlds SDK isn't in this project.");
            string pinned = range.Substring(0, range.Length - 1);   // "3.10.x" -> "3.10."
            StringAssert.StartsWith(pinned, sdk.version,
                "The tests run against SDK " + sdk.version + ", outside the pin " + range + ".");
        }

        [Test]
        public void The_version_is_SemVer()
        {
            // SemVer 2.0.0 (semver.org), as .github/scripts/release-gate.mjs checks it.
            const string identifier = @"(0|[1-9]\d*|\d*[a-zA-Z-][0-9a-zA-Z-]*)";
            StringAssert.IsMatch(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-" + identifier + @"(\." + identifier + @")*)?$", Package().version);
        }

        [Test]
        public void The_listing_has_the_name_author_and_licence_it_needs()
        {
            PackageInfo package = Package();
            Assert.AreEqual("io.github.compatiblew.minigolf", package.name);
            Assert.AreEqual("VRC Mini Golf", package.displayName);
            // The VCC listing build crashes on a package.json without an author name.
            Assert.IsFalse(string.IsNullOrEmpty(package.author.name), "package.json needs author.name.");
            StringAssert.IsMatch("\"license\"\\s*:\\s*\"MIT\"", ManifestText());
        }

        [Test]
        public void The_docs_and_changelog_links_open_the_published_pages()
        {
            // The release copies this folder into the public repo (ADR 0004), so the links open
            // the files that ship in the package.
            // Read from the file: Unity's PackageInfo left changelogUrl empty in one run here.
            const string docs = "https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/Documentation~/getting-started.md";
            StringAssert.Contains("\"documentationUrl\": \"" + docs + "\"", ManifestText());
            StringAssert.Contains("\"changelogUrl\": \"https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/CHANGELOG.md\"",
                ManifestText());
            Assert.AreEqual(docs, Compatible.MiniGolf.Editor.MiniGolfInstaller.GettingStartedUrl(),
                "Add to Scene's \"Add and open Getting started\" opens the docs.");
        }

        [Test]
        public void The_description_is_one_line()
        {
            // A line break distorts the listing's landing page.
            StringAssert.DoesNotContain("\n", Package().description);
        }
    }
}
