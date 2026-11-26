// <copyright file="Logigram1AlphaBetaPathUnitTests.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1.Logic.Tests
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Psi;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using SAAC.Logigram1;
    using SAAC.Logigram1.Logic;

    /// <summary>
    /// I/O matrix for <see cref="Logigram1AlphaBetaPathUnit"/> Idle + entry (story 4.3).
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
            Assert.AreEqual(38587, Logigram1AlphaBetaPathUnit.CreationMs);
            Assert.AreEqual(2000, Logigram1AlphaBetaPathUnit.SelectPairMs);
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
            // Scope must cover Validation + CREATION_MS emit time.
            var scopes = new List<(int, DateTime, DateTime)>
            {
                (7, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
            };
            DateTime selectTime = start.AddSeconds(1);
            DateTime validationTime = start.AddSeconds(1).AddMilliseconds(500);
            DateTime pastDeadline = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 1);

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
                            (new AlphaBetaPathTopicEvent("Porte1 ouverture", new ValueTuple<bool, System.Numerics.Vector3>(false, default)), pastDeadline),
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
                (8, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime moduleInWindow = validationTime.AddMilliseconds(1000);
            DateTime pastDeadline = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 1);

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
                (9, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime moduleAfterWindow = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 1);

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
                (10, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (11, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (12, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (13, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (14, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (15, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 10000)),
            };
            DateTime validationTime = start.AddSeconds(1);
            DateTime pastDeadline = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 1);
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
                (16, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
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
                (17, start, start.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs + 5000)),
            };
            DateTime validationTime = start.AddSeconds(2);
            DateTime expectedEntry = validationTime.AddMilliseconds(Logigram1AlphaBetaPathUnit.CreationMs);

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
                $"Entry OT {actual:o} should equal Validation+CreationMs {expectedEntry:o} (tick bump only on collision).");
            Assert.IsTrue(actual >= expectedEntry);
            Assert.IsTrue((actual - expectedEntry) <= TimeSpan.FromTicks(1));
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
