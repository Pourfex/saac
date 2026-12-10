// <copyright file="LayoutSelectionTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio.Tests
{
    using System;
    using System.IO;
    using System.Xml.Linq;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using OpenLogigramPsiStudio;

#pragma warning disable SA1600 // Elements should be documented — MSTest methods.

    [TestClass]
    public class LayoutSelectionTests
    {
        private string tempDocuments;

        [TestInitialize]
        public void SetUp()
        {
            this.tempDocuments = Path.Combine(
                Path.GetTempPath(),
                "OpenLayoutTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this.tempDocuments);
        }

        [TestCleanup]
        public void TearDown()
        {
            try
            {
                Directory.Delete(this.tempDocuments, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        [DataTestMethod]
        [DataRow("Logigram")]
        [DataRow("Other")]
        public void EnsureLayoutSelected_MissingLayout_WarnsWithFullExpectedPathWithoutClaimingSuccess(string layoutName)
        {
            string expectedPath = Path.GetFullPath(
                Path.Combine(this.tempDocuments, "PsiStudio", "Layouts", layoutName + ".plo"));

            bool selected = CaptureOutput(
                () => Program.EnsureLayoutSelected(layoutName, this.tempDocuments, "TestMachine"),
                out string output);

            Assert.IsFalse(selected);
            StringAssert.Contains(output, expectedPath);
            StringAssert.Contains(output, "Warning: layout '" + layoutName + "' not found");
            Assert.IsFalse(
                output.IndexOf("layout set to", StringComparison.OrdinalIgnoreCase) >= 0,
                "A missing layout must not produce the success message.");
        }

        [DataTestMethod]
        [DataRow("Logigram")]
        [DataRow("Other")]
        public void EnsureLayoutSelected_PresentLayout_UpdatesMostRecentlyUsedLayoutName(string layoutName)
        {
            string layoutsDirectory = Path.Combine(this.tempDocuments, "PsiStudio", "Layouts");
            Directory.CreateDirectory(layoutsDirectory);
            File.WriteAllText(Path.Combine(layoutsDirectory, layoutName + ".plo"), "{}");

            string settingsDirectory = Path.Combine(
                this.tempDocuments,
                "PsiStudio",
                "Settings",
                "TestMachine");
            Directory.CreateDirectory(settingsDirectory);
            string settingsPath = Path.Combine(settingsDirectory, "PsiStudioSettings.xml");
            new XDocument(new XElement("PsiStudioSettings")).Save(settingsPath);

            bool selected = CaptureOutput(
                () => Program.EnsureLayoutSelected(layoutName, this.tempDocuments, "TestMachine"),
                out string output);

            Assert.IsTrue(selected, output);
            Assert.AreEqual(
                layoutName,
                XDocument.Load(settingsPath).Root?.Element("MostRecentlyUsedLayoutName")?.Value);
            StringAssert.Contains(output, "PsiStudio layout set to '" + layoutName + "'.");
        }

        [TestMethod]
        public void EnsureLayoutSelected_PresentLayoutWithoutSettings_WarnsWithoutClaimingSuccess()
        {
            string layoutsDirectory = Path.Combine(this.tempDocuments, "PsiStudio", "Layouts");
            Directory.CreateDirectory(layoutsDirectory);
            File.WriteAllText(Path.Combine(layoutsDirectory, "Logigram.plo"), "{}");

            bool selected = CaptureOutput(
                () => Program.EnsureLayoutSelected("Logigram", this.tempDocuments, "TestMachine"),
                out string output);

            Assert.IsFalse(selected);
            StringAssert.Contains(output, "Warning: PsiStudioSettings.xml not found; cannot pre-select layout.");
            AssertNoSelectionClaim(output);
        }

        [TestMethod]
        public void EnsureLayoutSelected_NullDefaults_MissingLayoutWarnsUnderCurrentDocuments()
        {
            string layoutName = "Missing-" + Guid.NewGuid().ToString("N");
            string expectedPath = Path.GetFullPath(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "PsiStudio",
                    "Layouts",
                    layoutName + ".plo"));

            bool selected = CaptureOutput(
                () => Program.EnsureLayoutSelected(layoutName, null, null),
                out string output);

            Assert.IsFalse(selected);
            StringAssert.Contains(output, expectedPath);
            AssertNoSelectionClaim(output);
        }

        [TestMethod]
        public void EnsureLayoutSelected_NullMachineName_UsesEnvironmentMachineName()
        {
            string layoutsDirectory = Path.Combine(this.tempDocuments, "PsiStudio", "Layouts");
            Directory.CreateDirectory(layoutsDirectory);
            File.WriteAllText(Path.Combine(layoutsDirectory, "Logigram.plo"), "{}");

            string settingsDirectory = Path.Combine(
                this.tempDocuments,
                "PsiStudio",
                "Settings",
                Environment.MachineName);
            Directory.CreateDirectory(settingsDirectory);
            string settingsPath = Path.Combine(settingsDirectory, "PsiStudioSettings.xml");
            new XDocument(new XElement("PsiStudioSettings")).Save(settingsPath);

            bool selected = CaptureOutput(
                () => Program.EnsureLayoutSelected("Logigram", this.tempDocuments, null),
                out string output);

            Assert.IsTrue(selected, output);
            Assert.AreEqual(
                "Logigram",
                XDocument.Load(settingsPath).Root?.Element("MostRecentlyUsedLayoutName")?.Value);
        }

        private static void AssertNoSelectionClaim(string output)
        {
            Assert.IsFalse(
                output.IndexOf("layout set to", StringComparison.OrdinalIgnoreCase) >= 0,
                "A failed selection must not produce the success message.");
        }

        private static bool CaptureOutput(Func<bool> action, out string output)
        {
            TextWriter originalOut = Console.Out;
            var writer = new StringWriter();
            Console.SetOut(writer);
            try
            {
                return action();
            }
            finally
            {
                Console.SetOut(originalOut);
                output = writer.ToString();
                writer.Dispose();
            }
        }
    }

#pragma warning restore SA1600
}
