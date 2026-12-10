// <copyright file="Program.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Xml.Linq;
    using Microsoft.Psi.Data;

    /// <summary>
    /// Builds a combined Dataset (Casper + Logigram1Analysis partitions) and launches PsiStudio
    /// with the Logigram layout selected.
    /// </summary>
    public static class Program
    {
        private const string AnalysisStoreName = "Logigram1Analysis";
        private const string GazeHitsStoreName = "Spike42GazeHits";
        private const string PostProcessStoreName = "PostProcess";
        private const string DefaultLayoutName = "Logigram";

        private static readonly string DefaultCasperPds =
            @"C:\Users\alexi\Documents\Dev\Ressources\Casper81\Casper5\Casper5.pds";

        private static readonly string DefaultPsiStudioExe =
            @"C:\Users\alexi\Documents\Dev\psi\Sources\Tools\PsiStudio\Microsoft.Psi.PsiStudio\bin\Release\net472\Microsoft.Psi.PsiStudio.exe";

        /// <summary>
        /// Entry point.
        /// </summary>
        /// <param name="args">
        /// Optional: --casper &lt;Casper5.pds&gt; --pretest|--session &lt;PreTest.NNN&gt;
        /// --analysis &lt;Casper5.Logigram1Analysis.pds|storeDir&gt;
        /// --gaze-hits &lt;Casper5.Spike42GazeHits|storeDir&gt; --post-process &lt;Casper5.PostProcess|storeDir&gt;
        /// --write-session-pds &lt;distinct.pds&gt; --psi-studio &lt;PsiStudio.exe&gt;
        /// --layout &lt;name&gt; --no-launch.
        /// Combined catalog is always {casperBase}.WithLogigram1.pds (not session-scoped).
        /// GazeHits and PostProcess are optional; analysis is required.
        /// Resolve-only: --resolve-server-root [--pretest|--session &lt;PreTest.NNN&gt;] prints the PreTest folder and exits.
        /// </param>
        /// <returns>Process exit code.</returns>
        public static int Main(string[] args)
        {
            try
            {
                string casperPds = GetArg(args, "--casper") ?? DefaultCasperPds;
                bool resolveServerRoot = args.Any(a =>
                    string.Equals(a, "--resolve-server-root", StringComparison.OrdinalIgnoreCase));
                bool pretestFlagPresent = HasFlag(args, "--pretest") || HasFlag(args, "--session");
                string pretest = GetArg(args, "--pretest") ?? GetArg(args, "--session");
                if (pretestFlagPresent
                    && (string.IsNullOrWhiteSpace(pretest) || pretest.StartsWith("--", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        "--pretest / --session requires a value (e.g. PreTest.054).");
                }

                // Story 5.1: print PreTest folder for GazeHits --store-path and exit (used by Run-Logigram1.ps1).
                if (resolveServerRoot)
                {
                    casperPds = Path.GetFullPath(casperPds);
                    string serverRoot = CasperServerStoreResolver.ResolvePreTestFolderFromDataset(casperPds, pretest);
                    Console.WriteLine(serverRoot);
                    return 0;
                }

                // Write a Casper .pds that contains only the chosen PreTest session (Analysis --store input).
                bool writeSessionFlagPresent = HasFlag(args, "--write-session-pds");
                string writeSessionPds = GetArg(args, "--write-session-pds");
                if (writeSessionFlagPresent
                    && (string.IsNullOrWhiteSpace(writeSessionPds) || writeSessionPds.StartsWith("--", StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException("--write-session-pds requires a path (e.g. Casper5.PreTest.023.pds).");
                }

                if (writeSessionPds != null)
                {
                    casperPds = Path.GetFullPath(casperPds);
                    string outPds = Path.GetFullPath(writeSessionPds);
                    if (SamePath(casperPds, outPds))
                    {
                        throw new InvalidOperationException(
                            "--write-session-pds cannot overwrite the input Casper dataset: " + casperPds
                            + ". Input Casper stores are read-only; pass a distinct output .pds.");
                    }

                    if (!File.Exists(casperPds))
                    {
                        Console.Error.WriteLine("Casper dataset not found: " + casperPds);
                        return 1;
                    }

                    string sessionName = WriteSessionOnlyDataset(casperPds, outPds, pretest);
                    Console.WriteLine(outPds);
                    Console.Error.WriteLine("Wrote single-session Dataset for " + sessionName + " -> " + outPds);
                    return 0;
                }

                string casperDirForDefaults = Path.GetDirectoryName(Path.GetFullPath(casperPds ?? DefaultCasperPds)) ?? ".";
                string pdsBaseForDefaults = Path.GetFileNameWithoutExtension(casperPds ?? DefaultCasperPds);
                string analysisDefault = Path.Combine(casperDirForDefaults, pdsBaseForDefaults + ".Logigram1Analysis.pds");
                string gazeDefault = Path.Combine(casperDirForDefaults, pdsBaseForDefaults + ".Spike42GazeHits");
                string postDefault = Path.Combine(casperDirForDefaults, pdsBaseForDefaults + ".PostProcess");
                if (!string.IsNullOrWhiteSpace(pretest)
                    && !string.Equals(pretest.Trim(), CasperServerStoreResolver.PreferredPreTestSession, StringComparison.OrdinalIgnoreCase))
                {
                    string scoped = pdsBaseForDefaults + "." + pretest.Trim();
                    analysisDefault = Path.Combine(casperDirForDefaults, scoped + ".Logigram1Analysis.pds");
                    gazeDefault = Path.Combine(casperDirForDefaults, scoped + ".Spike42GazeHits");
                    postDefault = Path.Combine(casperDirForDefaults, scoped + ".PostProcess");
                }

                string analysisArg = GetArg(args, "--analysis") ?? analysisDefault;
                string gazeHitsArg = GetArg(args, "--gaze-hits") ?? gazeDefault;
                string postProcessArg = GetArg(args, "--post-process") ?? postDefault;
                string psiStudioExe = GetArg(args, "--psi-studio") ?? DefaultPsiStudioExe;
                string layoutName = GetArg(args, "--layout") ?? DefaultLayoutName;
                bool noLaunch = args.Any(a => string.Equals(a, "--no-launch", StringComparison.OrdinalIgnoreCase));

                casperPds = Path.GetFullPath(casperPds);
                if (!File.Exists(casperPds))
                {
                    Console.Error.WriteLine("Casper dataset not found: " + casperPds);
                    return 1;
                }

                // Unknown --pretest must fail naming the session (no .081 fallback) before combine.
                Dataset casperForSession = Dataset.Load(casperPds);
                CasperServerStoreResolver.ResolveSessionName(
                    (casperForSession.Sessions ?? Enumerable.Empty<Session>()).Select(s => s.Name),
                    pretest);

                string analysisAttempted = Path.GetFullPath(analysisArg);
                string analysisStoreRoot = ResolveAnalysisStoreRoot(analysisArg);
                if (analysisStoreRoot == null)
                {
                    Console.Error.WriteLine(
                        "Analysis store not found: " + analysisAttempted
                        + ". Pass --analysis <path.pds|storeDir> or the store folder containing Logigram1Analysis.0000.");
                    return 1;
                }

                string gazeHitsStoreRoot = ResolveNamedStoreRoot(gazeHitsArg, GazeHitsStoreName);

                string postProcessStoreRoot = ResolveNamedStoreRoot(postProcessArg, PostProcessStoreName);

                string combinedPds = Path.Combine(
                    Path.GetDirectoryName(casperPds) ?? ".",
                    Path.GetFileNameWithoutExtension(casperPds) + ".WithLogigram1.pds");

                Console.WriteLine("Casper dataset:   " + casperPds);
                Console.WriteLine(
                    string.IsNullOrWhiteSpace(pretest)
                        ? "PreTest session:   (Decision B default)"
                        : "PreTest session:   " + pretest);
                Console.WriteLine("Analysis store:   " + analysisStoreRoot);
                Console.WriteLine(
                    gazeHitsStoreRoot != null
                        ? "GazeHits store:    " + gazeHitsStoreRoot
                        : "GazeHits store:    (none — run Spike42GazeHits / -Steps GazeHits to add scrub streams)");
                Console.WriteLine(
                    postProcessStoreRoot != null
                        ? "PostProcess store: " + postProcessStoreRoot
                        : "PostProcess store: (none — run DelayedStreamCopy / -Steps DelayVideo to add the delayed video copy)");
                Console.WriteLine("Combined dataset: " + combinedPds);

                BuildCombinedDataset(
                    casperPds, analysisStoreRoot, gazeHitsStoreRoot, postProcessStoreRoot, combinedPds, pretest);

                if (noLaunch)
                {
                    Console.WriteLine("Wrote combined dataset (launch skipped).");
                    return 0;
                }

                bool layoutSelected = EnsureLayoutSelected(layoutName);

                if (!File.Exists(psiStudioExe))
                {
                    Console.Error.WriteLine("PsiStudio not found: " + psiStudioExe);
                    Console.Error.WriteLine("Pass --psi-studio <path-to-Microsoft.Psi.PsiStudio.exe>");
                    return 1;
                }

                Console.WriteLine(
                    layoutSelected
                        ? "Launching PsiStudio with layout '" + layoutName + "' …"
                        : "Launching PsiStudio with its current layout (requested layout '" + layoutName + "' was not selected) …");

                // WorkingDirectory must be PsiStudio's bin folder. If cwd stays on saac (Run-Logigram1),
                // PluginMap resolves bare names like Microsoft.Psi.Visualization.Windows.dll under saac,
                // built-in visualizers fail to load, and right-click → Visualize crashes (null Latency metadata).
                string psiStudioDir = Path.GetDirectoryName(psiStudioExe) ?? ".";
                Process.Start(new ProcessStartInfo
                {
                    FileName = psiStudioExe,
                    Arguments = "\"" + combinedPds + "\"",
                    WorkingDirectory = psiStudioDir,
                    UseShellExecute = true,
                });
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }

        /// <summary>
        /// Writes a Casper Dataset that contains only the chosen PreTest session (for Analysis --store).
        /// </summary>
        /// <param name="casperPds">Multi-session Casper <c>.pds</c>.</param>
        /// <param name="outPds">Output single-session <c>.pds</c> path.</param>
        /// <param name="explicitPreTest">Optional PreTest / session override.</param>
        /// <returns>The kept session name.</returns>
        private static string WriteSessionOnlyDataset(string casperPds, string outPds, string explicitPreTest)
        {
            Dataset casper = Dataset.Load(casperPds);
            Session session = KeepOnlySession(casper, explicitPreTest);
            string directory = Path.GetDirectoryName(outPds);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            casper.Name = Path.GetFileNameWithoutExtension(outPds);
            casper.SaveAs(outPds);
            return session.Name;
        }

        private static Session KeepOnlySession(Dataset casper, string explicitPreTest)
        {
            if (casper.Sessions == null || casper.Sessions.Count == 0)
            {
                throw new InvalidOperationException("Casper dataset has no sessions.");
            }

            string sessionName = CasperServerStoreResolver.ResolveSessionName(
                casper.Sessions.Select(s => s.Name),
                explicitPreTest);
            foreach (Session other in casper.Sessions.Where(s =>
                !string.Equals(s.Name, sessionName, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                casper.RemoveSession(other);
            }

            Session session = casper.Sessions.FirstOrDefault(s =>
                string.Equals(s.Name, sessionName, StringComparison.OrdinalIgnoreCase));
            if (session == null)
            {
                throw new InvalidOperationException(
                    "Casper session disappeared after selection: " + sessionName);
            }

            return session;
        }

        private static void BuildCombinedDataset(
            string casperPds,
            string analysisStoreRoot,
            string gazeHitsStoreRoot,
            string postProcessStoreRoot,
            string combinedPds,
            string explicitPreTest = null)
        {
            Dataset casper = Dataset.Load(casperPds);

            // Multi-session Casper5.pds: keep only the chosen PreTest session so PsiStudio opens that timeline
            // (previously always Sessions[0] = PreTest.081).
            Session session = KeepOnlySession(casper, explicitPreTest);

            Console.WriteLine("Open session:      " + session.Name + " (other PreTest sessions omitted from combined .pds)");

            bool analysisPresent = session.Partitions != null
                && session.Partitions.Any(p =>
                    string.Equals(p.Name, AnalysisStoreName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, AnalysisStoreName, StringComparison.OrdinalIgnoreCase));

            if (!analysisPresent)
            {
                session.AddPartitionFromPsiStoreAsync(AnalysisStoreName, analysisStoreRoot, AnalysisStoreName)
                    .GetAwaiter()
                    .GetResult();
            }

            bool gazePresent = session.Partitions != null
                && session.Partitions.Any(p =>
                    string.Equals(p.Name, GazeHitsStoreName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, GazeHitsStoreName, StringComparison.OrdinalIgnoreCase));

            if (gazeHitsStoreRoot != null && !gazePresent)
            {
                session.AddPartitionFromPsiStoreAsync(GazeHitsStoreName, gazeHitsStoreRoot, GazeHitsStoreName)
                    .GetAwaiter()
                    .GetResult();
            }

            // PostProcess = delayed copy of VideoRemoteApp/FullScreen (same stream name); the original partition stays.
            bool postProcessPresent = session.Partitions != null
                && session.Partitions.Any(p =>
                    string.Equals(p.Name, PostProcessStoreName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, PostProcessStoreName, StringComparison.OrdinalIgnoreCase));

            if (postProcessStoreRoot != null && !postProcessPresent)
            {
                session.AddPartitionFromPsiStoreAsync(PostProcessStoreName, postProcessStoreRoot, PostProcessStoreName)
                    .GetAwaiter()
                    .GetResult();
            }

            casper.Name = Path.GetFileNameWithoutExtension(combinedPds);
            casper.SaveAs(combinedPds);
            Console.WriteLine(
                analysisPresent
                    ? "Analysis partition already present; refreshed combined .pds."
                    : "Added Logigram1Analysis partition to combined .pds.");
            if (gazeHitsStoreRoot != null)
            {
                Console.WriteLine(
                    gazePresent
                        ? "Spike42GazeHits partition already present."
                        : "Added Spike42GazeHits partition (Spike42.GazeHit).");
            }

            if (postProcessStoreRoot != null)
            {
                Console.WriteLine(
                    postProcessPresent
                        ? "PostProcess partition already present."
                        : "Added PostProcess partition (delayed FullScreen beside original VideoRemoteApp).");
            }
        }

        /// <summary>
        /// Resolves a Psi store root directory that contains <paramref name="storeName"/>.0000 (or similar).
        /// </summary>
        private static string ResolveNamedStoreRoot(string pathArg, string storeName)
        {
            if (string.IsNullOrWhiteSpace(pathArg))
            {
                return null;
            }

            string path = Path.GetFullPath(pathArg);
            if (Directory.Exists(path)
                && Directory.GetDirectories(path, storeName + ".*").Length > 0)
            {
                return path;
            }

            if (File.Exists(path) && path.EndsWith(".pds", StringComparison.OrdinalIgnoreCase))
            {
                string siblingDir = Path.Combine(
                    Path.GetDirectoryName(path) ?? ".",
                    Path.GetFileNameWithoutExtension(path));
                if (Directory.Exists(siblingDir)
                    && Directory.GetDirectories(siblingDir, storeName + ".*").Length > 0)
                {
                    return siblingDir;
                }

                // Story 5.1: Server store uses Decision B (explicit session via caller; prefer PreTest.081; else sole).
                if (string.Equals(storeName, CasperServerStoreResolver.ServerStoreName, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        return CasperServerStoreResolver.ResolvePreTestFolderFromDataset(path);
                    }
                    catch (InvalidOperationException)
                    {
                        return null;
                    }
                }

                Dataset ds = Dataset.Load(path);
                IPartition partition = ds.Sessions?
                    .SelectMany(s => s.Partitions)
                    .FirstOrDefault(p =>
                        string.Equals(p.StoreName, storeName, StringComparison.OrdinalIgnoreCase));
                if (partition != null && !string.IsNullOrEmpty(partition.StorePath))
                {
                    string storePath = partition.StorePath;
                    if (!Path.IsPathRooted(storePath))
                    {
                        storePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path) ?? ".", storePath));
                    }

                    if (Directory.Exists(storePath)
                        && Path.GetFileName(storePath).StartsWith(storeName + ".", StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.GetDirectoryName(storePath);
                    }

                    if (Directory.Exists(storePath)
                        && Directory.GetDirectories(storePath, storeName + ".*").Length > 0)
                    {
                        return storePath;
                    }
                }
            }

            return null;
        }

        private static string ResolveAnalysisStoreRoot(string analysisArg)
        {
            string path = Path.GetFullPath(analysisArg);
            if (Directory.Exists(path))
            {
                if (Directory.Exists(Path.Combine(path, AnalysisStoreName + ".0000"))
                    || Directory.GetDirectories(path, AnalysisStoreName + ".*").Length > 0)
                {
                    return path;
                }

                // Sibling folder named Casper5.Logigram1Analysis next to a .pds argument that was a dir miss.
            }

            if (File.Exists(path) && path.EndsWith(".pds", StringComparison.OrdinalIgnoreCase))
            {
                // Prefer sibling store folder: Casper5.Logigram1Analysis next to Casper5.Logigram1Analysis.pds
                string siblingDir = Path.Combine(
                    Path.GetDirectoryName(path) ?? ".",
                    Path.GetFileNameWithoutExtension(path));
                if (Directory.Exists(siblingDir)
                    && Directory.GetDirectories(siblingDir, AnalysisStoreName + ".*").Length > 0)
                {
                    return siblingDir;
                }

                // Or read StorePath from the analysis .pds
                Dataset analysis = Dataset.Load(path);
                IPartition partition = analysis.Sessions?
                    .SelectMany(s => s.Partitions)
                    .FirstOrDefault(p =>
                        string.Equals(p.StoreName, AnalysisStoreName, StringComparison.OrdinalIgnoreCase));
                if (partition != null && !string.IsNullOrEmpty(partition.StorePath))
                {
                    string storePath = partition.StorePath;
                    if (!Path.IsPathRooted(storePath))
                    {
                        storePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path) ?? ".", storePath));
                    }

                    // StorePath may point at …\Logigram1Analysis.0000 — parent is the store root for AddPartition.
                    if (Directory.Exists(storePath)
                        && Path.GetFileName(storePath).StartsWith(AnalysisStoreName + ".", StringComparison.OrdinalIgnoreCase))
                    {
                        return Path.GetDirectoryName(storePath);
                    }

                    if (Directory.Exists(storePath))
                    {
                        return storePath;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Selects an installed PsiStudio layout through the per-machine settings file.
        /// </summary>
        /// <param name="layoutName">Layout file name without the <c>.plo</c> extension.</param>
        /// <param name="documentsPath">Documents root override for tests, or null for the current user.</param>
        /// <param name="machineName">Settings machine-name override for tests, or null for this machine.</param>
        /// <returns>True when the layout exists and the MRU setting was updated; otherwise false.</returns>
        internal static bool EnsureLayoutSelected(
            string layoutName,
            string documentsPath = null,
            string machineName = null)
        {
            string layoutsDir = Path.Combine(
                documentsPath ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "PsiStudio",
                "Layouts");
            string layoutFile = Path.Combine(layoutsDir, layoutName + ".plo");
            if (!File.Exists(layoutFile))
            {
                Console.WriteLine(
                    "Warning: layout '" + layoutName + "' not found at " + layoutFile
                    + ". PsiStudio will open with its last layout; install the layout pack or create/save a layout named '"
                    + layoutName + "' in PsiStudio once.");
                return false;
            }

            string settingsDir = Path.Combine(
                documentsPath ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "PsiStudio",
                "Settings",
                machineName ?? Environment.MachineName);
            string settingsPath = Path.Combine(settingsDir, "PsiStudioSettings.xml");
            if (!File.Exists(settingsPath))
            {
                Console.WriteLine("Warning: PsiStudioSettings.xml not found; cannot pre-select layout.");
                return false;
            }

            XDocument doc = XDocument.Load(settingsPath);
            XElement root = doc.Root;
            if (root == null)
            {
                Console.WriteLine("Warning: PsiStudioSettings.xml has no root element; cannot pre-select layout.");
                return false;
            }

            XElement layoutNode = root.Element("MostRecentlyUsedLayoutName");
            if (layoutNode == null)
            {
                layoutNode = new XElement("MostRecentlyUsedLayoutName", layoutName);
                root.Add(layoutNode);
            }
            else
            {
                layoutNode.Value = layoutName;
            }

            doc.Save(settingsPath);
            Console.WriteLine("PsiStudio layout set to '" + layoutName + "'.");
            return true;
        }

        private static bool SamePath(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            {
                return false;
            }

            return string.Equals(
                Path.GetFullPath(left),
                Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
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
