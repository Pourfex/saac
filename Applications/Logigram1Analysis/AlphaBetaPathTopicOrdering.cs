// <copyright file="AlphaBetaPathTopicOrdering.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1Analysis
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using SAAC.Logigram1.Logic;

    /// <summary>
    /// Merges per-topic importer deliveries of the AlphaBeta topic bag (entry + gaze + ObjectBound)
    /// into one globally originating-time-ordered sequence (mirrors <see cref="GammaPathTopicOrdering"/>;
    /// does not edit it).
    /// </summary>
    public static class AlphaBetaPathTopicOrdering
    {
        /// <summary>
        /// Orders arrivals by originating time (ties: doors/ObjectBound, then GazeHead, then Module status,
        /// then Select/Validation, then arrival order) and makes the times strictly increasing.
        /// </summary>
        /// <param name="arrivals">Topic hits in arbitrary arrival order with their store originating times.</param>
        /// <returns>The same hits, strictly increasing in originating time.</returns>
        public static IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> Order(
            IEnumerable<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> arrivals)
        {
            if (arrivals == null)
            {
                throw new ArgumentNullException(nameof(arrivals));
            }

            var ordered = arrivals
                .Select((arrival, index) => (arrival.Event, arrival.OriginatingTime, Index: index))
                .OrderBy(item => item.OriginatingTime)
                .ThenBy(item => TieRank(item.Event.TopicName))
                .ThenBy(item => item.Index)
                .ToList();

            var result = new List<(AlphaBetaPathTopicEvent, DateTime)>(ordered.Count);
            DateTime last = DateTime.MinValue;
            foreach (var item in ordered)
            {
                DateTime time = item.OriginatingTime;
                if (time <= last)
                {
                    time = last.AddTicks(1);
                }

                last = time;
                result.Add((item.Event, time));
            }

            return result;
        }

        private static int TieRank(string topicName)
        {
            switch (topicName)
            {
                case "1-GazeHeadOrientation":
                case "2-GazeHeadOrientation":
                    // After ObjectBound so same-OT bounds are cached before the raycast sample.
                    return 1;

                case "Module status":
                    return 2;

                case "M1-SelectModule":
                case "M2-SelectModule":
                case "M1-Validation":
                case "M2-Validation":
                    return 3;

                case Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic:
                    // Flush after all real topics at the same OT.
                    return 4;

                case Logigram1AlphaBetaPathUnit.IdlePrimeTopic:
                    // Idle before doors/ObjectBound at the same Spawn OT.
                    return -1;

                default:
                    // Porte / ObjectBound: latest-known state, applied first.
                    return 0;
            }
        }
    }
}
