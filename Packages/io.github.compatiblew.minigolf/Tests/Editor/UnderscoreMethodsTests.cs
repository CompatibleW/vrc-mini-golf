using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UdonSharp;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// ADR-0003: any client can call another player's public, parameterless Udon methods
    /// as network events unless the name starts with an underscore. So every such method
    /// on our behaviours must start with one, unless it is a Udon event override, or is
    /// listed below as a read-only query or as changing no one's game.
    /// </summary>
    public class UnderscoreMethodsTests
    {
        /// <summary>Network-callable methods that are safe to call on anyone's copy, and why.</summary>
        private static readonly Dictionary<string, string> Allowed = new Dictionary<string, string>
        {
            { "GolfScoreboard.Refresh", "only redraws the board from the kits; changes no one's game" },
        };

        /// <summary>
        /// Read-only queries: they return a value and change nothing. Listed by name rather than
        /// trusted by prefix, so a new Get/Is/Has method that changes the game still fails.
        /// </summary>
        private static readonly HashSet<string> Queries = new HashSet<string>
        {
            "GolfBall.IsAtRest", "GolfBall.IsSunk", "GolfBall.IsMovingNow", "GolfBall.GetCentre", "GolfBall.GetHole", "GolfBall.WasPushed", "GolfBall.PlaysOutHere", "GolfBall.IsTrailDrawing",
            "GolfCourse.GetHoleCount", "GolfCourse.GetTotalPar", "GolfHole.IsFlagHidden",
            "GolfManager.GetLocalKit", "GolfManager.GetPressingHand", "GolfManager.ShowsOtherTrails",
            "GolfPlayerKit.GetOwnerName", "GolfPlayerKit.IsOwnerLocal", "GolfPlayerKit.GetCourse",
            "GolfPlayerKit.IsRoundActive", "GolfPlayerKit.IsHoleFinished", "GolfPlayerKit.GetHoleIndex",
            "GolfPlayerKit.GetStrokesThisHole", "GolfPlayerKit.GetCurrentHole", "GolfPlayerKit.GetHolesPlayed",
            "GolfPlayerKit.GetToPar", "GolfPlayerKit.GetTotal", "GolfPlayerKit.GetSettings",
            "GolfPlayerKit.GetEasierPutting", "GolfPlayerKit.UsesEasierPutting",
            "GolfPlayerKit.GetBallColour", "GolfPlayerKit.GetBallPattern", "GolfPlayerKit.GetHeadArt",
            "GolfPlayerKit.GetSoundSet", "GolfPlayerKit.GetSoundFalloff",
            "GolfPlayerKit.GetFitSecondsLeft", "GolfPlayerKit.GetFitResult", "GolfPlayerKit.GetFitPerEyeHeight",
            "GolfPutter.GetLength", "GolfPutter.GetHeadScale", "GolfPutter.IsHeld", "GolfPutter.CurrentInput", "GolfPutter.GetHand", "GolfPutter.GetFitGripFromTop",
        };

        [Test]
        public void Every_network_callable_method_starts_with_an_underscore()
        {
            List<string> offenders = new List<string>();
            foreach (System.Type type in typeof(GolfPlayerKit).Assembly.GetTypes())
            {
                if (!typeof(UdonSharpBehaviour).IsAssignableFrom(type)) continue;
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    if (!IsNetworkCallable(method)) continue;
                    if (method.Name.StartsWith("_")) continue;
                    if (Allowed.ContainsKey(type.Name + "." + method.Name)) continue;
                    if (method.ReturnType != typeof(void) && Queries.Contains(type.Name + "." + method.Name)) continue;
                    offenders.Add(type.Name + "." + method.Name);
                }
            }
            Assert.IsEmpty(offenders,
                "These public methods can be called on another player's copy over the network. " +
                "Prefix them with an underscore (ADR-0003), or add them to Allowed with a reason " +
                "(or to Queries, if they only return a value and change nothing): " +
                string.Join(", ", offenders));
        }

        /// <summary>Public, parameterless, and not an override of a Udon event.</summary>
        private static bool IsNetworkCallable(MethodInfo method)
        {
            if (method.IsSpecialName) return false;
            if (method.GetParameters().Length != 0) return false;
            if (method.GetBaseDefinition().DeclaringType != method.DeclaringType) return false;
            return true;
        }

        [Test]
        public void Every_allowed_method_still_exists()
        {
            string[] names = typeof(GolfPlayerKit).Assembly.GetTypes()
                .Where(t => typeof(UdonSharpBehaviour).IsAssignableFrom(t))
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Select(m => t.Name + "." + m.Name))
                .ToArray();
            foreach (string allowed in Allowed.Keys) CollectionAssert.Contains(names, allowed);
            foreach (string query in Queries) CollectionAssert.Contains(names, query);
        }
    }
}
