using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Compatible.MiniGolf.Editor;
using NUnit.Framework;
using UnityEngine;
using Names = Compatible.MiniGolf.Editor.MiniGolfValidator.Names;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// The creator docs ship in the package's Documentation~ folder and match the code they
    /// describe: every validator stable name has its entry in the Validator reference, every
    /// field a creator sets has a tooltip, and every component's Help (?) link opens a page
    /// (and a section) that exists.
    /// </summary>
    public class CreatorDocsTests
    {
        private const string DocsFolder = MiniGolfSetup.PackageRoot + "/Documentation~";

        private static string Page(string fileName)
        {
            string path = Path.GetFullPath(DocsFolder + "/" + fileName);
            Assert.IsTrue(File.Exists(path), "The docs have no page " + fileName + ".");
            return File.ReadAllText(path);
        }

        /// <summary>The anchors of a page's headings, as GitHub makes them ("Moving pieces" -> "moving-pieces").</summary>
        private static HashSet<string> Anchors(string markdown)
        {
            var anchors = new HashSet<string>();
            foreach (Match heading in Regex.Matches(markdown, @"^#{1,6}\s+(.+?)\s*$", RegexOptions.Multiline))
                anchors.Add(MiniGolfDocs.Anchor(heading.Groups[1].Value));
            return anchors;
        }

        /// <summary>The stable names the Validator reference has entries for: its level-3 headings.</summary>
        private static List<string> ReferenceEntries()
        {
            return Regex.Matches(Page(MiniGolfDocs.ValidatorReferencePage), @"^###\s+`?([^`\r\n]+?)`?\s*$", RegexOptions.Multiline)
                .Cast<Match>().Select(m => m.Groups[1].Value).ToList();
        }

        [Test]
        public void Every_validator_stable_name_has_an_entry_in_the_Validator_reference()
        {
            List<string> entries = ReferenceEntries();
            List<string> missing = Names.All.Where(n => !entries.Contains(n)).ToList();
            Assert.IsEmpty(missing, "Add an entry (### name) to " + MiniGolfDocs.ValidatorReferencePage + " for: " + string.Join(", ", missing));
        }

        [Test]
        public void The_Validator_reference_has_no_entry_for_a_name_the_validator_never_uses()
        {
            List<string> unknown = ReferenceEntries().Where(e => !Names.All.Contains(e)).ToList();
            Assert.IsEmpty(unknown, "These entries name no validator issue: " + string.Join(", ", unknown));
            CollectionAssert.AllItemsAreUnique(ReferenceEntries());
        }

        [Test]
        public void An_issue_links_to_its_own_entry_in_the_Validator_reference()
        {
            string url = MiniGolfDocs.ValidatorReferenceUrl(Names.ColliderWithoutSurface);
            Assert.AreEqual(MiniGolfDocs.BaseUrl + "validator-reference.md#collider-without-surface", url);
            CollectionAssert.Contains(Anchors(Page(MiniGolfDocs.ValidatorReferencePage)), "collider-without-surface");
        }

        [Test]
        public void The_docs_have_their_eight_pages()
        {
            foreach (string page in new[]
                     {
                         "getting-started.md", "building-holes.md", "course-settings.md", "catalog-and-cosmetics.md",
                         "replacing-art.md", "performance-budget.md", "validator-reference.md", "updating.md",
                     })
                Assert.IsNotEmpty(Page(page).Trim(), page + " is empty.");
        }

        [Test]
        public void Links_between_the_pages_open_a_page_and_section_that_exist()
        {
            var broken = new List<string>();
            foreach (string file in Directory.GetFiles(Path.GetFullPath(DocsFolder), "*.md"))
            {
                string page = Path.GetFileName(file);
                string text = File.ReadAllText(file);
                // Links to another page here ("building-holes.md#moving-pieces") or within this one ("#rules").
                foreach (Match link in Regex.Matches(text, @"\]\((?!https?:)(?!\.\./)([\w\-]*\.md)?(?:#([\w\-]+))?\)"))
                {
                    string target = link.Groups[1].Success && link.Groups[1].Value.Length > 0 ? link.Groups[1].Value : page;
                    string targetPath = Path.Combine(Path.GetFullPath(DocsFolder), target);
                    if (!File.Exists(targetPath)) { broken.Add(page + " -> " + target); continue; }
                    if (link.Groups[2].Success && !Anchors(File.ReadAllText(targetPath)).Contains(link.Groups[2].Value))
                        broken.Add(page + " -> " + target + "#" + link.Groups[2].Value);
                }
            }
            Assert.IsEmpty(broken, "Broken links: " + string.Join(", ", broken));
        }

        /// <summary>The package's components: every behaviour in its runtime assembly.</summary>
        private static IEnumerable<Type> Components()
        {
            return typeof(GolfManager).Assembly.GetTypes()
                .Where(t => typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract)
                .OrderBy(t => t.Name);
        }

        [Test]
        public void Every_field_a_creator_sets_has_a_tooltip()
        {
            var missing = new List<string>();
            foreach (Type component in Components())
                foreach (FieldInfo field in component.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    // What the inspector shows: Unity serializes it, and it isn't hidden.
                    bool serialized = field.IsPublic ? !field.IsNotSerialized : field.IsDefined(typeof(SerializeField), false);
                    if (!serialized || field.IsDefined(typeof(HideInInspector), false)) continue;
                    TooltipAttribute tooltip = field.GetCustomAttribute<TooltipAttribute>();
                    if (tooltip == null || string.IsNullOrWhiteSpace(tooltip.tooltip)) missing.Add(component.Name + "." + field.Name);
                }
            Assert.IsEmpty(missing, "Give these fields a [Tooltip] in glossary terms: " + string.Join(", ", missing));
        }

        [Test]
        public void Every_component_has_a_Help_link_to_its_docs_page()
        {
            Assert.IsNotEmpty(Components().ToList());
            foreach (Type component in Components())
            {
                HelpURLAttribute help = component.GetCustomAttribute<HelpURLAttribute>();
                Assert.IsNotNull(help, component.Name + " has no [HelpURL].");
                StringAssert.StartsWith(MiniGolfDocs.BaseUrl, help.URL, component.Name + "'s Help link isn't in the published docs.");
                string[] parts = help.URL.Substring(MiniGolfDocs.BaseUrl.Length).Split('#');
                string page = Page(parts[0]);
                if (parts.Length > 1)
                    CollectionAssert.Contains(Anchors(page), parts[1], component.Name + "'s Help link points at a section " + parts[0] + " doesn't have.");
            }
        }

        [Test]
        public void Headings_become_GitHub_anchors()
        {
            Assert.AreEqual("moving-pieces", MiniGolfDocs.Anchor("Moving pieces"));
            Assert.AreEqual("layout-version-below-1", MiniGolfDocs.Anchor("`layout-version-below-1`"));
            Assert.AreEqual("sounds-and-the-sound-set", MiniGolfDocs.Anchor("Sounds and the Sound Set"));
            Assert.AreEqual("replay-distance-and-other-players-balls", MiniGolfDocs.Anchor("Replay distance and other players' balls"));
        }
    }
}
