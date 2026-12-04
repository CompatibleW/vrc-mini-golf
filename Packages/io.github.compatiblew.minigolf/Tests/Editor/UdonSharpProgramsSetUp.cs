using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UdonSharp;
using UdonSharp.Compiler;

namespace Compatible.MiniGolf.Tests
{
    /// <summary>
    /// Compiles every U# program before any test runs, so tests never serialize a behaviour
    /// through an out-of-date program.
    /// </summary>
    /// <remarks>
    /// UdonSharp copies a behaviour's fields into its UdonBehaviour by the field list stored
    /// in the program asset (Runtime/Programs/*.asset), and caches that list for the rest of
    /// the editor session the first time it serializes the behaviour. A field the stored
    /// program doesn't have fails with "Field for System.Boolean does not exist". Unity
    /// doesn't bring those assets up to date before tests on its own: UdonSharp only
    /// recompiles when its source-hash cache in Library says a script changed (not when git
    /// swapped the program assets underneath it), and even then it compiles on a background
    /// task that lands whenever an editor update happens to pick it up, often mid-run.
    /// </remarks>
    [SetUpFixture]
    public class UdonSharpProgramsSetUp
    {
        [OneTimeSetUp]
        public void CompileAllUdonSharpPrograms()
        {
            // Compiles every program whatever the hash cache says, and applies the results
            // before returning.
            UdonSharpCompilerV1.CompileSync();

            List<string> problems = new List<string>();
            foreach (UdonSharpProgramAsset program in UdonSharpProgramAsset.GetAllUdonSharpPrograms())
            {
                Type behaviour = program.GetClass();
                if (behaviour == null) continue;
                foreach (FieldInfo field in SerializedFields(behaviour))
                {
                    if (program.fieldDefinitions == null || !program.fieldDefinitions.ContainsKey(field.Name))
                        problems.Add($"{program.name} has no field '{field.Name}' of {behaviour.Name}");
                }
            }

            if (problems.Count > 0)
                Assert.Fail("U# programs are out of date after compiling them (check the log for U# compile errors):\n"
                            + string.Join("\n", problems));
        }

        // The fields UdonSharp copies into the UdonBehaviour in edit mode: its internal
        // FieldSymbol.IsFieldSerialized, less [OdinSerialize], which the game doesn't use.
        private static IEnumerable<FieldInfo> SerializedFields(Type behaviour)
        {
            const BindingFlags declaredInstanceFields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            for (Type t = behaviour; t != null && t != typeof(UdonSharpBehaviour); t = t.BaseType)
            {
                foreach (FieldInfo field in t.GetFields(declaredInstanceFields))
                {
                    if (field.IsInitOnly) continue;
                    // [NonSerialized] counts too, as in UdonSharp: those fields still get a heap slot.
                    if (field.IsPublic
                        || field.IsDefined(typeof(NonSerializedAttribute), false)
                        || field.IsDefined(typeof(UnityEngine.SerializeField), false)
                        || field.IsDefined(typeof(UnityEngine.SerializeReference), false))
                        yield return field;
                }
            }
        }
    }
}
