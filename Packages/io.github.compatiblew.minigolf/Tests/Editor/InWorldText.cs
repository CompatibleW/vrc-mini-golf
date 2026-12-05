using System.Linq;
using NUnit.Framework;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>In-world text never shows the product name (ADR 0007, spec #23).</summary>
    internal static class InWorldText
    {
        // "VRC Mini Golf", the old "Putt-Putt", and the package's own spellings.
        private static readonly string[] ProductNames = { "mini golf", "minigolf", "putt-putt", "puttputt" };

        public static bool HasProductName(string text)
        {
            string lower = (text ?? "").ToLowerInvariant();
            return ProductNames.Any(lower.Contains);
        }

        public static void AssertNoProductName(string text, string where)
        {
            Assert.IsFalse(HasProductName(text), where + " shows the product name: \"" + text + "\"");
        }
    }
}
