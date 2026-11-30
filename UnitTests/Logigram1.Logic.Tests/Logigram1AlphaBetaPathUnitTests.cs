// <copyright file="Logigram1AlphaBetaPathUnitTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1.Logic.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;
    using Microsoft.Psi;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using SAAC.Logigram1;
    using SAAC.Logigram1.Logic;

    /// <summary>
    /// I/O matrix for <see cref="Logigram1AlphaBetaPathUnit"/> Idle, entry, gaze, post-gaze door exits,
    /// Press-same Validation×3 / same-select → Alpha, Press-same → Press-different,
    /// Press-different → Beta, and Press-different no-Beta door → Idle or gaze re-arm (stories 4.3–4.11).
    /// </summary>
    [TestClass]
    [DoNotParallelize]
    public class Logigram1AlphaBetaPathUnitTests
    {
        private static int startSequence;

        private static DateTime UniqueStart()
        {
            int n = System.Threading.Interlocked.Increment(ref startSequence);
            return new DateTime(2026, 10, 30, 8, 0, 0, DateTimeKind.Utc).AddHours(n);
        }

        [TestMethod]
        public void AlphaBetaPath_UnitId_IsLogigram1AlphaBetaPath()
        {
            Assert.AreEqual("Logigram1.AlphaBetaPath", Logigram1AlphaBetaPathUnit.UnitId);
        }

        [TestMethod]
        public void AlphaBetaPath_StatusPrefixes_UseAbLabel()
        {
            Assert.AreEqual("ab-idle:", Logigram1AlphaBetaPathUnit.IdleStatusPrefix);
            Assert.AreEqual("ab-entry:", Logigram1AlphaBetaPathUnit.EntryStatusPrefix);
            Assert.AreEqual("ab-gazed:", Logigram1AlphaBetaPathUnit.GazedStatusPrefix);
            Assert.AreEqual("ab-not-gazed:", Logigram1AlphaBetaPathUnit.NotGazedStatusPrefix);
            Assert.AreEqual("ab-press-same:", Logigram1AlphaBetaPathUnit.PressSameStatusPrefix);
            Assert.AreEqual("ab-press-different:", Logigram1AlphaBetaPathUnit.PressDifferentStatusPrefix);
            Assert.AreEqual(38587, Logigram1AlphaBetaPathUnit.CreationMs);
            Assert.AreEqual(2000, Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            Assert.AreEqual(2000, Logigram1AlphaBetaPathUnit.SelectPairMs);
            Assert.AreEqual(10000, Logigram1AlphaBetaPathUnit.AlphaWindowMs);
            Assert.AreEqual(3000, Logigram1AlphaBetaPathUnit.GazeWindowMs);
            Assert.AreEqual(250, Logigram1AlphaBetaPathUnit.GazeDwellMs);
            Assert.AreEqual(0.0f, Logigram1AlphaBetaPathUnit.RaycastRadiusM);
            Assert.AreEqual(3.0f, Logigram1AlphaBetaPathUnit.RaycastMaxDistanceM);
        }

        [TestMethod]
        public void IdlePrime_EmitsStampedAbIdle_ForBothPersonsPerBattery()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (11, start, start.AddSeconds(10)) };

            using (Pipeline pipeline = Pipeline.Create(nameof(this.IdlePrime_EmitsStampedAbIdle_ForBothPersonsPerBattery)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(ev => evidence.Add(CloneEvidence(ev)));

                Generators.Sequence(pipeline, new[] { (true, start) })
                    .PipeTo(unit.AddIdlePrimeInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(2, unit.IdleEmitCount);
                Assert.AreEqual(2, unit.StateEmitCount);
                Assert.AreEqual(2, unit.EvidenceEmitCount);
            }

            Assert.AreEqual(2, states.Count);
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 11
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 11
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && (s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)
                    || s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)
                    || s.Status.StartsWith("node-1:", StringComparison.Ordinal))));
            Assert.AreEqual(2, evidence.Count);
        }

        [TestMethod]
        public void ResolveBatteryId_OutsideScopes_ReturnsZero()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (9, start, start.AddSeconds(5)) };

            using (Pipeline pipeline = Pipeline.Create(nameof(this.ResolveBatteryId_OutsideScopes_ReturnsZero)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                Assert.AreEqual(9, unit.ResolveBatteryId(start.AddSeconds(1)));
                Assert.AreEqual(0, unit.ResolveBatteryId(start.AddSeconds(10)));
                Assert.AreEqual(0, unit.ResolveBatteryId(start.AddSeconds(-1)));
            }
        }

        [TestMethod]
        public void IdlePrime_IsIdempotent_SecondPrimeDoesNotReEmit()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (3, start, start.AddSeconds(5)) };

            using (Pipeline pipeline = Pipeline.Create(nameof(this.IdlePrime_IsIdempotent_SecondPrimeDoesNotReEmit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new[]
                        {
                            (true, start),
                            (true, start.AddSeconds(1)),
                        })
                    .PipeTo(unit.AddIdlePrimeInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(2, unit.IdleEmitCount);
                Assert.AreEqual(2, unit.StateEmitCount);
            }
        }

        /// <summary>
        /// Multi-battery Idle primes on the ordered stream must not OT-bump an earlier battery's ab-entry.
        /// </summary>
        [TestMethod]
        public void Entry_AfterPerBatteryIdlePrimes_KeepsEntryOtInsideEarlierBattery()
        {
            var states = new List<(LogigramState State, DateTime Ot)>();
            DateTime start = UniqueStart();
            DateTime battery0End = start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000);
            DateTime battery1Start = start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000);
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (40, start, battery0End),
                (41, battery1Start, battery1Start.AddSeconds(30)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastGaze = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_AfterPerBatteryIdlePrimes_KeepsEntryOtInsideEarlierBattery)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do((state, envelope) => states.Add((CloneState(state), envelope.OriginatingTime)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.IdlePrimeTopic, 40), start),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastGaze),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.IdlePrimeTopic, 41), battery1Start),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }

            var entry = states.Find(s =>
                s.State.BatteryId == 40
                && s.State.PersonId == 1
                && s.State.Status != null
                && s.State.Status.StartsWith("ab-entry:", StringComparison.Ordinal));
            Assert.IsNotNull(entry.State, "Battery 40 should emit ab-entry.");
            Assert.IsTrue(
                entry.Ot <= battery1Start,
                $"Entry OT {entry.Ot:o} must stay at/before later battery Idle prime {battery1Start:o}, not OT-bump past it.");
            Assert.IsTrue(
                (entry.Ot - entryTime).Duration() <= TimeSpan.FromTicks(2),
                $"Entry OT {entry.Ot:o} should be Validation+EntryNoCreateMs {entryTime:o}.");
        }

        [TestMethod]
        public void OrderedTopicInput_AcceptsEntryTopics_WithoutOutcomes()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (1, start, start.AddSeconds(5)) };

            using (Pipeline pipeline = Pipeline.Create(nameof(this.OrderedTopicInput_AcceptsEntryTopics_WithoutOutcomes)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), start.AddSeconds(1)),
                            (new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(1, "OK")), start.AddSeconds(2)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(2, unit.TopicHitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.StateEmitCount);
            }
        }

        [TestMethod]
        public void OrderedTopicInput_UnsupportedTopic_FailsLoudWithTopicName()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (1, start, start.AddSeconds(5)) };
            Exception caught = null;

            using (Pipeline pipeline = Pipeline.Create(nameof(this.OrderedTopicInput_UnsupportedTopic_FailsLoudWithTopicName)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("Gaze", new ValueTuple<int, bool, string>(1, true, "Door")), start.AddSeconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                try
                {
                    pipeline.Run(ReplayDescriptor.ReplayAll);
                }
                catch (Exception exception)
                {
                    caught = exception;
                }
            }

            Assert.IsNotNull(caught, "Unsupported topic must fail loud.");
            string message = FlattenExceptionMessage(caught);
            StringAssert.Contains(message, "Gaze");
            StringAssert.Contains(message, "Unsupported AlphaBetaPath topic");
        }

        [TestMethod]
        public void Entry_NoCreateWithinCreationMs_EmitsAbEntry_WithBaseline()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            // Scope must cover Validation + EntryNoCreateMs emit time.
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (7, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = start.AddSeconds(1).AddMilliseconds(500);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastGazeWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_NoCreateWithinCreationMs_EmitsAbEntry_WithBaseline)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(pipeline, new[] { (true, start) })
                    .PipeTo(unit.AddIdlePrimeInput());

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), selectTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            // Non-door pacemaker: Porte closed would Idle-exit Not-gazed and clear baseline.
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastGazeWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(7, personId: 1));
                Assert.IsNull(unit.TryGetBaselineSelectModule(7, personId: 2));
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 7
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.PersonId == 2
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_CreateInWindow_StaysIdle_NoEntryState()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (8, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime moduleInWindow = validationTime.AddMilliseconds(1000);
            DateTime pastDeadline = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_CreateInWindow_StaysIdle_NoEntryState)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(pipeline, new[] { (true, start) })
                    .PipeTo(unit.AddIdlePrimeInput());

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(42, "OK")), moduleInWindow),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, System.Numerics.Vector3>(false, default)), pastDeadline),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), pastDeadline.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.EntryEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(8, personId: 1));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_NewModuleJustAfterCreationMs_StillEnters()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (9, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime moduleAfterWindow = entryTime.AddMilliseconds(1);
            DateTime pastGazeWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_NewModuleJustAfterCreationMs_StillEnters)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(99, "OK")), moduleAfterWindow),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastGazeWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_EmptyBaseline_StillEmitsAbEntry()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (10, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_EmptyBaseline_StillEmitsAbEntry)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(string.Empty, unit.TryGetBaselineSelectModule(10, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_WrongSideValidation_DoesNotEnterOtherPerson()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (11, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_WrongSideValidation_DoesNotEnterOtherPerson)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_SelectOutsidePairWindow_BaselineEmpty()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (12, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = selectTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_SelectOutsidePairWindow_BaselineEmpty)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "12V"), selectTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(string.Empty, unit.TryGetBaselineSelectModule(12, personId: 1));
            }
        }

        [TestMethod]
        public void Entry_AlreadySeenModuleId_DoesNotCancel()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (13, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime moduleFirst = start.AddMilliseconds(100);
            DateTime validationTime = start.AddSeconds(1);
            DateTime moduleAgain = validationTime.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_AlreadySeenModuleId_DoesNotCancel)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(5, "OK")), moduleFirst),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(5, "OK")), moduleAgain),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), moduleAgain.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_FalseValidation_Flush_NoAbEntry()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (14, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_FalseValidation_Flush_NoAbEntry)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(pipeline, new[] { (true, start) })
                    .PipeTo(unit.AddIdlePrimeInput());

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", false), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.EntryEmitCount);
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Entry_SecondValidationAfterEntry_DoesNotReEmit()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (15, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime pastDeadline = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 1);
            DateTime secondValidation = pastDeadline.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_SecondValidationAfterEntry_DoesNotReEmit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, System.Numerics.Vector3>(false, default)), pastDeadline),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), secondValidation),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), secondValidation.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }
        }

        [TestMethod]
        public void Entry_LateSelectWithinPairMs_SetsBaseline()
        {
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (16, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime lateSelect = validationTime.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_LateSelectWithinPairMs_SetsBaseline)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(_ => { });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "24V"), lateSelect),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), lateSelect.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual("24V", unit.TryGetBaselineSelectModule(16, personId: 1));
            }
        }

        [TestMethod]
        public void Entry_StateOriginatingTime_EqualsValidationPlusCreationMs()
        {
            var entryTimes = new List<DateTime>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (17, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(2);
            DateTime expectedEntry = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Entry_StateOriginatingTime_EqualsValidationPlusCreationMs)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do((state, envelope) =>
                {
                    if (state.Status != null
                        && state.Status.StartsWith(Logigram1AlphaBetaPathUnit.EntryStatusPrefix, StringComparison.Ordinal))
                    {
                        entryTimes.Add(envelope.OriginatingTime);
                    }
                });
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
            }

            Assert.AreEqual(1, entryTimes.Count);
            DateTime actual = entryTimes[0];
            Assert.IsTrue(
                actual == expectedEntry || actual == expectedEntry.AddTicks(1),
                $"Entry OT {actual:o} should equal Validation+EntryNoCreateMs {expectedEntry:o} (tick bump only on collision).");
            Assert.IsTrue(actual >= expectedEntry);
            Assert.IsTrue((actual - expectedEntry) <= TimeSpan.FromTicks(1));
        }

        [TestMethod]
        public void Gaze_CumulativeDwellOnSameSide_EmitsAbGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (30, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime boundsTime = start.AddMilliseconds(100);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_CumulativeDwellOnSameSide_EmitsAbGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(0, unit.NotGazedEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 30
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_WindowEndsWithoutDwell_EmitsAbNotGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (31, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_WindowEndsWithoutDwell_EmitsAbNotGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_WrongSideHits_DoNotCreditDwell()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (32, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_WrongSideHits_DoNotCreditDwell)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            // Generateur2 only — ray from Person1 would hit if same-side label check were wrong.
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), entryTime.AddMilliseconds(100)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_TrailingDeadlineCredit_EmitsAbGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (34, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            // Single hit leaves DwellMs at 0 (< GazeDwellMs); trailing credit through Deadline crosses threshold.
            DateTime hitTime = entryTime.AddMilliseconds(100);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_TrailingDeadlineCredit_EmitsAbGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), hitTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(0, unit.NotGazedEmitCount);
                // Post-Gazed Porte(false) is a real Idle exit (no longer a gaze-only pacemaker).
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 34
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 34
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_Person2_Flush_EmitsAbNotGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (35, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_Person2_Flush_EmitsAbNotGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.NotGazedEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 35
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_Person2_CumulativeDwell_EmitsAbGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (36, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_Person2_CumulativeDwell_EmitsAbGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(0, unit.NotGazedEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 36
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gaze_FlushWhileWindowOpen_EmitsAbNotGazed()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (33, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gaze_FlushWhileWindowOpen_EmitsAbNotGazed)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true), validationTime.AddMilliseconds(1)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.NotGazedEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_SameSideDoorClosed_EmitsAbIdle_ClearsCycle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (50, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime doorClosed = gazeB.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_SameSideDoorClosed_EmitsAbIdle_ClearsCycle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(50, personId: 1), "Idle clears cycle baseline.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 50
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 50
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_SameSideDoorOpen_EmitsAbPressSame_KeepsCycle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (51, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = start.AddSeconds(1).AddMilliseconds(500);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime doorOpen = gazeB.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_SameSideDoorOpen_EmitsAbPressSame_KeepsCycle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), selectTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(51, personId: 1), "Press-same keeps cycle baseline.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 51
                && s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_DoorCacheKnownClosedAtEmit_RoutesIdleAtGazedOt()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (52, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime boundsTime = start.AddMilliseconds(50);
            DateTime doorClosed = start.AddMilliseconds(100);
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_DoorCacheKnownClosedAtEmit_RoutesIdleAtGazedOt)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_WrongSideDoor_NoExit()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (53, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime porte2 = gazeB.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_WrongSideDoor_NoExit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(false, default)), porte2),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && (s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)
                    || s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal))));
        }

        [TestMethod]
        public void Gazed_Person2_SameSideDoorClosed_EmitsAbIdle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (55, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime doorClosed = gazeB.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_Person2_SameSideDoorClosed_EmitsAbIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 55
                && s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 55
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_Person2_SameSideDoorOpen_EmitsAbPressSame()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (56, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime doorOpen = gazeB.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_Person2_SameSideDoorOpen_EmitsAbPressSame)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 56
                && s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void Gazed_DoorClosedIdle_AllowsLaterValidationReEntry()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (57, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 20000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            DateTime doorClosed = gazeB.AddMilliseconds(50);
            DateTime reValidation = doorClosed.AddMilliseconds(500);
            DateTime pastSecondGaze = reValidation
                .AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs)
                .AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_DoorClosedIdle_AllowsLaterValidationReEntry)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), reValidation),
                            // Second cycle has no dwell → Not-gazed; closed door cache still routes Idle (LATEST_AT_NODE).
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastSecondGaze),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(2, unit.EntryEmitCount, "Cycle Idle must allow a later Validation to re-enter.");
                Assert.AreEqual(2, unit.IdleEmitCount, "Second Not-gazed inherits closed door cache → Idle.");
            }

            Assert.AreEqual(
                2,
                states.FindAll(s =>
                    s.PersonId == 1
                    && s.BatteryId == 57
                    && s.Status != null
                    && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count);
        }

        [TestMethod]
        public void Gazed_DoorCacheOverwrite_LatestWinsAtEmit()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (58, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime boundsTime = start.AddMilliseconds(50);
            DateTime doorOpen = start.AddMilliseconds(100);
            DateTime doorClosed = start.AddMilliseconds(150);
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_DoorCacheOverwrite_LatestWinsAtEmit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount, "Latest Porte closed must win over earlier open at Gazed emit.");
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_SameSideDoorClosed_EmitsAbIdle_ClearsCycle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (54, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = start.AddSeconds(1).AddMilliseconds(500);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime doorClosed = pastWindow.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_SameSideDoorClosed_EmitsAbIdle_ClearsCycle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), selectTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(54, personId: 1), "Idle clears cycle baseline.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 54
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 54
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_SameSideDoorOpen_EmitsAbPressSame_KeepsCycle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (59, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = start.AddSeconds(1).AddMilliseconds(500);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            // Non-door pacemaker past gaze window so Not-gazed latches without consuming a Porte sample.
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime doorOpen = pastWindow.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_SameSideDoorOpen_EmitsAbPressSame_KeepsCycle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), selectTime),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(0, unit.GazedEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(59, personId: 1), "Press-same keeps cycle baseline.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.BatteryId == 59
                && s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_DoorCacheKnownClosedAtEmit_RoutesIdleAtNotGazedOt()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (60, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime boundsTime = start.AddMilliseconds(50);
            DateTime doorClosed = start.AddMilliseconds(100);
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_DoorCacheKnownClosedAtEmit_RoutesIdleAtNotGazedOt)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_DoorCacheKnownOpenAtEmit_RoutesPressSameAtNotGazedOt()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (64, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime boundsTime = start.AddMilliseconds(50);
            DateTime doorOpen = start.AddMilliseconds(100);
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_DoorCacheKnownOpenAtEmit_RoutesPressSameAtNotGazedOt)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_DoorCacheOverwrite_LatestWinsAtEmit()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (65, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime boundsTime = start.AddMilliseconds(50);
            DateTime doorOpen = start.AddMilliseconds(100);
            DateTime doorClosed = start.AddMilliseconds(150);
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_DoorCacheOverwrite_LatestWinsAtEmit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), boundsTime),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount, "Latest Porte closed must win over earlier open at Not-gazed emit.");
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_WrongSideDoor_NoExit()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (61, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime porte2 = pastWindow.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_WrongSideDoor_NoExit)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(false, default)), porte2),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && (s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)
                    || s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal))));
        }

        [TestMethod]
        public void NotGazed_Person2_SameSideDoorClosed_EmitsAbIdle()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (66, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime doorClosed = pastWindow.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_Person2_SameSideDoorClosed_EmitsAbIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 66
                && s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)));
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 66
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_Person2_SameSideDoorOpen_EmitsAbPressSame()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (62, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime doorOpen = pastWindow.AddMilliseconds(50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_Person2_SameSideDoorOpen_EmitsAbPressSame)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur2", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M2-Validation", true), validationTime),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (GazeHead("2-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastWindow),
                            (new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpen),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
            }

            Assert.IsTrue(states.Exists(s =>
                s.PersonId == 2
                && s.BatteryId == 62
                && s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
        }

        [TestMethod]
        public void NotGazed_DoorClosedIdle_AllowsLaterValidationReEntry()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (63, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 20000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime pastWindow = entryTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);
            DateTime reValidation = pastWindow.AddMilliseconds(500);
            DateTime pastSecondGaze = reValidation
                .AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs)
                .AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.NotGazed_DoorClosedIdle_AllowsLaterValidationReEntry)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                unit.StateOut.Do(state => states.Add(CloneState(state)));
                unit.EvidenceOut.Do(_ => { });

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), start.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), entryTime.AddMilliseconds(50)),
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), pastWindow),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), reValidation),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: false), pastSecondGaze),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(2, unit.EntryEmitCount, "Cycle Idle must allow a later Validation to re-enter.");
                Assert.AreEqual(2, unit.IdleEmitCount, "Second Not-gazed inherits closed door cache → Idle.");
            }

            Assert.AreEqual(
                2,
                states.FindAll(s =>
                    s.PersonId == 1
                    && s.BatteryId == 63
                    && s.Status != null
                    && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count);
        }

        [TestMethod]
        public void PressSame_ThreeValidationsWithin10s_EmitsValStatesAndOneAlphaThenIdle()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            var outcomes = new List<LogigramOutcome>();
            var outcomeOts = new List<DateTime>();
            var stateTimes = new List<(string Status, int PersonId, DateTime Ot)>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (70, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(200);
            DateTime val2 = val1.AddMilliseconds(1000);
            DateTime val3 = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_ThreeValidationsWithin10s_EmitsValStatesAndOneAlphaThenIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, evidence, outcomes, stateTimes, outcomeOts);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, writer.OutcomeEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(70, personId: 1), "Alpha Idle clears the cycle.");
            }

            AssertStamped(states, evidence, "ab-press-same:val:1", batteryId: 70, personId: 1);
            AssertStamped(states, evidence, "ab-press-same:val:2", batteryId: 70, personId: 1);
            AssertStamped(states, evidence, "ab-press-same:val:3", batteryId: 70, personId: 1);
            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(70, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);

            DateTime val3Ot = stateTimes.Find(s => s.Status == "ab-press-same:val:3" && s.PersonId == 1).Ot;
            DateTime idleOt = stateTimes.Find(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)).Ot;
            Assert.IsTrue(outcomeOts[0] >= val3Ot, "Alpha must not precede val:3.");
            Assert.IsTrue(idleOt > val3Ot, "Idle reset follows the third press.");
            Assert.IsTrue(outcomeOts[0] <= idleOt, "Idle must not precede Alpha.");
        }

        [TestMethod]
        public void PressSame_Person2_ThreeValidations_EmitsAlphaForPerson2()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (71, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 2,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(100);
            DateTime val2 = val1.AddMilliseconds(500);
            DateTime val3 = val1.AddMilliseconds(1500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_Person2_ThreeValidations_EmitsAlphaForPerson2)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M2-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M2-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M2-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(71, personId: 2));
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(71, outcomes[0].BatteryId);
            Assert.AreEqual(2, outcomes[0].PersonId);
            Assert.IsTrue(states.Exists(s => s.PersonId == 2 && s.BatteryId == 71 && s.Status == "ab-press-same:val:3"));
        }

        [TestMethod]
        public void PressSame_FewerThanThreeValidations_EmitsValStatesWithoutAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (72, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_FewerThanThreeValidations_EmitsValStatesWithoutAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), pressSame.AddMilliseconds(200)));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), pressSame.AddMilliseconds(800)));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, writer.OutcomeEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(72, personId: 1), "Press-same stays entered.");
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1" && s.BatteryId == 72 && s.PersonId == 1));
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:2" && s.BatteryId == 72 && s.PersonId == 1));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_ThirdValidationAfterWindow_NoAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (73, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(200);
            DateTime val2 = val1.AddMilliseconds(1000);
            DateTime late = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_ThirdValidationAfterWindow_NoAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), late));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(73, personId: 1));
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1"));
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSideModuleWithinSelectPair_AbortsBurstWithoutAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (74, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime val1 = pressSame.AddSeconds(1);
            DateTime module = val1.AddMilliseconds(500);
            DateTime val2 = val1.AddMilliseconds(1200);
            DateTime val3 = val1.AddMilliseconds(1800);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSideModuleWithinSelectPair_AbortsBurstWithoutAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((ModuleStatus(7401), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(74, personId: 1), "Abort stays on Press-same.");
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1" && s.PersonId == 1));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSideSelectWithinSelectPair_AbortsBeforeCounting()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (75, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime select = pressSame.AddMilliseconds(3000);
            DateTime module = select.AddMilliseconds(100);
            DateTime val1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 50);
            DateTime val2 = val1.AddMilliseconds(400);
            DateTime val3 = val1.AddMilliseconds(800);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSideSelectWithinSelectPair_AbortsBeforeCounting)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                // Same-baseline Select ties Module without DIFF_BUTTON (≠baseline would leave Press-same).
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select));
                events.Add((ModuleStatus(7501), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(75, personId: 1));
            }

            Assert.IsFalse(states.Exists(s => s.Status != null && s.Status.StartsWith("ab-press-same:val:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_ModuleThenSelectWithinSelectPair_AbortsBeforeCounting()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (81, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime module = pressSame.AddMilliseconds(3000);
            DateTime select = module.AddMilliseconds(100);
            // Past SelectPair of both module and the tying Select so same-select cannot re-arm-count.
            DateTime val1 = select.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 50);
            DateTime val2 = val1.AddMilliseconds(400);
            DateTime val3 = val1.AddMilliseconds(800);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_ModuleThenSelectWithinSelectPair_AbortsBeforeCounting)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((ModuleStatus(8101), module));
                // Same-baseline Select ties Module without DIFF_BUTTON.
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(81, personId: 1));
            }

            Assert.IsFalse(states.Exists(s => s.Status != null && s.Status.StartsWith("ab-press-same:val:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_AfterAlphaIdle_LaterValidationReenters()
        {
            var states = new List<LogigramState>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (80, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(200);
            DateTime val3 = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs);
            DateTime reValidation = val3.AddMilliseconds(500);
            DateTime flush = reValidation.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_AfterAlphaIdle_LaterValidationReenters)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes: null);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1.AddMilliseconds(1000)));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), reValidation));
                events.Add((
                    new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true),
                    flush));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount, "Idle after Alpha must allow a later Validation to enter.");
            }

            Assert.AreEqual(
                2,
                states.FindAll(s =>
                    s.PersonId == 1
                    && s.BatteryId == 80
                    && s.Status != null
                    && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count);
        }

        [TestMethod]
        public void PressSame_ModuleTiedToOtherPerson_LeavesThisBurstIntact()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (76, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(100);
            DateTime module = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime otherSelect = module.AddMilliseconds(50);
            DateTime val2 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val3 = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_ModuleTiedToOtherPerson_LeavesThisBurstIntact)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((ModuleStatus(7601), module));
                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "9V"), otherSelect));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(76, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:3" && s.PersonId == 1));
        }

        [TestMethod]
        public void PressSame_UntiedModule_LeavesBurstIntact()
        {
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (77, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime val1 = pressSame.AddMilliseconds(100);
            DateTime module = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val2 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val3 = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_UntiedModule_LeavesBurstIntact)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, null, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((ModuleStatus(7701), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(1, outcomes[0].PersonId);
        }

        [TestMethod]
        public void PressSame_FalseValidation_Ignored()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (78, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_FalseValidation_Ignored)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", false), pressSame.AddMilliseconds(100)));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), pressSame.AddMilliseconds(200)));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", false), pressSame.AddMilliseconds(300)));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), pressSame.AddMilliseconds(400)));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1"));
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSelectValidationX3_EmitsValStatesAndOneAlphaThenIdle()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            var outcomes = new List<LogigramOutcome>();
            var outcomeOts = new List<DateTime>();
            var stateTimes = new List<(string Status, int PersonId, DateTime Ot)>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (82, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            // Abort Validation×3 first so Alpha can only come from same-select.
            DateTime abortVal = pressSame.AddMilliseconds(400);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(400);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime select3 = val2.AddMilliseconds(400);
            DateTime val3 = select3.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSelectValidationX3_EmitsValStatesAndOneAlphaThenIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, evidence, outcomes, stateTimes, outcomeOts);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8201), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, writer.OutcomeEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(82, personId: 1), "Alpha Idle clears the cycle.");
            }

            AssertStamped(states, evidence, "ab-press-same:val:1", batteryId: 82, personId: 1);
            AssertStamped(states, evidence, "ab-press-same:val:2", batteryId: 82, personId: 1);
            AssertStamped(states, evidence, "ab-press-same:val:3", batteryId: 82, personId: 1);
            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(82, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);
            Assert.IsTrue(outcomeOts[0] <= stateTimes.Find(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)).Ot);
        }

        [TestMethod]
        public void PressSame_AfterValidationBurstModuleAbort_SameSelectX3_EmitsAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (83, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(500);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(300);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime select3 = val2.AddMilliseconds(300);
            DateTime val3 = select3.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_AfterValidationBurstModuleAbort_SameSelectX3_EmitsAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8301), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Alpha, outcomes[0].Regulation);
            Assert.AreEqual(83, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:3" && s.PersonId == 1));
        }

        [TestMethod]
        public void PressSame_DifferentSelect_AfterValidationBurstAbort_EmitsPressDifferentNoOutcome()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (84, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(500);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime differentSelect = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_DifferentSelect_AfterValidationBurstAbort_EmitsPressDifferentNoOutcome)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, evidence, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8401), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "12V"), differentSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(84, personId: 1), "Baseline kept for 4.10.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 84
                && s.PersonId == 1));
            Assert.IsTrue(evidence.Exists(ev =>
                ev.NodeOrPathId != null
                && ev.NodeOrPathId.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && ev.BatteryId == 84
                && ev.PersonId == 1));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_EmptyBaseline_SameSelectPairsDoNotAlphaAfterValidationBurstAbort()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (85, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(500);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(300);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime select3 = val2.AddMilliseconds(300);
            DateTime val3 = select3.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_EmptyBaseline_SameSelectPairsDoNotAlphaAfterValidationBurstAbort)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8501), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(string.Empty, unit.TryGetBaselineSelectModule(85, personId: 1));
            }

            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSelect_FewerThanThreePairs_EmitsValStatesWithoutAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (86, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(500);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(300);
            DateTime val2 = select2.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSelect_FewerThanThreePairs_EmitsValStatesWithoutAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8601), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(86, personId: 1));
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1" && s.PersonId == 1));
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:2" && s.PersonId == 1));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSelect_LateThirdPair_NoAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (87, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(500);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(300);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime select3 = val1.AddMilliseconds(Logigram1AlphaBetaPathUnit.AlphaWindowMs + 50);
            DateTime val3 = select3.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSelect_LateThirdPair_NoAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8701), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(87, personId: 1));
            }

            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:1"));
            Assert.IsTrue(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSelect_SameSideModuleMidBurst_AbortsWithoutAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (88, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            // Abort Validation×3 first so only same-select can Alpha; then abort same-select mid-burst.
            DateTime abortVal = pressSame.AddMilliseconds(400);
            DateTime abortModule = abortVal.AddMilliseconds(200);
            DateTime select1 = abortModule.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime midModule = val1.AddMilliseconds(200);
            DateTime select2 = midModule.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime select3 = val2.AddMilliseconds(300);
            DateTime val3 = select3.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSelect_SameSideModuleMidBurst_AbortsWithoutAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(8801), abortModule));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((ModuleStatus(8802), midModule));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select3));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                // midModule ties via val1; aborts same-select. Later pairs re-arm — but only two pairs after
                // midModule (val2, val3) so no Alpha. Stay Press-same.
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(88, personId: 1));
            }

            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_DiffSelectAlone_EmitsPressDifferent_NoAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (89, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime offSelect = pressSame.AddMilliseconds(300);
            DateTime val1 = offSelect.AddMilliseconds(400);
            DateTime val2 = val1.AddMilliseconds(500);
            DateTime val3 = val1.AddMilliseconds(1500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_DiffSelectAlone_EmitsPressDifferent_NoAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "12V"), offSelect));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(89, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 89
                && s.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_DiffSelectMidBurst_EmitsPressDifferent_NoAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (90, start, start.AddSeconds(60)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(400);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime val1 = select1.AddMilliseconds(100);
            DateTime select2 = val1.AddMilliseconds(300);
            DateTime val2 = select2.AddMilliseconds(100);
            DateTime offSelect = val2.AddMilliseconds(300);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_DiffSelectMidBurst_EmitsPressDifferent_NoAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(9001), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val1));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), val2));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "12V"), offSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(90, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.PersonId == 1));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_DifferentModuleButton_EmitsPressDifferentNoOutcome()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (92, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime different = pressSame.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_DifferentModuleButton_EmitsPressDifferentNoOutcome)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, evidence, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), different));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(92, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 92
                && s.PersonId == 1));
            Assert.IsTrue(evidence.Exists(ev =>
                ev.NodeOrPathId != null
                && ev.NodeOrPathId.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && ev.BatteryId == 92
                && ev.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_BorneSelect_EmitsPressDifferentNoOutcome()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (93, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 2,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime borne = pressSame.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_BorneSelect_EmitsPressDifferentNoOutcome)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_BorneNegative"), borne));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(93, personId: 2));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 93
                && s.PersonId == 2));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_ValidationLabelSelect_StaysPressSame()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (94, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "1_Moto6V",
                out DateTime pressSame);
            DateTime validationLabel = pressSame.AddMilliseconds(400);
            DateTime lowerLabel = validationLabel.AddMilliseconds(300);
            DateTime emptySelect = lowerLabel.AddMilliseconds(300);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_ValidationLabelSelect_StaysPressSame)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_Bouton de validation"), validationLabel));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_bouton de validation"), lowerLabel));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", string.Empty), emptySelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("1_Moto6V", unit.TryGetBaselineSelectModule(94, personId: 1));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_Person2_ValidationLabelSelect_StaysPressSame()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (98, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 2,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime validationLabel = pressSame.AddMilliseconds(400);
            DateTime lowerLabel = validationLabel.AddMilliseconds(300);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_Person2_ValidationLabelSelect_StaysPressSame)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_Bouton de validation"), validationLabel));
                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_bouton de validation"), lowerLabel));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(98, personId: 2));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameBaselineSelect_StaysPressSame()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (95, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime sameSelect = pressSame.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameBaselineSelect_StaysPressSame)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto6V"), sameSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(95, personId: 1));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_EmptyBaseline_DifferentSelect_DoesNotEnterPressDifferent()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (96, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: null,
                out DateTime pressSame);
            DateTime different = pressSame.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_EmptyBaseline_DifferentSelect_DoesNotEnterPressDifferent)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), different));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(string.Empty, unit.TryGetBaselineSelectModule(96, personId: 1));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_OtherPersonDifferentSelect_NoCrossTalk()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (97, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "1_Moto6V",
                out DateTime pressSame);
            DateTime otherSelect = pressSame.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_OtherPersonDifferentSelect_NoCrossTalk)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_Voiture12V"), otherSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.PressDifferentEmitCount);
                Assert.AreEqual("1_Moto6V", unit.TryGetBaselineSelectModule(97, personId: 1));
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_SecondDiffSelect_EmitsBetaThenIdle()
        {
            var states = new List<LogigramState>();
            var evidence = new List<LogigramEvidence>();
            var outcomes = new List<LogigramOutcome>();
            var outcomeOts = new List<DateTime>();
            var stateTimes = new List<(string Status, int PersonId, DateTime Ot)>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (100, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime betaSelect = enterPd.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_SecondDiffSelect_EmitsBetaThenIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, evidence, outcomes, stateTimes, outcomeOts);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), betaSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, writer.OutcomeEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(100, personId: 1), "Beta Idle clears the cycle.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 100
                && s.PersonId == 1));
            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
            Assert.AreEqual(100, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);

            DateTime pdOt = stateTimes.Find(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)).Ot;
            DateTime idleOt = stateTimes.Find(s =>
                s.PersonId == 1
                && s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)).Ot;
            Assert.IsTrue(outcomeOts[0] > pdOt, "Beta must follow Press-different enter State.");
            Assert.IsTrue(idleOt >= outcomeOts[0], "Idle must not precede Beta.");
        }

        [TestMethod]
        public void PressDifferent_BorneSelect_EmitsBetaThenIdle()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (101, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 2,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(400);
            DateTime borne = enterPd.AddMilliseconds(300);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_BorneSelect_EmitsBetaThenIdle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_BornePositive"), borne));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.BetaDecisionEmitCount);
                Assert.AreEqual(1, writer.OutcomeEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
            Assert.AreEqual(101, outcomes[0].BatteryId);
            Assert.AreEqual(2, outcomes[0].PersonId);
        }

        [TestMethod]
        public void PressDifferent_SameBaselineSelect_StaysThenDiffSelect_EmitsBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (102, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime sameBaseline = enterPd.AddMilliseconds(400);
            DateTime laterDiff = sameBaseline.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_SameBaselineSelect_StaysThenDiffSelect_EmitsBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                var writer = AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto6V"), sameBaseline));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), laterDiff));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.BetaDecisionEmitCount, "Latch must survive same-baseline Select so a later Diff can Beta.");
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, writer.OutcomeEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(102, personId: 1), "Beta Idle clears the cycle.");
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
            Assert.AreEqual(102, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);
        }

        [TestMethod]
        public void PressDifferent_AfterBetaIdle_LaterDiffSelectBeforePressSame_NoSecondBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (108, start, start.AddSeconds(80)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime betaSelect = enterPd.AddMilliseconds(400);
            DateTime reSelect = betaSelect.AddMilliseconds(600);
            DateTime reValidation = reSelect.AddMilliseconds(200);
            // Advance past EntryNoCreateMs without CreationWindowFlush (that also resolves gaze → door-open Press-same).
            DateTime entryTick = reValidation.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 1);
            DateTime earlyDiff = entryTick.AddMilliseconds(100);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_AfterBetaIdle_LaterDiffSelectBeforePressSame_NoSecondBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), betaSelect));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto6V"), reSelect));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), reValidation));
                events.Add((ObjectBound(
                    Logigram1AlphaBetaPathUnit.Generateur1Label,
                    new Vector3(0, 0, 2),
                    new Vector3(1, 1, 1)), entryTick));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), earlyDiff));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.BetaDecisionEmitCount, "EmitCycleIdle must clear Press-different latch; Diff during re-entry must not Beta.");
                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount, "Idle after Beta must allow a later Validation to enter.");
                Assert.AreEqual(1, unit.PressSameEmitCount, "Second cycle must still be before Press-same (only first-cycle count).");
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
        }

        [TestMethod]
        public void PressDifferent_ValidationLabelSelect_StaysNoBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (103, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "1_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime validationLabel = enterPd.AddMilliseconds(300);
            DateTime lowerLabel = validationLabel.AddMilliseconds(200);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_ValidationLabelSelect_StaysNoBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_Bouton de validation"), validationLabel));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_bouton de validation"), lowerLabel));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("1_Moto6V", unit.TryGetBaselineSelectModule(103, personId: 1));
            }

            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_BoolValidation_StaysNoBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (104, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime boolVal1 = enterPd.AddMilliseconds(300);
            DateTime boolVal2 = boolVal1.AddMilliseconds(400);
            DateTime boolVal3 = boolVal2.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_BoolValidation_StaysNoBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), boolVal1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), boolVal2));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), boolVal3));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(104, personId: 1));
            }

            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_EmptySelect_StaysNoBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (105, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime emptySelect = enterPd.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_EmptySelect_StaysNoBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", string.Empty), emptySelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(105, personId: 1));
            }

            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_EnterOnlyDiffSelect_NoBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (106, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_EnterOnlyDiffSelect_NoBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(106, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 106
                && s.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_OtherPersonDiffSelect_NoCrossTalkBeta()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (107, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "1_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime otherSelect = enterPd.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_OtherPersonDiffSelect_NoCrossTalkBeta)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M2-SelectModule", "2_Moto12V"), otherSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("1_Moto6V", unit.TryGetBaselineSelectModule(107, personId: 1));
            }

            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_SameSideDoorClosed_EmitsAbIdle_ClearsCycle()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (110, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime doorClosed = enterPd.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_SameSideDoorClosed_EmitsAbIdle_ClearsCycle)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosed));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(1, unit.EntryEmitCount, "Door close must Idle, not re-entry.");
                Assert.IsNull(unit.TryGetBaselineSelectModule(110, personId: 1), "Idle clears PD latch + baseline.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 110
                && s.PersonId == 1));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-idle:", StringComparison.Ordinal)
                && s.BatteryId == 110
                && s.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_SameSideDoorOpen_ReArmsGaze_ThenGazedContinues()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (111, start, start.AddSeconds(60)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime doorOpenAgain = enterPd.AddMilliseconds(400);
            DateTime gazeA = doorOpenAgain.AddMilliseconds(100);
            DateTime gazeB = doorOpenAgain.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_SameSideDoorOpen_ReArmsGaze_ThenGazedContinues)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpenAgain));
                events.Add((GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA));
                events.Add((GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount, "Door open while PD must re-post ab-entry:.");
                Assert.AreEqual(2, unit.GazedEmitCount, "Re-armed window must allow Gazed.");
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                // PD open branch itself must not EmitPressSame; Gazed with door still open then routes Press-same (4.5).
                Assert.AreEqual(2, unit.PressSameEmitCount, "First ReachPressSame + post-Gazed door-open after re-arm.");
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(111, personId: 1), "Baseline kept across open loop.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)
                && s.BatteryId == 111
                && s.PersonId == 1));
            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-gazed:", StringComparison.Ordinal)
                && s.BatteryId == 111
                && s.PersonId == 1));
            // Second ab-entry after PD (loop), not only the first entry.
            int entryStates = states.FindAll(s =>
                s.PersonId == 1
                && s.BatteryId == 111
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count;
            Assert.AreEqual(2, entryStates);
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_SameSideDoorOpen_ReArmsGaze_ThenNotGazedContinues()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (112, start, start.AddSeconds(60)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime doorOpenAgain = enterPd.AddMilliseconds(400);
            DateTime pastGaze = doorOpenAgain.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_SameSideDoorOpen_ReArmsGaze_ThenNotGazedContinues)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpenAgain));
                // Pacemaker past re-armed deadline without dwell → Not-gazed (door already open → Press-same).
                events.Add((ObjectBound(
                    Logigram1AlphaBetaPathUnit.Generateur1Label,
                    new Vector3(0, 0, 2),
                    new Vector3(1, 1, 1)), pastGaze));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount);
                Assert.AreEqual(1, unit.NotGazedEmitCount);
                Assert.AreEqual(1, unit.GazedEmitCount, "First cycle Gazed only; re-arm ends Not-gazed.");
                Assert.AreEqual(2, unit.PressSameEmitCount, "Not-gazed with door open → Press-same again.");
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(112, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-not-gazed:", StringComparison.Ordinal)
                && s.BatteryId == 112
                && s.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_AlreadyOpenAtEnter_NoAutoLoop_StaysPressDifferent()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (113, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            // Time passes with door already open in cache; no new Porte → stay PD, then DiffSelect still Betas.
            DateTime laterTick = enterPd.AddMilliseconds(Logigram1AlphaBetaPathUnit.GazeWindowMs + 500);
            DateTime betaSelect = laterTick.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_AlreadyOpenAtEnter_NoAutoLoop_StaysPressDifferent)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((ObjectBound(
                    Logigram1AlphaBetaPathUnit.Generateur1Label,
                    new Vector3(0, 0, 2),
                    new Vector3(1, 1, 1)), laterTick));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), betaSelect));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.EntryEmitCount, "Already-open door at PD enter must not auto re-entry.");
                Assert.AreEqual(1, unit.BetaDecisionEmitCount, "Latch must survive already-open hold so later Diff can Beta.");
                Assert.AreEqual(1, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.PressSameEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(113, personId: 1), "Beta Idle clears the cycle.");
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.BatteryId == 113
                && s.PersonId == 1));
            Assert.AreEqual(1, states.FindAll(s =>
                s.PersonId == 1
                && s.BatteryId == 113
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count);
            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
            Assert.AreEqual(113, outcomes[0].BatteryId);
            Assert.AreEqual(1, outcomes[0].PersonId);
        }

        [TestMethod]
        public void PressDifferent_DiffSelectBeforeDoor_BetaStillWins()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (114, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime betaSelect = enterPd.AddMilliseconds(300);
            DateTime doorClosedTooLate = betaSelect.AddMilliseconds(400);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_DiffSelectBeforeDoor_BetaStillWins)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), betaSelect));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(false, default)), doorClosedTooLate));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(1, unit.BetaDecisionEmitCount);
                Assert.AreEqual(1, unit.IdleEmitCount, "Beta Idle only; late door must not double-Idle.");
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.IsNull(unit.TryGetBaselineSelectModule(114, personId: 1));
            }

            Assert.AreEqual(1, outcomes.Count);
            Assert.AreEqual(LogigramRegulation.Beta, outcomes[0].Regulation);
        }

        [TestMethod]
        public void PressDifferent_OtherPersonDoor_NoCrossTalkIdleOrReArm()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (115, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "1_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime otherDoorClosed = enterPd.AddMilliseconds(300);
            DateTime otherDoorOpen = otherDoorClosed.AddMilliseconds(300);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_OtherPersonDoor_NoCrossTalkIdleOrReArm)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "1_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(false, default)), otherDoorClosed));
                events.Add((new AlphaBetaPathTopicEvent("Porte2 ouverture", new ValueTuple<bool, Vector3>(true, default)), otherDoorOpen));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual(1, unit.EntryEmitCount, "Other-side Porte must not re-arm gaze.");
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual("1_Moto6V", unit.TryGetBaselineSelectModule(115, personId: 1));
            }

            Assert.IsTrue(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-different:", StringComparison.Ordinal)
                && s.PersonId == 1));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_DoorOpenLoop_DiffSelectDuringGaze_NoBetaUntilLaterPd()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (116, start, start.AddSeconds(60)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime doorOpenAgain = enterPd.AddMilliseconds(400);
            DateTime midGazeDiff = doorOpenAgain.AddMilliseconds(500);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_DoorOpenLoop_DiffSelectDuringGaze_NoBetaUntilLaterPd)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpenAgain));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Moto12V"), midGazeDiff));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount);
                Assert.AreEqual(0, unit.BetaDecisionEmitCount, "PD latch cleared on open loop; Diff during gaze must not Beta.");
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(116, personId: 1));
            }

            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressDifferent_DoorOpenLoop_ValidationWhileReArmed_DoesNotStartNewEntry()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (117, start, start.AddSeconds(60)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "2_Moto6V",
                out DateTime pressSame);
            DateTime enterPd = pressSame.AddMilliseconds(500);
            DateTime doorOpenAgain = enterPd.AddMilliseconds(400);
            DateTime midGazeValidation = doorOpenAgain.AddMilliseconds(500);
            // Past EntryNoCreateMs after Validation — would emit a third ab-entry if enteredByCycle were dropped.
            DateTime pastEntryWait = midGazeValidation.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs + 1);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressDifferent_DoorOpenLoop_ValidationWhileReArmed_DoesNotStartNewEntry)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "2_Voiture12V"), enterPd));
                events.Add((new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, Vector3>(true, default)), doorOpenAgain));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), midGazeValidation));
                events.Add((ObjectBound(
                    Logigram1AlphaBetaPathUnit.Generateur1Label,
                    new Vector3(0, 0, 2),
                    new Vector3(1, 1, 1)), pastEntryWait));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.PressDifferentEmitCount);
                Assert.AreEqual(2, unit.EntryEmitCount, "enteredByCycle must block a new entry after open-loop re-arm.");
                Assert.AreEqual(0, unit.BetaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("2_Moto6V", unit.TryGetBaselineSelectModule(117, personId: 1), "Baseline kept across open loop.");
            }

            Assert.AreEqual(2, states.FindAll(s =>
                s.PersonId == 1
                && s.BatteryId == 117
                && s.Status != null
                && s.Status.StartsWith("ab-entry:", StringComparison.Ordinal)).Count);
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void PressSame_SameSelect_ValidationOutsideSelectPairMs_DoesNotCount()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (91, start, start.AddSeconds(50)) };
            DateTime validationTime = start.AddSeconds(2);
            List<(AlphaBetaPathTopicEvent, DateTime)> events = ReachPressSame(
                personId: 1,
                validationTime,
                baselineSelect: "6V",
                out DateTime pressSame);
            DateTime abortVal = pressSame.AddMilliseconds(400);
            DateTime module = abortVal.AddMilliseconds(200);
            DateTime select1 = module.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 100);
            DateTime lateVal = select1.AddMilliseconds(Logigram1AlphaBetaPathUnit.SelectPairMs + 50);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.PressSame_SameSelect_ValidationOutsideSelectPairMs_DoesNotCount)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), abortVal));
                events.Add((ModuleStatus(9101), module));
                events.Add((new AlphaBetaPathTopicEvent("M1-SelectModule", "6V"), select1));
                events.Add((new AlphaBetaPathTopicEvent("M1-Validation", true), lateVal));
                Generators.Sequence(pipeline, events).PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
                Assert.AreEqual(0, unit.IdleEmitCount);
                Assert.AreEqual("6V", unit.TryGetBaselineSelectModule(91, personId: 1));
            }

            // abortVal may have emitted val:1 before MODULE_ATTR; late Validation must not advance same-select.
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:2"));
            Assert.IsFalse(states.Exists(s => s.Status == "ab-press-same:val:3"));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void Gazed_ValidationsBeforeDoor_DoNotEmitAlpha()
        {
            var states = new List<LogigramState>();
            var outcomes = new List<LogigramOutcome>();
            DateTime start = UniqueStart();
            var scopes = new List<(int, DateTime, DateTime)> { (79, start, start.AddSeconds(40)) };
            DateTime validationTime = start.AddSeconds(2);
            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);

            using (Pipeline pipeline = Pipeline.Create(nameof(this.Gazed_ValidationsBeforeDoor_DoNotEmitAlpha)))
            {
                var unit = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                AttachWriter(pipeline, unit, states, null, outcomes);

                Generators.Sequence(
                        pipeline,
                        new List<(AlphaBetaPathTopicEvent, DateTime)>
                        {
                            (ObjectBound("Generateur1", new Vector3(0, 0, 2), new Vector3(1, 1, 1)), validationTime.AddMilliseconds(-400)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), validationTime),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA),
                            (GazeHead("1-GazeHeadOrientation", origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), gazeB.AddMilliseconds(100)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), gazeB.AddMilliseconds(200)),
                            (new AlphaBetaPathTopicEvent("M1-Validation", true), gazeB.AddMilliseconds(300)),
                        })
                    .PipeTo(unit.AddOrderedTopicInput());

                pipeline.Run(ReplayDescriptor.ReplayAll);

                Assert.AreEqual(1, unit.GazedEmitCount);
                Assert.AreEqual(0, unit.PressSameEmitCount);
                Assert.AreEqual(0, unit.AlphaDecisionEmitCount);
            }

            Assert.IsFalse(states.Exists(s =>
                s.Status != null
                && s.Status.StartsWith("ab-press-same:", StringComparison.Ordinal)));
            Assert.AreEqual(0, outcomes.Count);
        }

        [TestMethod]
        public void GazeSphereRaycast_HitsAabbAlongForward()
        {
            Vector3 origin = new Vector3(0, 0, 0);
            Vector3 forward = GazeSphereRaycast.EulerDegreesToForward(new Vector3(0, 0, 0));
            Assert.IsTrue(forward.Y > 0.9f, "Euler (0,0,0) must be Unity-style +Y forward.");
            Assert.IsTrue(Math.Abs(forward.X) < 0.1f);
            Assert.IsTrue(Math.Abs(forward.Z) < 0.1f);

            // Place a box on the forward axis within maxDistance.
            Vector3 center = origin + (forward * 1.5f);
            Vector3 size = new Vector3(0.5f, 0.5f, 0.5f);
            Assert.IsTrue(
                GazeSphereRaycast.SphereRaycastAabb(
                    origin,
                    forward,
                    center,
                    size,
                    radius: 0f,
                    maxDistance: 3f,
                    out float hitDist));
            Assert.IsTrue(hitDist >= 0f && hitDist <= 3f);

            Assert.IsFalse(
                GazeSphereRaycast.SphereRaycastAabb(
                    origin,
                    forward,
                    center: origin + (forward * 5f),
                    size,
                    radius: 0f,
                    maxDistance: 3f,
                    out _));
        }

        private static LogigramOutcomeWriter AttachWriter(
            Pipeline pipeline,
            Logigram1AlphaBetaPathUnit unit,
            List<LogigramState> states,
            List<LogigramEvidence> evidence,
            List<LogigramOutcome> outcomes,
            List<(string Status, int PersonId, DateTime Ot)> stateTimes = null,
            List<DateTime> outcomeOts = null)
        {
            var writer = new LogigramOutcomeWriter(pipeline);
            unit.StateOut.Do((state, envelope) =>
            {
                if (states != null)
                {
                    states.Add(CloneState(state));
                }

                if (stateTimes != null)
                {
                    stateTimes.Add((state.Status, state.PersonId, envelope.OriginatingTime));
                }
            });

            if (evidence != null)
            {
                unit.EvidenceOut.Do(ev => evidence.Add(CloneEvidence(ev)));
            }

            unit.EvidenceOut.PipeTo(writer.EvidenceIn);
            unit.RegulationDecisionWithBatteryOut.PipeTo(writer.RegulationDecisionWithBatteryIn);
            writer.Out.Do((outcome, envelope) =>
            {
                if (outcomes != null)
                {
                    outcomes.Add(CloneOutcome(outcome));
                }

                if (outcomeOts != null)
                {
                    outcomeOts.Add(envelope.OriginatingTime);
                }
            });
            return writer;
        }

        private static List<(AlphaBetaPathTopicEvent, DateTime)> ReachPressSame(
            int personId,
            DateTime validationTime,
            string baselineSelect,
            out DateTime pressSameTime)
        {
            string label = personId == 1
                ? Logigram1AlphaBetaPathUnit.Generateur1Label
                : Logigram1AlphaBetaPathUnit.Generateur2Label;
            string selectTopic = personId == 1 ? "M1-SelectModule" : "M2-SelectModule";
            string validationTopic = personId == 1 ? "M1-Validation" : "M2-Validation";
            string gazeTopic = personId == 1 ? "1-GazeHeadOrientation" : "2-GazeHeadOrientation";
            string doorTopic = personId == 1 ? "Porte1 ouverture" : "Porte2 ouverture";

            DateTime entryTime = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.EntryNoCreateMs);
            DateTime gazeA = entryTime.AddMilliseconds(100);
            DateTime gazeB = entryTime.AddMilliseconds(100 + Logigram1AlphaBetaPathUnit.GazeDwellMs);
            pressSameTime = gazeB.AddMilliseconds(50);

            var events = new List<(AlphaBetaPathTopicEvent, DateTime)>
            {
                (ObjectBound(label, new Vector3(0, 0, 2), new Vector3(1, 1, 1)), validationTime.AddMilliseconds(-400)),
            };

            if (baselineSelect != null)
            {
                events.Add((new AlphaBetaPathTopicEvent(selectTopic, baselineSelect), validationTime.AddMilliseconds(-200)));
            }

            events.Add((new AlphaBetaPathTopicEvent(validationTopic, true), validationTime));
            events.Add((GazeHead(gazeTopic, origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeA));
            events.Add((GazeHead(gazeTopic, origin: new Vector3(0, 0, 0), eulerLookingPlusZ: true), gazeB));
            events.Add((new AlphaBetaPathTopicEvent(doorTopic, new ValueTuple<bool, Vector3>(true, default)), pressSameTime));
            return events;
        }

        private static AlphaBetaPathTopicEvent ModuleStatus(int moduleId)
        {
            return new AlphaBetaPathTopicEvent("Module status", new ValueTuple<int, string>(moduleId, "OK"));
        }

        private static void AssertStamped(
            List<LogigramState> states,
            List<LogigramEvidence> evidence,
            string id,
            int batteryId,
            int personId)
        {
            Assert.IsTrue(states.Exists(s =>
                s.PersonId == personId
                && s.BatteryId == batteryId
                && s.Status == id));
            Assert.IsTrue(evidence.Exists(ev =>
                ev.PersonId == personId
                && ev.BatteryId == batteryId
                && ev.NodeOrPathId == id));
        }

        private static AlphaBetaPathTopicEvent ObjectBound(string name, Vector3 center, Vector3 size)
        {
            return new AlphaBetaPathTopicEvent("ObjectBound", new ValueTuple<string, Vector3, Vector3>(name, center, size));
        }

        private static AlphaBetaPathTopicEvent GazeHead(string topic, Vector3 origin, bool eulerLookingPlusZ)
        {
            // Euler (0,0,0) → +Y; pitch +90° rotates +Y onto +Z (System.Numerics yaw/pitch/roll).
            Vector3 euler = eulerLookingPlusZ ? new Vector3(90f, 0f, 0f) : new Vector3(-90f, 0f, 0f);
            return new AlphaBetaPathTopicEvent(topic, Tuple.Create(origin, euler));
        }

        private static string FlattenExceptionMessage(Exception exception)
        {
            if (exception is AggregateException aggregate)
            {
                Exception flat = aggregate.Flatten().InnerException ?? aggregate;
                return flat.ToString();
            }

            return exception.ToString();
        }

        private static LogigramOutcome CloneOutcome(LogigramOutcome outcome)
        {
            return new LogigramOutcome
            {
                Regulation = outcome.Regulation,
                BatteryId = outcome.BatteryId,
                PersonId = outcome.PersonId,
            };
        }

        private static LogigramState CloneState(LogigramState state)
        {
            return new LogigramState
            {
                Status = state.Status,
                BatteryId = state.BatteryId,
                PersonId = state.PersonId,
            };
        }

        private static LogigramEvidence CloneEvidence(LogigramEvidence evidence)
        {
            return new LogigramEvidence
            {
                NodeOrPathId = evidence.NodeOrPathId,
                BatteryId = evidence.BatteryId,
                PersonId = evidence.PersonId,
            };
        }
    }
}
