using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using GTA.Math;
using LSOL.Config;
using LSOL.Domain;
using LSOL.Systems;
using LSOL.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LSOL.Tests.Systems
{
    [TestClass]
    public sealed class PersistenceSessionTransactionTests
    {
        [TestMethod]
        public void TryLoadAndCommit_WithCorruptSave_PreservesCurrentSessionAndActiveSave()
        {
            var activeSavePath = TestWorkspace.CreateTempFilePath("active.state.xml");

            try
            {
                var directory = Path.GetDirectoryName(activeSavePath);
                var corruptSavePath = Path.Combine(directory, "corrupt.state.xml");
                var originalBytes = new byte[] { 1, 2, 3, 4 };
                File.WriteAllBytes(activeSavePath, originalBytes);
                File.WriteAllText(corruptSavePath, "<LSOLState><Section");

                var industryConfig = CreateIndustryConfig("alpha-depot", "Alpha Depot", "Port");
                industryConfig.Inputs.Add("Ore");
                var targetIndustry = new Industry(industryConfig, new List<ProductionRecipe>(), false, 0.2f);
                targetIndustry.ApplyPersistentState(
                    new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
                    {
                        { "Ore", 1.25f },
                    },
                    1f,
                    1.5f,
                    3f,
                    3f,
                    1f,
                    0,
                    0,
                    0,
                    0,
                    true,
                    false);

                var session = new SessionState
                {
                    ActiveSavePath = activeSavePath,
                    PersistenceEnabled = true,
                    AutosavePending = true,
                    Marker = "current",
                };
                var commitCalled = false;

                IndustryPersistenceLoadPlan loadPlan;
                bool hasRestorableData;
                Exception error;
                var loaded = PersistenceSessionTransaction.TryLoadAndCommit(
                    corruptSavePath,
                    new[] { targetIndustry },
                    null,
                    plan =>
                    {
                        commitCalled = true;
                        session.ResetCount += 1;
                        session.ActiveSavePath = corruptSavePath;
                        session.Marker = "committed";
                        IndustryPersistenceManager.ApplyLoadPlan(plan);
                    },
                    out loadPlan,
                    out hasRestorableData,
                    out error);

                Assert.IsFalse(loaded);
                Assert.IsFalse(commitCalled);
                Assert.IsFalse(hasRestorableData);
                Assert.IsNull(loadPlan);
                Assert.IsInstanceOfType(error, typeof(XmlException));
                Assert.AreEqual(0, session.ResetCount);
                Assert.AreEqual(activeSavePath, session.ActiveSavePath);
                Assert.IsTrue(session.PersistenceEnabled);
                Assert.IsTrue(session.AutosavePending);
                Assert.AreEqual("current", session.Marker);
                CollectionAssert.AreEqual(originalBytes, File.ReadAllBytes(activeSavePath));
                Assert.AreEqual(1.25f, targetIndustry.BufferStorage["Ore"], 0.001f);
                Assert.IsTrue(targetIndustry.IsOwned);
            }
            finally
            {
                DeleteTempDirectory(activeSavePath);
            }
        }

        [TestMethod]
        public void TryCreateNewSave_WhenValidationFails_CleansStagingAndPreservesSession()
        {
            var targetPath = TestWorkspace.CreateTempFilePath("invalid-new-save.state.xml");

            try
            {
                var directory = Path.GetDirectoryName(targetPath);
                var session = new SessionState
                {
                    ActiveSavePath = Path.Combine(directory, "active.state.xml"),
                    PersistenceEnabled = true,
                    AutosavePending = true,
                    Marker = "current",
                };
                var commitCalled = false;

                Exception error;
                var created = PersistenceSessionTransaction.TryCreateNewSave(
                    targetPath,
                    Array.Empty<Industry>(),
                    null,
                    null,
                    null,
                    () =>
                    {
                        commitCalled = true;
                        session.ResetCount += 1;
                        session.ActiveSavePath = targetPath;
                        session.Marker = "committed";
                    },
                    out error);

                Assert.IsFalse(created);
                Assert.IsFalse(commitCalled);
                Assert.IsInstanceOfType(error, typeof(InvalidDataException));
                Assert.AreEqual(0, session.ResetCount);
                Assert.AreEqual("current", session.Marker);
                Assert.IsTrue(session.PersistenceEnabled);
                Assert.IsTrue(session.AutosavePending);
                Assert.IsFalse(File.Exists(targetPath));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.staging-*").Length);
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);
            }
            finally
            {
                DeleteTempDirectory(targetPath);
            }
        }

        [TestMethod]
        public void TryCreateNewSave_WhenTargetExists_DoesNotOverwriteOrCommit()
        {
            var targetPath = TestWorkspace.CreateTempFilePath("existing-target.state.xml");

            try
            {
                var directory = Path.GetDirectoryName(targetPath);
                var originalBytes = new byte[] { 9, 8, 7 };
                File.WriteAllBytes(targetPath, originalBytes);
                var session = new SessionState
                {
                    ActiveSavePath = Path.Combine(directory, "active.state.xml"),
                    PersistenceEnabled = true,
                    AutosavePending = true,
                    Marker = "current",
                };
                var commitCalled = false;

                Exception error;
                var created = PersistenceSessionTransaction.TryCreateNewSave(
                    targetPath,
                    Array.Empty<Industry>(),
                    null,
                    new IndustryPersistenceMetadata
                    {
                        Profit = 100f,
                        StartingBalance = 100f,
                    },
                    null,
                    () =>
                    {
                        commitCalled = true;
                        session.ResetCount += 1;
                        session.Marker = "committed";
                    },
                    out error);

                Assert.IsFalse(created);
                Assert.IsFalse(commitCalled);
                Assert.IsInstanceOfType(error, typeof(IOException));
                Assert.AreEqual(0, session.ResetCount);
                Assert.AreEqual("current", session.Marker);
                CollectionAssert.AreEqual(originalBytes, File.ReadAllBytes(targetPath));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.staging-*").Length);
            }
            finally
            {
                DeleteTempDirectory(targetPath);
            }
        }

        [TestMethod]
        public void TryCreateNewSave_WhenPublishingFails_CleansStagingAndPreservesSession()
        {
            var blockedTargetPath = TestWorkspace.CreateTempFilePath("blocked-target.state.xml");

            try
            {
                var directory = Path.GetDirectoryName(blockedTargetPath);
                Directory.CreateDirectory(blockedTargetPath);
                var session = new SessionState
                {
                    ActiveSavePath = Path.Combine(directory, "active.state.xml"),
                    PersistenceEnabled = true,
                    AutosavePending = true,
                    Marker = "current",
                };
                var commitCalled = false;

                Exception error;
                var created = PersistenceSessionTransaction.TryCreateNewSave(
                    blockedTargetPath,
                    new[] { CreateIndustry("alpha-depot", "Port") },
                    null,
                    new IndustryPersistenceMetadata
                    {
                        Profit = 12345f,
                        StartingBalance = 5000f,
                    },
                    null,
                    () =>
                    {
                        commitCalled = true;
                        session.ResetCount += 1;
                        session.ActiveSavePath = blockedTargetPath;
                        session.Marker = "committed";
                    },
                    out error);

                Assert.IsFalse(created);
                Assert.IsFalse(commitCalled);
                Assert.IsNotNull(error);
                Assert.IsTrue(error is IOException || error is UnauthorizedAccessException);
                Assert.AreEqual(0, session.ResetCount);
                Assert.AreEqual("current", session.Marker);
                Assert.IsTrue(session.PersistenceEnabled);
                Assert.IsTrue(session.AutosavePending);
                Assert.IsTrue(Directory.Exists(blockedTargetPath));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.staging-*").Length);
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.bak").Length);
            }
            finally
            {
                DeleteTempDirectory(blockedTargetPath);
            }
        }

        [TestMethod]
        public void TryCreateNewSave_WhenSuccessful_PublishesAndValidatesBeforeCommit()
        {
            var targetPath = TestWorkspace.CreateTempFilePath("new-save-success.state.xml");

            try
            {
                var directory = Path.GetDirectoryName(targetPath);
                var activeSavePath = Path.Combine(directory, "active.state.xml");
                var session = new SessionState
                {
                    ActiveSavePath = activeSavePath,
                    PersistenceEnabled = true,
                    AutosavePending = true,
                    Marker = "current",
                };
                var commitCalled = false;
                var targetExistedDuringCommit = false;
                var targetReadableDuringCommit = false;
                var restoredCountDuringCommit = -1;

                Exception error;
                var created = PersistenceSessionTransaction.TryCreateNewSave(
                    targetPath,
                    new[] { CreateIndustry("alpha-depot", "Port") },
                    null,
                    new IndustryPersistenceMetadata
                    {
                        Profit = 15000f,
                        StartingBalance = 7500f,
                        DifficultySettingsLocked = true,
                    },
                    null,
                    () =>
                    {
                        commitCalled = true;
                        targetExistedDuringCommit = File.Exists(targetPath);
                        var reloaded = IndustryPersistenceManager.LoadWithMetadata(
                            targetPath,
                            new[] { CreateIndustry("alpha-depot", "Port") },
                            null);
                        restoredCountDuringCommit = reloaded != null ? reloaded.RestoredCount : -1;
                        targetReadableDuringCommit = reloaded != null
                            && reloaded.Metadata != null
                            && reloaded.Metadata.Profit > 14999f;
                        session.ResetCount += 1;
                        session.ActiveSavePath = targetPath;
                        session.Marker = "committed";
                    },
                    out error);

                Assert.IsTrue(created);
                Assert.IsNull(error);
                Assert.IsTrue(commitCalled);
                Assert.IsTrue(targetExistedDuringCommit);
                Assert.IsTrue(targetReadableDuringCommit);
                Assert.AreEqual(1, restoredCountDuringCommit);
                Assert.AreEqual(1, session.ResetCount);
                Assert.AreEqual(targetPath, session.ActiveSavePath);
                Assert.AreEqual("committed", session.Marker);
                Assert.IsTrue(File.Exists(targetPath));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.staging-*").Length);
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.bak").Length);
            }
            finally
            {
                DeleteTempDirectory(targetPath);
            }
        }

        private sealed class SessionState
        {
            public string ActiveSavePath { get; set; }

            public bool PersistenceEnabled { get; set; }

            public bool AutosavePending { get; set; }

            public int ResetCount { get; set; }

            public string Marker { get; set; }
        }

        private static Industry CreateIndustry(string id, string districtName)
        {
            return new Industry(CreateIndustryConfig(id, id, districtName), new List<ProductionRecipe>(), false, 0.2f);
        }

        private static IndustryConfig CreateIndustryConfig(string id, string name, string districtName)
        {
            return new IndustryConfig
            {
                Id = id,
                LegacyKey = id,
                Name = name,
                DistrictName = districtName,
                LocationKind = ExternalLocationKind.Industry,
                SiteRole = SiteRole.Depot,
                OwnershipTier = SiteOwnershipTier.Local,
                Position = Vector3.Zero,
                Inputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                OptionalInputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                Outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                ProductionRate = 1f,
                InputCapacityTons = 1f,
                OutputCapacityTons = 1f,
                IndustryOwnerCut = 0.5f,
            };
        }

        private static void DeleteTempDirectory(string filePath)
        {
            var directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
