// <copyright file="CasperServerStoreResolver.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Microsoft.Psi.Data;

    /// <summary>
    /// Resolves the Casper PreTest folder that contains the Server store for GazeHits
    /// (Decision B: explicit PreTest wins; else prefer PreTest.081; else sole Server; else fail).
    /// </summary>
    public static class CasperServerStoreResolver
    {
        /// <summary>Psi store name for the Casper Server partition.</summary>
        public const string ServerStoreName = "Server";

        /// <summary>Develop-default PreTest session name when multiple Server partitions exist.</summary>
        public const string PreferredPreTestSession = "PreTest.081";

        /// <summary>
        /// One Server partition candidate from a Casper Dataset session.
        /// </summary>
        public sealed class ServerPartitionCandidate
        {
            /// <summary>Gets or sets the Dataset session name (e.g. PreTest.081).</summary>
            public string SessionName { get; set; }

            /// <summary>Gets or sets the partition StorePath (relative or absolute).</summary>
            public string StorePath { get; set; }
        }

        /// <summary>
        /// Resolves the PreTest folder containing <c>Server.*</c> from Dataset partition candidates.
        /// </summary>
        /// <param name="datasetDirectory">Directory containing the Casper <c>.pds</c> (base for relative StorePath).</param>
        /// <param name="serverPartitions">Server partitions with session names.</param>
        /// <param name="explicitPreTest">Optional <c>-PreTest</c> / session override (folder or session name, or full path).</param>
        /// <param name="directoryExists">Optional existence check (defaults to <see cref="Directory.Exists(string)"/>).</param>
        /// <returns>Absolute path to the PreTest folder that contains <c>Server.*</c>.</returns>
        /// <exception cref="InvalidOperationException">Ambiguous or missing selection; message includes the attempted path when known.</exception>
        public static string ResolvePreTestFolder(
            string datasetDirectory,
            IReadOnlyList<ServerPartitionCandidate> serverPartitions,
            string explicitPreTest = null,
            Func<string, bool> directoryExists = null)
        {
            if (string.IsNullOrWhiteSpace(datasetDirectory))
            {
                throw new ArgumentException("Dataset directory is required.", nameof(datasetDirectory));
            }

            directoryExists = directoryExists ?? Directory.Exists;
            string datasetDir = Path.GetFullPath(datasetDirectory);

            List<ResolvedServer> resolved = (serverPartitions ?? Array.Empty<ServerPartitionCandidate>())
                .Where(p => p != null && !string.IsNullOrWhiteSpace(p.StorePath))
                .Select(p => ResolveCandidate(datasetDir, p))
                .ToList();

            if (!string.IsNullOrWhiteSpace(explicitPreTest))
            {
                return ResolveExplicit(datasetDir, resolved, explicitPreTest.Trim(), directoryExists);
            }

            if (resolved.Count == 0)
            {
                throw new InvalidOperationException(
                    "No Server partition found in the Casper Dataset. Pass -PreTest <PreTest.NNN> or fix StorePath for StoreName Server.");
            }

            ResolvedServer preferred = resolved.FirstOrDefault(r =>
                SessionOrFolderMatches(r, PreferredPreTestSession));
            if (preferred != null)
            {
                return RequireExistingPreTestFolder(preferred.PreTestFolder, directoryExists, preferred.SessionName);
            }

            if (resolved.Count == 1)
            {
                return RequireExistingPreTestFolder(resolved[0].PreTestFolder, directoryExists, resolved[0].SessionName);
            }

            string available = string.Join(
                ", ",
                resolved.Select(r => r.SessionName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n));
            throw new InvalidOperationException(
                "Multiple Server partitions found (" + available + "). Pass -PreTest <session> to choose one "
                + "(develop default " + PreferredPreTestSession + " was not present).");
        }

        /// <summary>
        /// Picks which Dataset session name to open (Decision B on session names).
        /// </summary>
        /// <param name="sessionNames">Session names from the Casper <c>.pds</c>.</param>
        /// <param name="explicitPreTest">Optional <c>-PreTest</c> / session override.</param>
        /// <returns>The session name to keep in the combined Dataset.</returns>
        public static string ResolveSessionName(
            IEnumerable<string> sessionNames,
            string explicitPreTest = null)
        {
            List<string> names = (sessionNames ?? Array.Empty<string>())
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!string.IsNullOrWhiteSpace(explicitPreTest))
            {
                string key = explicitPreTest.Trim();
                string match = names.FirstOrDefault(n =>
                    string.Equals(n, key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileName(n.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), key, StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    string available = names.Count == 0
                        ? "(none)"
                        : string.Join(", ", names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
                    throw new InvalidOperationException(
                        "Casper session not found for -PreTest '" + key + "'. Available sessions: " + available
                        + ". No fallback to " + PreferredPreTestSession + ".");
                }

                return match;
            }

            if (names.Count == 0)
            {
                throw new InvalidOperationException(
                    "Casper dataset has no sessions. Pass -PreTest <PreTest.NNN> or fix the .pds.");
            }

            string preferred = names.FirstOrDefault(n =>
                string.Equals(n, PreferredPreTestSession, StringComparison.OrdinalIgnoreCase));
            if (preferred != null)
            {
                return preferred;
            }

            if (names.Count == 1)
            {
                return names[0];
            }

            throw new InvalidOperationException(
                "Multiple Casper sessions found (" + string.Join(", ", names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                + "). Pass -PreTest <session> to choose one (develop default "
                + PreferredPreTestSession + " was not present).");
        }

        /// <summary>
        /// Loads a Casper <c>.pds</c> and resolves the PreTest folder for the Server store.
        /// </summary>
        /// <param name="casperPds">Path to the Casper Dataset file.</param>
        /// <param name="explicitPreTest">Optional PreTest / session override.</param>
        /// <returns>Absolute PreTest folder path containing <c>Server.*</c>.</returns>
        public static string ResolvePreTestFolderFromDataset(string casperPds, string explicitPreTest = null)
        {
            if (string.IsNullOrWhiteSpace(casperPds))
            {
                throw new ArgumentException("Casper .pds path is required.", nameof(casperPds));
            }

            string pdsPath = Path.GetFullPath(casperPds);
            if (!File.Exists(pdsPath))
            {
                throw new FileNotFoundException("Casper dataset not found: " + pdsPath, pdsPath);
            }

            string datasetDir = Path.GetDirectoryName(pdsPath) ?? ".";
            Dataset ds = Dataset.Load(pdsPath);
            var candidates = new List<ServerPartitionCandidate>();
            if (ds?.Sessions != null)
            {
                foreach (Session session in ds.Sessions)
                {
                    if (session?.Partitions == null)
                    {
                        continue;
                    }

                    foreach (IPartition partition in session.Partitions)
                    {
                        if (partition == null
                            || !string.Equals(partition.StoreName, ServerStoreName, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        candidates.Add(new ServerPartitionCandidate
                        {
                            SessionName = session.Name,
                            StorePath = partition.StorePath,
                        });
                    }
                }
            }

            return ResolvePreTestFolder(datasetDir, candidates, explicitPreTest);
        }

        private static ResolvedServer ResolveCandidate(string datasetDir, ServerPartitionCandidate candidate)
        {
            string storePath = candidate.StorePath;
            if (!Path.IsPathRooted(storePath))
            {
                storePath = Path.GetFullPath(Path.Combine(datasetDir, storePath));
            }
            else
            {
                storePath = Path.GetFullPath(storePath);
            }

            string preTestFolder = InferPreTestFolder(storePath);
            return new ResolvedServer
            {
                SessionName = candidate.SessionName ?? string.Empty,
                StorePath = storePath,
                PreTestFolder = preTestFolder,
            };
        }

        /// <summary>
        /// StorePath may be <c>…\PreTest.081\Server.0000</c> (catalog dir) or the PreTest folder itself.
        /// </summary>
        private static string InferPreTestFolder(string absoluteStorePath)
        {
            string name = Path.GetFileName(absoluteStorePath);
            if (!string.IsNullOrEmpty(name)
                && name.StartsWith(ServerStoreName + ".", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetDirectoryName(absoluteStorePath);
            }

            return absoluteStorePath;
        }

        private static string ResolveExplicit(
            string datasetDir,
            List<ResolvedServer> resolved,
            string explicitPreTest,
            Func<string, bool> directoryExists)
        {
            ResolvedServer match = resolved.FirstOrDefault(r => SessionOrFolderMatches(r, explicitPreTest));
            if (match != null)
            {
                return RequireExistingPreTestFolder(match.PreTestFolder, directoryExists, explicitPreTest);
            }

            // No matching partition: still name the attempted path (no silent PreTest.081 fallback).
            string attempted = Path.IsPathRooted(explicitPreTest)
                ? Path.GetFullPath(explicitPreTest)
                : Path.GetFullPath(Path.Combine(datasetDir, explicitPreTest));

            throw new InvalidOperationException(
                "Casper Server / PreTest path not found for -PreTest '" + explicitPreTest + "': " + attempted
                + ". No matching Server partition in the Dataset, and no fallback to " + PreferredPreTestSession + ".");
        }

        private static bool SessionOrFolderMatches(ResolvedServer resolved, string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return false;
            }

            if (string.Equals(resolved.SessionName, key, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string folderName = Path.GetFileName(resolved.PreTestFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.Equals(folderName, key, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (Path.IsPathRooted(key)
                && string.Equals(
                    Path.GetFullPath(resolved.PreTestFolder),
                    Path.GetFullPath(key),
                    StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static string RequireExistingPreTestFolder(
            string preTestFolder,
            Func<string, bool> directoryExists,
            string label)
        {
            if (string.IsNullOrEmpty(preTestFolder) || !directoryExists(preTestFolder))
            {
                throw new InvalidOperationException(
                    "Casper Server / PreTest path not found: " + (preTestFolder ?? "(null)")
                    + " (session/choice: " + label + "). No fallback to " + PreferredPreTestSession + ".");
            }

            // Prefer folders that actually contain Server.*; if the directory exists but is empty of Server, fail loud.
            try
            {
                if (Directory.GetDirectories(preTestFolder, ServerStoreName + ".*").Length == 0)
                {
                    throw new InvalidOperationException(
                        "Casper Server store not found under PreTest folder: " + preTestFolder
                        + " (expected " + ServerStoreName + ".*). No fallback to " + PreferredPreTestSession + ".");
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (IOException ex)
            {
                throw new InvalidOperationException(
                    "Casper Server store not found under PreTest folder: " + preTestFolder
                    + " (expected " + ServerStoreName + ".*). No fallback to " + PreferredPreTestSession + ".",
                    ex);
            }

            return Path.GetFullPath(preTestFolder);
        }

        private sealed class ResolvedServer
        {
            public string SessionName { get; set; }

            public string StorePath { get; set; }

            public string PreTestFolder { get; set; }
        }
    }
}
