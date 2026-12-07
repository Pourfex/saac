// <copyright file="DelayedStreamCopyConsole.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace DelayedStreamCopy
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using Microsoft.Psi.Data;

    /// <summary>
    /// CLI for <see cref="DelayedStreamCopier"/>.
    /// </summary>
    public static class DelayedStreamCopyConsole
    {
        /// <summary>
        /// Default Casper dataset (same as the other Logigram tools).
        /// </summary>
        public const string DefaultCasperPds = @"C:\Users\alexi\Documents\Dev\Ressources\Casper81\Casper5\Casper5.pds";

        /// <summary>
        /// Usage text.
        /// </summary>
        public const string Usage =
            "Usage: DelayedStreamCopy [--casper <Casper5.pds> | --store-path <dir> --store-name <name>] "
            + "[--pretest|--session <PreTest.NNN>] "
            + "[--partition VideoRemoteApp] [--stream FullScreen] [--delay-sec <signed seconds>] [--out-root <dir>] [--no-pds]";

        /// <summary>Develop-default PreTest session when multiple VideoRemoteApp partitions exist.</summary>
        public const string PreferredPreTestSession = "PreTest.081";

        /// <summary>
        /// Runs the tool.
        /// </summary>
        /// <param name="args">Command-line arguments.</param>
        /// <param name="stdout">Standard output (defaults to console).</param>
        /// <param name="stderr">Standard error (defaults to console).</param>
        /// <returns>0 on success; non-zero on failure.</returns>
        public static int Run(string[] args, TextWriter stdout = null, TextWriter stderr = null)
        {
            stdout = stdout ?? Console.Out;
            stderr = stderr ?? Console.Error;
            args = args ?? Array.Empty<string>();

            try
            {
                if (args.Any(a => string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase)))
                {
                    stdout.WriteLine(Usage);
                    return 0;
                }

                string casperPds = GetArg(args, "--casper");
                string storePathArg = GetArg(args, "--store-path");
                string storeNameArg = GetArg(args, "--store-name");
                bool pretestFlagPresent = HasFlag(args, "--pretest") || HasFlag(args, "--session");
                string pretest = GetArg(args, "--pretest") ?? GetArg(args, "--session");
                if (pretestFlagPresent
                    && (string.IsNullOrWhiteSpace(pretest) || pretest.StartsWith("--", StringComparison.Ordinal)))
                {
                    stderr.WriteLine("FAIL: --pretest / --session requires a value (e.g. PreTest.054).");
                    stderr.WriteLine(Usage);
                    return 2;
                }

                string partition = GetArg(args, "--partition") ?? DelayedStreamCopier.DefaultPartition;
                string stream = GetArg(args, "--stream") ?? DelayedStreamCopier.DefaultStream;
                string outRoot = GetArg(args, "--out-root");
                bool writePds = !args.Any(a => string.Equals(a, "--no-pds", StringComparison.OrdinalIgnoreCase));

                double delaySec = 0.0;
                string delayArg = GetArg(args, "--delay-sec");
                bool delayFlagPresent = args.Any(a => string.Equals(a, "--delay-sec", StringComparison.OrdinalIgnoreCase));
                if (delayFlagPresent
                    && (delayArg == null
                        || !double.TryParse(delayArg, NumberStyles.Float, CultureInfo.InvariantCulture, out delaySec)))
                {
                    stderr.WriteLine("FAIL: --delay-sec must be a number (seconds, may be negative).");
                    stderr.WriteLine(Usage);
                    return 2;
                }

                string storeName;
                string storeRoot;
                string resolvedSession = null;
                if (storePathArg != null)
                {
                    storeRoot = storePathArg;
                    storeName = storeNameArg ?? partition;
                }
                else
                {
                    casperPds = Path.GetFullPath(casperPds ?? DefaultCasperPds);
                    ResolveFromCasper(
                        casperPds, partition, stream, pretest, out storeName, out storeRoot, out resolvedSession);
                    if (outRoot == null)
                    {
                        // Keep Casper5.PostProcess for default / PreTest.081; scope only when an explicit non-.081 -PreTest is set.
                        string suffix = DelayedStreamCopier.OutputStoreName;
                        if (!string.IsNullOrWhiteSpace(pretest)
                            && !string.Equals(pretest.Trim(), PreferredPreTestSession, StringComparison.OrdinalIgnoreCase))
                        {
                            suffix = pretest.Trim() + "." + DelayedStreamCopier.OutputStoreName;
                        }

                        outRoot = Path.Combine(
                            Path.GetDirectoryName(casperPds) ?? ".",
                            Path.GetFileNameWithoutExtension(casperPds) + "." + suffix);
                    }
                }

                if (outRoot == null)
                {
                    stderr.WriteLine("FAIL: --out-root is required with --store-path.");
                    stderr.WriteLine(Usage);
                    return 2;
                }

                outRoot = Path.GetFullPath(outRoot);
                stdout.WriteLine("DelayedStreamCopy");
                if (!string.IsNullOrWhiteSpace(resolvedSession))
                {
                    stdout.WriteLine($"  session = {resolvedSession}");
                }

                stdout.WriteLine($"  source = {partition}/{stream} (store \"{storeName}\" @ {Path.GetFullPath(storeRoot)})");
                stdout.WriteLine($"  delaySec = {delaySec.ToString("F3", CultureInfo.InvariantCulture)} (OT = raw + delay)");
                stdout.WriteLine($"  outRoot = {outRoot} (store {DelayedStreamCopier.OutputStoreName})");

                DelayedStreamCopyResult result = DelayedStreamCopier.Copy(storeName, storeRoot, partition, stream, delaySec, outRoot);

                stdout.WriteLine($"Wrote store {DelayedStreamCopier.OutputStoreName} @ {result.OutputStoreRoot}");
                stdout.WriteLine($"  stream {stream}: {result.MessageCount} message(s), type Shared<EncodedImage>");
                stdout.WriteLine($"  source OT {result.FirstSourceOriginatingTime:o} .. {result.LastSourceOriginatingTime:o}");
                stdout.WriteLine($"  output OT {result.FirstOutputOriginatingTime:o} .. {result.LastOutputOriginatingTime:o}");

                if (writePds)
                {
                    string pdsPath = outRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + ".pds";
                    try
                    {
                        DelayedStreamCopier.WriteDatasetPds(pdsPath, outRoot);
                        stdout.WriteLine($"Wrote dataset {pdsPath}");
                    }
                    catch (Exception exception)
                    {
                        stderr.WriteLine($"Warning: store written but optional .pds failed: {exception.Message}");
                    }
                }

                return 0;
            }
            catch (DelayedStreamCopyException exception)
            {
                stderr.WriteLine("FAIL: " + exception.Message);
                return 1;
            }
            catch (Exception exception)
            {
                stderr.WriteLine($"FAIL: {exception.GetType().Name}: {exception.Message}");
                return 1;
            }
        }

        /// <summary>
        /// Resolves VideoRemoteApp (or override partition) from the chosen Casper session (Decision B).
        /// </summary>
        /// <param name="casperPds">Casper dataset path.</param>
        /// <param name="partitionName">Partition / store name to find.</param>
        /// <param name="streamName">Stream name (for error text).</param>
        /// <param name="explicitPreTest">Optional PreTest / session override.</param>
        /// <param name="storeName">Resolved Psi store name.</param>
        /// <param name="storeRoot">Resolved PreTest folder containing the store.</param>
        /// <param name="resolvedSession">Chosen Dataset session name.</param>
        public static void ResolveFromCasper(
            string casperPds,
            string partitionName,
            string streamName,
            string explicitPreTest,
            out string storeName,
            out string storeRoot,
            out string resolvedSession)
        {
            if (!File.Exists(casperPds))
            {
                throw new DelayedStreamCopyException($"Casper dataset not found: {casperPds}");
            }

            Dataset dataset = Dataset.Load(casperPds);
            if (dataset.Sessions == null || dataset.Sessions.Count == 0)
            {
                throw new DelayedStreamCopyException($"Casper dataset has no sessions: {casperPds}");
            }

            List<Session> sessionsWithPartition = dataset.Sessions
                .Where(s => s?.Partitions != null
                    && s.Partitions.Any(p => PartitionMatches(p, partitionName)))
                .ToList();

            string sessionName = ResolveSessionName(
                sessionsWithPartition.Select(s => s.Name),
                explicitPreTest);
            resolvedSession = sessionName;

            Session session = sessionsWithPartition.First(s =>
                string.Equals(s.Name, sessionName, StringComparison.OrdinalIgnoreCase));
            IPartition partition = session.Partitions.First(p => PartitionMatches(p, partitionName));
            if (string.IsNullOrEmpty(partition.StorePath))
            {
                throw new DelayedStreamCopyException(
                    $"Source stream missing: partition \"{partitionName}\" (stream \"{streamName}\") "
                    + $"in session \"{sessionName}\" has empty StorePath ({casperPds}).");
            }

            storeName = partition.StoreName;
            string storePath = partition.StorePath;
            if (!Path.IsPathRooted(storePath))
            {
                storePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(casperPds) ?? ".", storePath));
            }

            // StorePath may point at …\VideoRemoteApp.0000 — the store root is its parent.
            storeRoot = Path.GetFileName(storePath).StartsWith(storeName + ".", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(storePath)
                : storePath;
        }

        /// <summary>
        /// Decision B session pick (same rule as Open / GazeHits PreTest resolution).
        /// </summary>
        /// <param name="sessionNames">Candidate session names that have the source partition.</param>
        /// <param name="explicitPreTest">Optional override.</param>
        /// <returns>Chosen session name.</returns>
        public static string ResolveSessionName(IEnumerable<string> sessionNames, string explicitPreTest = null)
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
                    string.Equals(n, key, StringComparison.OrdinalIgnoreCase));
                if (match == null)
                {
                    string available = names.Count == 0
                        ? "(none)"
                        : string.Join(", ", names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
                    throw new DelayedStreamCopyException(
                        $"Casper session not found for -PreTest '{key}'. Available sessions with source partition: {available}. "
                        + $"No fallback to {PreferredPreTestSession}.");
                }

                return match;
            }

            if (names.Count == 0)
            {
                throw new DelayedStreamCopyException(
                    "Source partition not found in any Casper session. Pass --pretest <PreTest.NNN> or fix the .pds.");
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

            throw new DelayedStreamCopyException(
                "Multiple Casper sessions have the source partition ("
                + string.Join(", ", names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                + $"). Pass --pretest <session> to choose one (develop default {PreferredPreTestSession} was not present).");
        }

        private static bool PartitionMatches(IPartition partition, string partitionName)
        {
            return partition != null
                && (string.Equals(partition.Name, partitionName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(partition.StoreName, partitionName, StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasFlag(string[] args, string name)
        {
            return args != null
                && args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        }

        private static string GetArg(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
