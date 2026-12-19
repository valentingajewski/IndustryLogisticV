using System;
using System.IO;
using LSOL.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LSOL.Tests.Systems
{
    [TestClass]
    public sealed class SideJobBlipRuntimeCompatibilityTests
    {
        private static readonly string[] SideJobFiles =
        {
            "src/Systems/BusSideJobSystem.cs",
            "src/Systems/GarbageSideJobSystem.cs",
            "src/Systems/FoodDeliverySideJobSystem.cs",
            "src/Systems/TowingSideJobSystem.cs",
        };

        [TestMethod]
        public void SideJobSystems_CreateBlipsOnlyThroughGuardedFactory()
        {
            var repoRoot = TestWorkspace.GetRepoRoot();

            foreach (var relativePath in SideJobFiles)
            {
                var source = File.ReadAllText(Path.Combine(repoRoot, relativePath));
                Assert.IsFalse(
                    source.Contains("World.CreateBlip"),
                    relativePath + " must not call World.CreateBlip directly; use BlipLifecycleManager.TryCreateBlip.");
                Assert.IsTrue(
                    source.Contains("BlipLifecycleManager.TryCreateBlip"),
                    relativePath + " must create side-job blips through BlipLifecycleManager.TryCreateBlip.");
            }
        }

        [TestMethod]
        public void BlipLifecycleManager_TryCreateBlip_GuardsNativeBlipCreation()
        {
            var repoRoot = TestWorkspace.GetRepoRoot();
            var source = File.ReadAllText(Path.Combine(repoRoot, "src", "Systems", "BlipLifecycleManager.cs"));
            const string declaration = "internal static Blip TryCreateBlip(Vector3 position)";

            var declarationIndex = source.IndexOf(declaration, StringComparison.Ordinal);
            Assert.IsTrue(declarationIndex >= 0, "BlipLifecycleManager.TryCreateBlip(Vector3) is missing.");

            var guardIndex = source.IndexOf(
                "ShvdnRuntimeCompatibility.IsEnhancedRuntime",
                declarationIndex,
                StringComparison.Ordinal);
            var nativeCallIndex = source.IndexOf("World.CreateBlip(", declarationIndex, StringComparison.Ordinal);

            Assert.IsTrue(guardIndex > declarationIndex, "TryCreateBlip must check ShvdnRuntimeCompatibility.IsEnhancedRuntime.");
            Assert.IsTrue(nativeCallIndex > guardIndex, "TryCreateBlip must guard World.CreateBlip with the Enhanced runtime check.");
            Assert.AreEqual(
                1,
                CountOccurrences(source, "World.CreateBlip("),
                "BlipLifecycleManager must keep World.CreateBlip inside the guarded TryCreateBlip factory only.");
        }

        private static int CountOccurrences(string source, string value)
        {
            var count = 0;
            var index = 0;
            while ((index = source.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
            {
                count++;
                index += value.Length;
            }

            return count;
        }
    }
}
