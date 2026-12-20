using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LSOL.Tests.Config
{
    [TestClass]
    public sealed class ShvdnRuntimeCompatibilityTests
    {
        [TestMethod]
        public void GetManagedDependencyProbeDirectories_ClimbsToRepoSdkDirectoryFromBuildOutput()
        {
            var root = CreateTempDirectory();

            try
            {
                var buildOutputDirectory = Path.Combine(root, "bin", "Release", "net48");
                var assemblyLocation = Path.Combine(buildOutputDirectory, "LSOL.dll");
                var expectedSdkDirectory = Path.Combine(root, "scripthookdotnet");

                var directories = ShvdnRuntimeCompatibility.GetManagedDependencyProbeDirectories(buildOutputDirectory, assemblyLocation);

                CollectionAssert.Contains((System.Collections.ICollection)directories, Path.GetFullPath(expectedSdkDirectory));
            }
            finally
            {
                DeleteTempDirectory(root);
            }
        }

        [TestMethod]
        public void GetManagedDependencyProbeDirectories_IncludesScriptsDirectoryForGameRootBaseDirectory()
        {
            var root = CreateTempDirectory();

            try
            {
                var scriptsDirectory = Path.Combine(root, "scripts");
                var assemblyLocation = Path.Combine(scriptsDirectory, "LSOL.dll");

                var directories = ShvdnRuntimeCompatibility.GetManagedDependencyProbeDirectories(root, assemblyLocation);

                CollectionAssert.Contains((System.Collections.ICollection)directories, Path.GetFullPath(scriptsDirectory));
            }
            finally
            {
                DeleteTempDirectory(root);
            }
        }

        [TestMethod]
        public void ValidateScriptEventSurface_AcceptsCurrentShvdn3Signature()
        {
            ShvdnRuntimeCompatibility.ValidateScriptEventSurface();
        }

        [TestMethod]
        public void DetectEnhancedHost_UsesProcessNameBeforeShvdnVersion()
        {
            var shvdn39 = new Version(3, 9, 0, 0);

            Assert.IsFalse(ShvdnRuntimeCompatibility.DetectEnhancedHost("GTA5", shvdn39), "Legacy GTA5.exe with SHVDN 3.9 is not Enhanced.");
            Assert.IsTrue(ShvdnRuntimeCompatibility.DetectEnhancedHost("GTA5_Enhanced", new Version(3, 7, 0, 142)));
            Assert.IsTrue(ShvdnRuntimeCompatibility.DetectEnhancedHost(string.Empty, shvdn39), "Unknown host falls back to the SHVDN version.");
            Assert.IsFalse(ShvdnRuntimeCompatibility.DetectEnhancedHost(null, new Version(3, 7, 0, 142)));
        }

        private static string CreateTempDirectory()
        {
            var directory = Path.Combine(Path.GetTempPath(), "lsol-shvdn-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void DeleteTempDirectory(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return;
            }

            Directory.Delete(directory, true);
        }
    }
}