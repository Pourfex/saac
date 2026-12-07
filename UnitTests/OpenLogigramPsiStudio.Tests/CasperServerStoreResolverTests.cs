// <copyright file="CasperServerStoreResolverTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using OpenLogigramPsiStudio;

#pragma warning disable SA1600 // Elements should be documented — MSTest methods.

    /// <summary>
    /// Story 5.1 Decision B: explicit PreTest, prefer PreTest.081, else sole Server, else fail loud.
    /// </summary>
    [TestClass]
    public class CasperServerStoreResolverTests
    {
        private string tempRoot;
        private string datasetDir;

        private static CasperServerStoreResolver.ServerPartitionCandidate Candidate(string session, string storePath)
        {
            return new CasperServerStoreResolver.ServerPartitionCandidate
            {
                SessionName = session,
                StorePath = storePath,
            };
        }

        private static string BuildCasper5StylePds()
        {
            return @"{
  ""Name"": ""Casper5"",
  ""Sessions"": [
    {
      ""Name"": ""PreTest.081"",
      ""Partitions"": [
        {
          ""$type"": ""Microsoft.Psi.Data.Partition`1[[Microsoft.Psi.Data.PsiStoreStreamReader, Microsoft.Psi]], Microsoft.Psi.Data"",
          ""Name"": ""Server"",
          ""StoreName"": ""Server"",
          ""StorePath"": ""PreTest.081\\Server.0000"",
          ""StreamReaderTypeName"": ""Microsoft.Psi.Data.PsiStoreStreamReader, Microsoft.Psi, Version=0.19.100.1, Culture=neutral, PublicKeyToken=null""
        }
      ]
    },
    {
      ""Name"": ""PreTest.054"",
      ""Partitions"": [
        {
          ""$type"": ""Microsoft.Psi.Data.Partition`1[[Microsoft.Psi.Data.PsiStoreStreamReader, Microsoft.Psi]], Microsoft.Psi.Data"",
          ""Name"": ""Server"",
          ""StoreName"": ""Server"",
          ""StorePath"": ""PreTest.054\\Server.0000"",
          ""StreamReaderTypeName"": ""Microsoft.Psi.Data.PsiStoreStreamReader, Microsoft.Psi, Version=0.19.100.1, Culture=neutral, PublicKeyToken=null""
        }
      ]
    }
  ]
}";
        }

        [TestInitialize]
        public void SetUp()
        {
            this.tempRoot = Path.Combine(Path.GetTempPath(), "CasperServerStoreResolverTests-" + Guid.NewGuid().ToString("N"));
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
        }

        [TestMethod]
        public void SoleServer_ResolvesThatPreTestFolder()
        {
            string preTest = this.MakePreTestWithServer("PreTest.054");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.054", @"PreTest.054\Server.0000"),
            };

            string resolved = CasperServerStoreResolver.ResolvePreTestFolder(this.datasetDir, partitions);

            Assert.AreEqual(Path.GetFullPath(preTest), resolved);
        }

        [TestMethod]
        public void MultiServer_DefaultPrefersPreTest081()
        {
            string pre081 = this.MakePreTestWithServer("PreTest.081");
            this.MakePreTestWithServer("PreTest.054");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
                Candidate("PreTest.054", @"PreTest.054\Server.0000"),
            };

            string resolved = CasperServerStoreResolver.ResolvePreTestFolder(this.datasetDir, partitions);

            Assert.AreEqual(Path.GetFullPath(pre081), resolved);
        }

        [TestMethod]
        public void MultiServer_ExplicitPreTest054_Resolves054()
        {
            this.MakePreTestWithServer("PreTest.081");
            string pre054 = this.MakePreTestWithServer("PreTest.054");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
                Candidate("PreTest.054", @"PreTest.054\Server.0000"),
            };

            string resolved = CasperServerStoreResolver.ResolvePreTestFolder(
                this.datasetDir, partitions, explicitPreTest: "PreTest.054");

            Assert.AreEqual(Path.GetFullPath(pre054), resolved);
        }

        [TestMethod]
        public void MissingPreTestPath_FailsWithAttemptedPath_NoFallbackTo081()
        {
            // .081 exists on disk; explicit .099 does not — must not fall back.
            this.MakePreTestWithServer("PreTest.081");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
                Candidate("PreTest.099", @"PreTest.099\Server.0000"),
            };

            try
            {
                CasperServerStoreResolver.ResolvePreTestFolder(
                    this.datasetDir, partitions, explicitPreTest: "PreTest.099");
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "PreTest.099");
                StringAssert.Contains(ex.Message, Path.Combine(this.datasetDir, "PreTest.099"));
                StringAssert.Contains(ex.Message, "No fallback to PreTest.081");
                Assert.IsFalse(
                    ex.Message.IndexOf("resolved to PreTest.081", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        [TestMethod]
        public void DefaultDevelopPreTest081_StillResolves()
        {
            string pre081 = this.MakePreTestWithServer("PreTest.081");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
            };

            string resolved = CasperServerStoreResolver.ResolvePreTestFolder(this.datasetDir, partitions);

            Assert.AreEqual(Path.GetFullPath(pre081), resolved);
        }

        [TestMethod]
        public void MultiServer_No081_FailsAskingForExplicitPreTest()
        {
            this.MakePreTestWithServer("PreTest.054");
            this.MakePreTestWithServer("PreTest.012");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.054", @"PreTest.054\Server.0000"),
                Candidate("PreTest.012", @"PreTest.012\Server.0000"),
            };

            try
            {
                CasperServerStoreResolver.ResolvePreTestFolder(this.datasetDir, partitions);
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "Multiple Server partitions");
                StringAssert.Contains(ex.Message, "-PreTest");
                StringAssert.Contains(ex.Message, "PreTest.054");
                StringAssert.Contains(ex.Message, "PreTest.012");
            }
        }

        [TestMethod]
        public void ExplicitOverride_MissingFolder_IncludesPath_NoFallback()
        {
            this.MakePreTestWithServer("PreTest.081");

            // Partition points at .054 but folder was never created.
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
                Candidate("PreTest.054", @"PreTest.054\Server.0000"),
            };

            try
            {
                CasperServerStoreResolver.ResolvePreTestFolder(
                    this.datasetDir, partitions, explicitPreTest: "PreTest.054");
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, Path.Combine(this.datasetDir, "PreTest.054"));
                StringAssert.Contains(ex.Message, "No fallback to PreTest.081");
            }
        }

        [TestMethod]
        public void ResolveFromDataset_Casper5StylePds_Prefers081()
        {
            string pre081 = this.MakePreTestWithServer("PreTest.081");
            this.MakePreTestWithServer("PreTest.054");
            string pds = Path.Combine(this.datasetDir, "Casper5.pds");
            File.WriteAllText(pds, BuildCasper5StylePds());

            string resolved = CasperServerStoreResolver.ResolvePreTestFolderFromDataset(pds);

            Assert.AreEqual(Path.GetFullPath(pre081), resolved);
        }

        [TestMethod]
        public void ResolveFromDataset_Explicit054()
        {
            this.MakePreTestWithServer("PreTest.081");
            string pre054 = this.MakePreTestWithServer("PreTest.054");
            string pds = Path.Combine(this.datasetDir, "Casper5.pds");
            File.WriteAllText(pds, BuildCasper5StylePds());

            string resolved = CasperServerStoreResolver.ResolvePreTestFolderFromDataset(pds, "PreTest.054");

            Assert.AreEqual(Path.GetFullPath(pre054), resolved);
        }

        [TestMethod]
        public void ResolveSessionName_DefaultPrefers081()
        {
            string name = CasperServerStoreResolver.ResolveSessionName(
                new[] { "PreTest.081", "PreTest.054" });

            Assert.AreEqual("PreTest.081", name);
        }

        [TestMethod]
        public void ResolveSessionName_Explicit054()
        {
            string name = CasperServerStoreResolver.ResolveSessionName(
                new[] { "PreTest.081", "PreTest.054" },
                explicitPreTest: "PreTest.054");

            Assert.AreEqual("PreTest.054", name);
        }

        [TestMethod]
        public void ResolveSessionName_Unknown_NoFallbackTo081()
        {
            try
            {
                CasperServerStoreResolver.ResolveSessionName(
                    new[] { "PreTest.081", "PreTest.054" },
                    explicitPreTest: "PreTest.999");
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "PreTest.999");
                StringAssert.Contains(ex.Message, "No fallback to PreTest.081");
            }
        }

        [TestMethod]
        public void ProgramMain_ResolveServerRoot_DefaultAndExplicit054()
        {
            string pre081 = this.MakePreTestWithServer("PreTest.081");
            string pre054 = this.MakePreTestWithServer("PreTest.054");
            string pds = Path.Combine(this.datasetDir, "Casper5.pds");
            File.WriteAllText(pds, BuildCasper5StylePds());

            TextWriter originalOut = Console.Out;
            try
            {
                using (var stdout = new StringWriter())
                {
                    Console.SetOut(stdout);
                    int exit = Program.Main(new[] { "--resolve-server-root", "--casper", pds });
                    Assert.AreEqual(0, exit);
                    Assert.AreEqual(Path.GetFullPath(pre081), stdout.ToString().Trim());
                }

                using (var stdout = new StringWriter())
                {
                    Console.SetOut(stdout);
                    int exit = Program.Main(new[]
                    {
                        "--resolve-server-root", "--casper", pds, "--pretest", "PreTest.054",
                    });
                    Assert.AreEqual(0, exit);
                    Assert.AreEqual(Path.GetFullPath(pre054), stdout.ToString().Trim());
                }
            }
            finally
            {
                Console.SetOut(originalOut);
            }
        }

        [TestMethod]
        public void ExplicitPreTest999_Only081Candidates_NoMatchingPartition_NoFallback()
        {
            this.MakePreTestWithServer("PreTest.081");
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
            };

            try
            {
                CasperServerStoreResolver.ResolvePreTestFolder(
                    this.datasetDir, partitions, explicitPreTest: "PreTest.999");
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "No matching Server partition");
                StringAssert.Contains(ex.Message, "no fallback to PreTest.081");
                StringAssert.Contains(ex.Message, "PreTest.999");
            }
        }

        [TestMethod]
        public void PreTestFolderExistsWithoutServerStore_ThrowsServerStar_NoFallback()
        {
            string pre081 = Path.Combine(this.datasetDir, "PreTest.081");
            Directory.CreateDirectory(pre081);
            var partitions = new List<CasperServerStoreResolver.ServerPartitionCandidate>
            {
                Candidate("PreTest.081", @"PreTest.081\Server.0000"),
            };

            try
            {
                CasperServerStoreResolver.ResolvePreTestFolder(this.datasetDir, partitions);
                Assert.Fail("Expected InvalidOperationException");
            }
            catch (InvalidOperationException ex)
            {
                StringAssert.Contains(ex.Message, "Server.*");
                StringAssert.Contains(ex.Message, "No fallback to PreTest.081");
                StringAssert.Contains(ex.Message, pre081);
            }
        }

        private string MakePreTestWithServer(string preTestName)
        {
            string preTest = Path.Combine(this.datasetDir, preTestName);
            Directory.CreateDirectory(Path.Combine(preTest, "Server.0000"));
            return preTest;
        }
    }

#pragma warning restore SA1600
}
