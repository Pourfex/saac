// <copyright file="ProgramMainCombineTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio.Tests
{
    using System;
    using System.IO;
    using System.Linq;
    using Microsoft.Psi;
    using Microsoft.Psi.Data;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using OpenLogigramPsiStudio;

#pragma warning disable SA1600 // Elements should be documented — MSTest methods.

    /// <summary>
    /// Story 5.3: Program.Main Open combine / fail-loud / same-path refuse (private helpers via Main).
    /// </summary>
    [TestClass]
    public class ProgramMainCombineTests
    {
        private string tempRoot;
        private string datasetDir;

        private static void WriteTinyStore(string storeRoot, string storeName, string streamName)
        {
            Directory.CreateDirectory(storeRoot);
            using (Pipeline pipeline = Pipeline.Create("open-combine-" + storeName))
            {
                PsiExporter exporter = PsiStore.Create(pipeline, storeName, storeRoot);
                DateTime t0 = new DateTime(2026, 3, 20, 15, 44, 23, DateTimeKind.Utc);
                Generators.Sequence(pipeline, new[] { (1, t0) }).Write(streamName, exporter);
                pipeline.Run();
            }
        }

        private static void WriteAnalysisCatalog(string analysisPds, string analysisRoot, string sessionName)
        {
            WriteTinyStore(analysisRoot, "Logigram1Analysis", "Logigram1.State");
            var dataset = new Dataset(Path.GetFileNameWithoutExtension(analysisPds), analysisPds, autoSave: true);
            Session session = dataset.AddEmptySession(sessionName);
            session.AddPartitionFromPsiStoreAsync("Logigram1Analysis", analysisRoot, "Logigram1Analysis")
                .GetAwaiter()
                .GetResult();
            dataset.Save();
        }

        private static int RunMain(string[] args, out string stdout, out string stderr)
        {
            TextWriter originalOut = Console.Out;
            TextWriter originalErr = Console.Error;
            var outWriter = new StringWriter();
            var errWriter = new StringWriter();
            Console.SetOut(outWriter);
            Console.SetError(errWriter);
            try
            {
                int exit = Program.Main(args);
                stdout = outWriter.ToString();
                stderr = errWriter.ToString();
                return exit;
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalErr);
                outWriter.Dispose();
                errWriter.Dispose();
            }
        }

        [TestInitialize]
        public void SetUp()
        {
            this.tempRoot = Path.Combine(Path.GetTempPath(), "OpenCombineTests-" + Guid.NewGuid().ToString("N"));
            this.datasetDir = Path.Combine(this.tempRoot, "Casper5");
            Directory.CreateDirectory(this.datasetDir);
        }

        [TestCleanup]
        public void TearDown()
        {
            try
            {
                Directory.Delete(this.tempRoot, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_Explicit054_CombinesOnlyThatSession_UnscopedCatalog()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string analysisRoot = Path.Combine(this.datasetDir, "Casper5.PreTest.054.Logigram1Analysis");
            string analysisPds = analysisRoot + ".pds";
            WriteAnalysisCatalog(analysisPds, analysisRoot, "PreTest.054");
            string originalCasper = File.ReadAllText(pds);

            int exit = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.054", "--no-launch" },
                out string stdout,
                out string stderr);

            Assert.AreEqual(0, exit, stderr + stdout);
            string combined = Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds");
            Assert.IsTrue(File.Exists(combined), "combined catalog must be {casperBase}.WithLogigram1.pds: " + stdout);
            Assert.IsFalse(
                File.Exists(Path.Combine(this.datasetDir, "Casper5.PreTest.054.WithLogigram1.pds")),
                "combined catalog must not be session-scoped");
            Assert.AreEqual(originalCasper, File.ReadAllText(pds), "input Casper .pds must stay read-only");

            Dataset loaded = Dataset.Load(combined);
            Assert.AreEqual(1, loaded.Sessions.Count, stdout);
            Assert.AreEqual("PreTest.054", loaded.Sessions[0].Name);
            Assert.IsTrue(
                loaded.Sessions[0].Partitions.Any(p =>
                    string.Equals(p.Name, "Logigram1Analysis", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, "Logigram1Analysis", StringComparison.OrdinalIgnoreCase)),
                stdout);
            StringAssert.Contains(stdout, "PreTest.054");
            StringAssert.Contains(stdout, "(none — run");
            StringAssert.Contains(stdout, analysisRoot);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_DefaultAndExplicit081_CombinesPreferred081_UnscopedCatalog()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string analysisRoot = Path.Combine(this.datasetDir, "Casper5.Logigram1Analysis");
            string analysisPds = analysisRoot + ".pds";
            WriteAnalysisCatalog(analysisPds, analysisRoot, "PreTest.081");

            int defaultExit = RunMain(
                new[] { "--casper", pds, "--no-launch" },
                out string defaultOut,
                out string defaultErr);
            Assert.AreEqual(0, defaultExit, defaultErr + defaultOut);
            string combined = Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds");
            Assert.IsTrue(File.Exists(combined), defaultOut);
            Dataset defaultLoaded = Dataset.Load(combined);
            Assert.AreEqual(1, defaultLoaded.Sessions.Count, defaultOut);
            Assert.AreEqual("PreTest.081", defaultLoaded.Sessions[0].Name);
            Assert.IsTrue(
                defaultLoaded.Sessions[0].Partitions.Any(p =>
                    string.Equals(p.Name, "Logigram1Analysis", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, "Logigram1Analysis", StringComparison.OrdinalIgnoreCase)),
                defaultOut);
            StringAssert.Contains(defaultOut, analysisRoot);
            Assert.IsFalse(defaultOut.IndexOf("Casper5.PreTest.", StringComparison.OrdinalIgnoreCase) >= 0);

            File.Delete(combined);

            int explicit081 = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.081", "--no-launch" },
                out string explicitOut,
                out string explicitErr);
            Assert.AreEqual(0, explicit081, explicitErr + explicitOut);
            Dataset explicitLoaded = Dataset.Load(combined);
            Assert.AreEqual(1, explicitLoaded.Sessions.Count, explicitOut);
            Assert.AreEqual("PreTest.081", explicitLoaded.Sessions[0].Name);
            StringAssert.Contains(explicitOut, analysisRoot);
            Assert.IsFalse(
                File.Exists(Path.Combine(this.datasetDir, "Casper5.PreTest.081.WithLogigram1.pds")),
                "combined catalog must not be session-scoped");
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_MissingAnalysis_FailsNamingAttemptedPath()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string expectedAnalysis = Path.Combine(this.datasetDir, "Casper5.PreTest.054.Logigram1Analysis.pds");

            int exit = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.054", "--no-launch" },
                out string stdout,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, expectedAnalysis);
            StringAssert.Contains(stderr, "--analysis");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
            Assert.IsFalse(stdout.IndexOf("Wrote combined dataset", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_DefaultAndExplicit081_MissingAnalysis_UsesUnscopedPath()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string unscoped = Path.Combine(this.datasetDir, "Casper5.Logigram1Analysis.pds");
            string scoped081 = Path.Combine(this.datasetDir, "Casper5.PreTest.081.Logigram1Analysis.pds");

            int defaultExit = RunMain(
                new[] { "--casper", pds, "--no-launch" },
                out _,
                out string defaultErr);
            Assert.AreNotEqual(0, defaultExit);
            StringAssert.Contains(defaultErr, unscoped);
            Assert.IsFalse(defaultErr.IndexOf("Casper5.PreTest.", StringComparison.OrdinalIgnoreCase) >= 0);

            int explicit081 = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.081", "--no-launch" },
                out _,
                out string explicitErr);
            Assert.AreNotEqual(0, explicit081);
            StringAssert.Contains(explicitErr, unscoped);
            Assert.IsFalse(explicitErr.IndexOf(scoped081, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_UnknownPretest_FailsNamingSession_NoFallback()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");

            int exit = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.999", "--no-launch" },
                out string stdout,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, "PreTest.999");
            StringAssert.Contains(stderr, "No fallback to PreTest.081");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
            Assert.IsFalse(stdout.IndexOf("Wrote combined dataset", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_WriteSessionPds_Explicit054_WritesSessionOnlyCatalog_LeavesInputUnchanged()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string originalCasper = File.ReadAllText(pds);
            string outPds = Path.Combine(this.datasetDir, "Casper5.PreTest.054.pds");

            int exit = RunMain(
                new[] { "--casper", pds, "--write-session-pds", outPds, "--pretest", "PreTest.054" },
                out string stdout,
                out string stderr);

            Assert.AreEqual(0, exit, stderr + stdout);
            Assert.IsTrue(File.Exists(outPds), stdout + stderr);
            Assert.AreEqual(originalCasper, File.ReadAllText(pds), "input Casper .pds must stay read-only");

            Dataset loaded = Dataset.Load(outPds);
            Assert.AreEqual(1, loaded.Sessions.Count, stdout);
            Assert.AreEqual("PreTest.054", loaded.Sessions[0].Name);
            StringAssert.Contains(stderr, "Wrote single-session Dataset");
            StringAssert.Contains(stderr, "PreTest.054");
            StringAssert.Contains(stdout, outPds);
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
        }

        [TestMethod]
        public void ProgramMain_WriteSessionPds_TwoNon081_DistinctSessionCatalogs_LeavesInputUnchanged()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.023", "PreTest.054");
            string originalCasper = File.ReadAllText(pds);
            string out023 = Path.Combine(this.datasetDir, "Casper5.PreTest.023.pds");
            string out054 = Path.Combine(this.datasetDir, "Casper5.PreTest.054.pds");

            int exit023 = RunMain(
                new[] { "--casper", pds, "--write-session-pds", out023, "--pretest", "PreTest.023" },
                out string stdout023,
                out string stderr023);
            Assert.AreEqual(0, exit023, stderr023 + stdout023);

            int exit054 = RunMain(
                new[] { "--casper", pds, "--write-session-pds", out054, "--pretest", "PreTest.054" },
                out string stdout054,
                out string stderr054);
            Assert.AreEqual(0, exit054, stderr054 + stdout054);

            Assert.AreEqual(originalCasper, File.ReadAllText(pds), "input Casper .pds must stay read-only");
            Assert.AreNotEqual(Path.GetFullPath(out023), Path.GetFullPath(out054));

            Dataset catalog023 = Dataset.Load(out023);
            Dataset catalog054 = Dataset.Load(out054);
            Assert.AreEqual(1, catalog023.Sessions.Count, stdout023);
            Assert.AreEqual("PreTest.023", catalog023.Sessions[0].Name);
            Assert.AreEqual(1, catalog054.Sessions.Count, stdout054);
            Assert.AreEqual("PreTest.054", catalog054.Sessions[0].Name);
            StringAssert.Contains(stderr023, "PreTest.023");
            StringAssert.Contains(stderr054, "PreTest.054");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
        }

        [TestMethod]
        public void ProgramMain_WriteSessionPds_UnknownPretest_FailsNamingSession_NoFallback_LeavesInputUnchanged()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string originalCasper = File.ReadAllText(pds);
            string outPds = Path.Combine(this.datasetDir, "Casper5.PreTest.999.pds");

            int exit = RunMain(
                new[] { "--casper", pds, "--write-session-pds", outPds, "--pretest", "PreTest.999" },
                out string stdout,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, "PreTest.999");
            StringAssert.Contains(stderr, "No fallback to PreTest.081");
            Assert.AreEqual(originalCasper, File.ReadAllText(pds), "input Casper .pds must stay read-only");
            Assert.IsFalse(File.Exists(outPds), "must not write a catalog when the PreTest session is missing");
            Assert.IsFalse(stdout.IndexOf("Wrote single-session", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
        }

        [TestMethod]
        public void ProgramMain_WriteSessionPds_SamePathAsCasper_RefusesAndLeavesInputUnchanged()
        {
            string pds = Path.Combine(this.datasetDir, "Casper5.pds");
            const string marker = "casper-input-must-not-change";
            File.WriteAllText(pds, marker);

            int exit = RunMain(
                new[] { "--casper", pds, "--write-session-pds", pds, "--pretest", "PreTest.054" },
                out string stdout,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, "--write-session-pds");
            StringAssert.Contains(stderr, pds);
            Assert.AreEqual(marker, File.ReadAllText(pds));
            Assert.IsFalse(stdout.IndexOf("Wrote single-session", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_MissingCasper_FailsNamingPath()
        {
            string missing = Path.Combine(this.datasetDir, "no-such-casper.pds");

            int exit = RunMain(
                new[] { "--casper", missing, "--no-launch" },
                out _,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, missing);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_Explicit054_AttachesGazeHitsAndPostProcessWhenPresent()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string analysisRoot = Path.Combine(this.datasetDir, "Casper5.PreTest.054.Logigram1Analysis");
            WriteAnalysisCatalog(analysisRoot + ".pds", analysisRoot, "PreTest.054");
            string gazeRoot = Path.Combine(this.datasetDir, "Casper5.PreTest.054.Spike42GazeHits");
            string postRoot = Path.Combine(this.datasetDir, "Casper5.PreTest.054.PostProcess");
            WriteTinyStore(gazeRoot, "Spike42GazeHits", "Spike42.GazeHit");
            WriteTinyStore(postRoot, "PostProcess", "FullScreen");

            int exit = RunMain(
                new[] { "--casper", pds, "--pretest", "PreTest.054", "--no-launch" },
                out string stdout,
                out string stderr);

            Assert.AreEqual(0, exit, stderr + stdout);
            Dataset loaded = Dataset.Load(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds"));
            Assert.AreEqual("PreTest.054", loaded.Sessions[0].Name);
            Assert.IsTrue(
                loaded.Sessions[0].Partitions.Any(p =>
                    string.Equals(p.Name, "Spike42GazeHits", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, "Spike42GazeHits", StringComparison.OrdinalIgnoreCase)),
                stdout);
            Assert.IsTrue(
                loaded.Sessions[0].Partitions.Any(p =>
                    string.Equals(p.Name, "PostProcess", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(p.StoreName, "PostProcess", StringComparison.OrdinalIgnoreCase)),
                stdout);
            StringAssert.Contains(stdout, gazeRoot);
            StringAssert.Contains(stdout, postRoot);
            Assert.IsFalse(stdout.IndexOf("(none — run", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_NoLaunch_SoleNon081WithoutPreTest_UsesUnscopedDefaults()
        {
            string pds = this.WriteCasperPds("PreTest.054");
            string unscopedRoot = Path.Combine(this.datasetDir, "Casper5.Logigram1Analysis");
            WriteAnalysisCatalog(unscopedRoot + ".pds", unscopedRoot, "PreTest.054");

            int exit = RunMain(
                new[] { "--casper", pds, "--no-launch" },
                out string stdout,
                out string stderr);

            Assert.AreEqual(0, exit, stderr + stdout);
            Dataset loaded = Dataset.Load(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds"));
            Assert.AreEqual(1, loaded.Sessions.Count, stdout);
            Assert.AreEqual("PreTest.054", loaded.Sessions[0].Name);
            StringAssert.Contains(stdout, unscopedRoot);
            Assert.IsFalse(
                stdout.IndexOf("Casper5.PreTest.054.Logigram1Analysis", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(
                File.Exists(Path.Combine(this.datasetDir, "Casper5.PreTest.054.WithLogigram1.pds")));
        }

        [TestMethod]
        public void ProgramMain_WriteSessionPds_BareFlagWithoutPath_FailsAndDoesNotCombine()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string analysisRoot = Path.Combine(this.datasetDir, "Casper5.Logigram1Analysis");
            WriteAnalysisCatalog(analysisRoot + ".pds", analysisRoot, "PreTest.081");

            int exit = RunMain(
                new[] { "--casper", pds, "--write-session-pds" },
                out string stdout,
                out string stderr);

            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(stderr, "--write-session-pds");
            StringAssert.Contains(stderr, "requires a path");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
            Assert.IsFalse(stdout.IndexOf("Wrote combined dataset", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(stdout.IndexOf("Wrote single-session", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        [TestMethod]
        public void ProgramMain_PreTestAndWriteSessionPds_ValueStartingWithDashes_FailsLoud()
        {
            string pds = this.WriteCasperPds("PreTest.081", "PreTest.054");
            string analysisRoot = Path.Combine(this.datasetDir, "Casper5.Logigram1Analysis");
            WriteAnalysisCatalog(analysisRoot + ".pds", analysisRoot, "PreTest.081");

            int pretestExit = RunMain(
                new[] { "--casper", pds, "--pretest", "--no-launch" },
                out string pretestOut,
                out string pretestErr);
            Assert.AreNotEqual(0, pretestExit);
            StringAssert.Contains(pretestErr, "--pretest");
            StringAssert.Contains(pretestErr, "requires a value");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
            Assert.IsFalse(pretestOut.IndexOf("Wrote combined dataset", StringComparison.OrdinalIgnoreCase) >= 0);

            int writeExit = RunMain(
                new[] { "--casper", pds, "--write-session-pds", "--no-launch" },
                out string writeOut,
                out string writeErr);
            Assert.AreNotEqual(0, writeExit);
            StringAssert.Contains(writeErr, "--write-session-pds");
            StringAssert.Contains(writeErr, "requires a path");
            Assert.IsFalse(File.Exists(Path.Combine(this.datasetDir, "Casper5.WithLogigram1.pds")));
            Assert.IsFalse(writeOut.IndexOf("Wrote combined dataset", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.IsFalse(writeOut.IndexOf("Wrote single-session", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private string WriteCasperPds(params string[] sessionNames)
        {
            string pds = Path.Combine(this.datasetDir, "Casper5.pds");
            var dataset = new Dataset("Casper5", pds, autoSave: true);
            foreach (string name in sessionNames)
            {
                dataset.AddEmptySession(name);
            }

            dataset.Save();
            return pds;
        }
    }

#pragma warning restore SA1600
}
