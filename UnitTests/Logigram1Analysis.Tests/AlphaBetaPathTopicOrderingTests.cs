// <copyright file="AlphaBetaPathTopicOrderingTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1Analysis.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Logigram1Analysis;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using SAAC.Logigram1.Logic;

    /// <summary>
    /// ENTRY topic bag must be globally OT-ordered before the AlphaBeta FSM (mirrors Gamma ordering tests).
    /// </summary>
    [TestClass]
    public class AlphaBetaPathTopicOrderingTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 3, 20, 15, 51, 0, DateTimeKind.Utc);

        /// <summary>Later-arriving earlier OT comes first.</summary>
        [TestMethod]
        public void Order_LateArrivingEarlierSelect_ComesBeforeValidation()
        {
            var arrivals = new List<(AlphaBetaPathTopicEvent, DateTime)>
            {
                (Event("M1-Validation"), T0.AddSeconds(77)),
                (Event("Module status"), T0.AddSeconds(30)),
                (Event("Porte1 ouverture"), T0.AddSeconds(100)),
                (Event("M1-SelectModule"), T0.AddSeconds(50)),
            };

            IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> ordered =
                AlphaBetaPathTopicOrdering.Order(arrivals);

            CollectionAssert.AreEqual(
                new[] { "Module status", "M1-SelectModule", "M1-Validation", "Porte1 ouverture" },
                ordered.Select(o => o.Event.TopicName).ToArray());
            Assert.AreEqual(T0.AddSeconds(30), ordered[0].OriginatingTime);
        }

        /// <summary>Same-OT: Module before Validation; times strictly increasing.</summary>
        [TestMethod]
        public void Order_SameOriginatingTime_ModuleBeforeValidation_StrictlyIncreasing()
        {
            DateTime t = T0.AddSeconds(5);
            var arrivals = new List<(AlphaBetaPathTopicEvent, DateTime)>
            {
                (Event("M1-Validation"), t),
                (Event("Module status"), t),
                (Event("Porte1 ouverture"), t),
                (Event("M1-SelectModule"), t),
            };

            IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> ordered =
                AlphaBetaPathTopicOrdering.Order(arrivals);

            // Tie-rank: Porte → Module → Select/Validation (arrival order among rank 2).
            CollectionAssert.AreEqual(
                new[] { "Porte1 ouverture", "Module status", "M1-Validation", "M1-SelectModule" },
                ordered.Select(o => o.Event.TopicName).ToArray());
            Assert.IsTrue(
                ordered.ToList().FindIndex(o => o.Event.TopicName == "Module status")
                < ordered.ToList().FindIndex(o => o.Event.TopicName == "M1-Validation"),
                "Module status must precede Validation at the same OT.");
            for (int i = 1; i < ordered.Count; i++)
            {
                Assert.IsTrue(ordered[i].OriginatingTime > ordered[i - 1].OriginatingTime);
            }

            Assert.AreEqual(t, ordered[0].OriginatingTime);
            Assert.IsTrue(ordered[3].OriginatingTime - t <= TimeSpan.FromTicks(3));
        }

        /// <summary>Empty input yields an empty sequence; null is rejected.</summary>
        [TestMethod]
        public void Order_EmptyAndNull()
        {
            Assert.AreEqual(0, AlphaBetaPathTopicOrdering.Order(new List<(AlphaBetaPathTopicEvent, DateTime)>()).Count);
            Assert.ThrowsException<ArgumentNullException>(() => AlphaBetaPathTopicOrdering.Order(null));
        }

        private static AlphaBetaPathTopicEvent Event(string topic)
        {
            return new AlphaBetaPathTopicEvent(topic, new object());
        }
    }
}
