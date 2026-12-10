// <copyright file="LayoutPackTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// </copyright>

namespace OpenLogigramPsiStudio.Tests
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Web.Script.Serialization;
    using Microsoft.VisualStudio.TestTools.UnitTesting;

#pragma warning disable SA1600 // Elements should be documented — MSTest methods.

    [TestClass]
    public class LayoutPackTests
    {
        [TestMethod]
        public void LogigramLayoutPack_IsValidJsonWithOneAutoGraphAndOneEventFeed()
        {
            string layout = File.ReadAllText(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logigram.plo"));

            Assert.IsNotNull(new JavaScriptSerializer().DeserializeObject(layout), "Layout must be valid JSON.");
            Assert.AreEqual(
                1,
                Count(layout, "SAAC.Visualizations.LogigramGraphVisualizationObject, Visualizations"),
                "The shipped pack must contain exactly one Logigram Graph.");
            Assert.AreEqual(
                1,
                Count(layout, "SAAC.Visualizations.EventFeedVisualizationObject, Visualizations"),
                "The shipped pack must contain exactly one Event Feed.");
            StringAssert.Contains(layout, "\"FollowCursorBattery\":true");
            StringAssert.Contains(layout, "\"PartitionName\":\"Logigram1Analysis\"");
            StringAssert.Contains(layout, "\"SourceStreamName\":\"Logigram1.State\"");
            StringAssert.Contains(layout, "\"PartitionName\":\"Server\"");
            StringAssert.Contains(layout, "\"SourceStreamName\":\"Module status\"");
        }

        [TestMethod]
        public void LayoutPackDocumentation_ExplainsInstallSaveOncePanelsAndAdditionalAssembly()
        {
            string readme = File.ReadAllText(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LayoutPackREADME.md"));

            StringAssert.Contains(readme, @"Documents\PsiStudio\Layouts\Logigram.plo");
            StringAssert.Contains(
                readme,
                @"build\bin\Components\Visualizations\x64\Debug\net48\Visualizations.dll");
            StringAssert.Contains(readme, "one **Logigram Graph**");
            StringAssert.Contains(readme, "one **Event Feed**");
            StringAssert.Contains(readme, "Save-once fallback");
            StringAssert.Contains(readme, "`-Layout` / `--layout`");
        }

        private static int Count(string value, string expected) =>
            Regex.Matches(value, Regex.Escape(expected), RegexOptions.CultureInvariant).Count;
    }

#pragma warning restore SA1600
}
