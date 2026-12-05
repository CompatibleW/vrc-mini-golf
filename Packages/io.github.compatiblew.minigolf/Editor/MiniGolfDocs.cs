using System.Text.RegularExpressions;

namespace Compatible.MiniGolf.Editor
{
    /// <summary>
    /// Where the creator docs are published: the package's Documentation~ folder, as the release
    /// copies it into the public repo (ADR 0004). The components' Help (?) links, package.json's
    /// documentationUrl and the validator's links to the Validator reference all point here.
    /// </summary>
    public static class MiniGolfDocs
    {
        /// <summary>The public repo's copy of the package, on its default branch.</summary>
        public const string PackageUrl = "https://github.com/CompatibleW/vrc-mini-golf/blob/main/Packages/io.github.compatiblew.minigolf/";

        /// <summary>The docs pages' folder; a page's URL is this and its file name.</summary>
        public const string BaseUrl = PackageUrl + "Documentation~/";

        public const string GettingStartedPage = "getting-started.md";
        public const string ValidatorReferencePage = "validator-reference.md";

        /// <summary>The CHANGELOG, as package.json's changelogUrl gives it.</summary>
        public const string ChangelogUrl = PackageUrl + "CHANGELOG.md";

        /// <summary>A docs page's published URL.</summary>
        public static string PageUrl(string page) => BaseUrl + page;

        /// <summary>The entry for one of the validator's stable names in the Validator reference.</summary>
        public static string ValidatorReferenceUrl(string stableName) => PageUrl(ValidatorReferencePage) + "#" + Anchor(stableName);

        /// <summary>
        /// A heading's anchor as GitHub makes it: lower case, punctuation other than hyphens and
        /// underscores dropped, spaces turned into hyphens.
        /// </summary>
        public static string Anchor(string heading)
        {
            string lower = heading.Trim().ToLowerInvariant();
            return Regex.Replace(Regex.Replace(lower, @"[^\w\- ]", ""), " ", "-");
        }
    }
}
