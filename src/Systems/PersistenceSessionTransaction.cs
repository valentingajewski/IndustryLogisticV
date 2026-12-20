using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using LSOL.Domain;

namespace LSOL.Systems
{
    internal static class PersistenceSessionTransaction
    {
        public static bool TryLoadAndCommit(
            string filePath,
            IEnumerable<Industry> targetIndustries,
            TerritoryManager targetTerritoryManager,
            Action<IndustryPersistenceLoadPlan> commit,
            out IndustryPersistenceLoadPlan loadPlan,
            out bool hasRestorableData,
            out Exception error)
        {
            loadPlan = null;
            hasRestorableData = false;
            error = null;

            IndustryPersistenceLoadPlan parsedPlan;
            try
            {
                parsedPlan = IndustryPersistenceManager.ReadWithMetadata(filePath, targetIndustries, targetTerritoryManager);
            }
            catch (Exception ex) when (IsPersistenceReadFailure(ex))
            {
                error = ex;
                return false;
            }

            loadPlan = parsedPlan;
            if (parsedPlan == null || !parsedPlan.HasRestorableState)
            {
                return false;
            }

            hasRestorableData = true;
            if (commit != null)
            {
                commit(parsedPlan);
            }

            return true;
        }

        public static bool TryCreateNewSave(
            string filePath,
            IEnumerable<Industry> industries,
            TerritoryManager validationTerritoryManager,
            IndustryPersistenceMetadata metadata,
            TerritoryPersistenceSnapshot territorySnapshot,
            Action commitSession,
            out Exception error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(filePath) || industries == null)
            {
                error = new ArgumentException("A new save requires a valid file path and industry list.", nameof(filePath));
                return false;
            }

            string stagingPath = null;
            try
            {
                if (TargetSaveExists(filePath))
                {
                    throw new IOException("The target save file already exists: " + filePath);
                }

                var directoryPath = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrWhiteSpace(directoryPath) && !Directory.Exists(directoryPath))
                {
                    Directory.CreateDirectory(directoryPath);
                }

                stagingPath = BuildStagingPath(filePath);
                IndustryPersistenceManager.Save(stagingPath, industries, metadata, territorySnapshot);

                var validationPlan = IndustryPersistenceManager.ReadWithMetadata(stagingPath, industries, validationTerritoryManager);
                if (validationPlan == null
                    || validationPlan.Result == null
                    || validationPlan.Result.Metadata == null
                    || !validationPlan.HasRestorableState
                    || validationPlan.RestoredCount != CountPersistableIndustries(industries))
                {
                    throw new InvalidDataException("The staged save could not be validated.");
                }

                File.Move(stagingPath, filePath);
                stagingPath = null;
            }
            catch (Exception ex) when (IsPersistenceWriteFailure(ex))
            {
                error = ex;
                return false;
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(stagingPath))
                {
                    TryDeleteStagingFiles(stagingPath);
                }
            }

            if (commitSession != null)
            {
                commitSession();
            }

            return true;
        }

        private static bool TargetSaveExists(string filePath)
        {
            if (File.Exists(filePath))
            {
                return true;
            }

            return filePath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                && File.Exists(Path.ChangeExtension(filePath, ".ini"));
        }

        private static string BuildStagingPath(string filePath)
        {
            var directoryPath = Path.GetDirectoryName(filePath);
            var stagingFileName = Path.GetFileName(filePath)
                + ".staging-"
                + Guid.NewGuid().ToString("N")
                + ".xml";
            return string.IsNullOrWhiteSpace(directoryPath)
                ? stagingFileName
                : Path.Combine(directoryPath, stagingFileName);
        }

        private static int CountPersistableIndustries(IEnumerable<Industry> industries)
        {
            var count = 0;
            if (industries == null)
            {
                return count;
            }

            foreach (var industry in industries)
            {
                if (industry != null && !string.IsNullOrWhiteSpace(industry.Id))
                {
                    count += 1;
                }
            }

            return count;
        }

        private static void TryDeleteStagingFiles(string stagingPath)
        {
            TryDeleteFile(stagingPath);
            TryDeleteFile(stagingPath + ".tmp");
            TryDeleteFile(stagingPath + ".bak");
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // Best-effort cleanup: the original persistence failure is reported instead.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort cleanup: the original persistence failure is reported instead.
            }
        }

        private static bool IsPersistenceReadFailure(Exception ex)
        {
            return ex is IOException
                || ex is UnauthorizedAccessException
                || ex is ArgumentException
                || ex is InvalidDataException
                || ex is NotSupportedException
                || ex is XmlException;
        }

        private static bool IsPersistenceWriteFailure(Exception ex)
        {
            return ex is IOException
                || ex is UnauthorizedAccessException
                || ex is ArgumentException
                || ex is InvalidDataException
                || ex is InvalidOperationException
                || ex is NotSupportedException
                || ex is XmlException;
        }
    }
}
