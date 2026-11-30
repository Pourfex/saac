// <copyright file="AlphaBetaPathPipelineRunner.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace Logigram1Analysis
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Numerics;
    using Microsoft.Psi;
    using Microsoft.Psi.Data;
    using SAAC.Logigram1;
    using SAAC.Logigram1.Logic;

    /// <summary>
    /// Sibling Analysis runner for <c>Logigram1.AlphaBetaPath</c>: Idle prime + OT-ordered topics
    /// → path States, and Alpha Outcomes via <see cref="LogigramOutcomeWriter"/>.
    /// Does not rewrite <see cref="FirstUnitPipelineRunner"/> / Gamma OT-merge / the writer's contract.
    /// When Gamma already wrote the analysis store, merges AlphaBeta States and Outcomes onto the shared
    /// <see cref="LogigramState.StreamName"/> / <see cref="LogigramOutcome.StreamName"/> streams
    /// without dropping Gamma State/Outcome (one persist surface).
    /// </summary>
    public static class AlphaBetaPathPipelineRunner
    {
        /// <summary>Partition / store name written into the analysis Dataset (shared with Gamma runner).</summary>
        public const string AnalysisStoreName = FirstUnitPipelineRunner.AnalysisStoreName;

        /// <summary>
        /// Runs AlphaBetaPath and persists stamped path State plus Alpha Outcomes from
        /// <see cref="LogigramOutcomeWriter"/> (BatteryId + PersonId).
        /// When <paramref name="preserveExistingAnalysisStore"/> is true, rewrites the store with
        /// existing Gamma State/Outcome plus new AlphaBeta State/Outcome (no clear-clobber of Gamma).
        /// When false, clear-before-write like the Gamma runner (AlphaBeta-only enable).
        /// </summary>
            /// <param name="dataset">Loaded input Dataset (required AlphaBeta topics already verified present).</param>
        /// <param name="batterySegments">Discovered Spawn→Finish segments for BatteryId stamping.</param>
        /// <param name="resolvedOutputPds">Validated absolute output <c>.pds</c> path.</param>
        /// <param name="inputStorePath">Absolute input Casper <c>.pds</c> (SESSION_ATTR session name).</param>
        /// <param name="preserveExistingAnalysisStore">
        /// True when Gamma already persisted into the same store root; merge AlphaBeta onto shared State and Outcome.
        /// </param>
        /// <param name="findStreamByExactName">Stream lookup (defaults to console helper).</param>
        /// <param name="scrubDelaySec">
        /// Signed seconds for new AlphaBeta State and Outcome OTs. When preserving, Gamma messages are already delayed;
        /// only new AlphaBeta messages are shifted here.
        /// </param>
        /// <exception cref="InvalidOperationException">Missing topic stream or persist failure.</exception>
        public static void RunAndPersist(
            Dataset dataset,
            IReadOnlyList<BatterySegment> batterySegments,
            string resolvedOutputPds,
            string inputStorePath,
            bool preserveExistingAnalysisStore,
            Func<Dataset, string, IStreamMetadata> findStreamByExactName = null,
            double scrubDelaySec = 0)
        {
            if (dataset == null)
            {
                throw new ArgumentNullException(nameof(dataset));
            }

            if (string.IsNullOrWhiteSpace(resolvedOutputPds))
            {
                throw new ArgumentException("Resolved output Dataset path is required.", nameof(resolvedOutputPds));
            }

            Func<Dataset, string, IStreamMetadata> lookup = findStreamByExactName
                ?? OfflineCasperStoreConsole.FindStreamByExactName;

            IReadOnlyList<(int BatteryId, DateTime Start, DateTime End)> scopes =
                (batterySegments ?? Array.Empty<BatterySegment>())
                .Select(segment => (segment.BatteryId, segment.StartOriginatingTime, segment.EndOriginatingTime))
                .ToList();

            string storeRoot = AnalysisOutputPath.ResolveStoreRoot(resolvedOutputPds);

            var existingStates = new List<(LogigramState State, DateTime OriginatingTime)>();
            var existingOutcomes = new List<(LogigramOutcome Outcome, DateTime OriginatingTime)>();

            if (preserveExistingAnalysisStore)
            {
                if (Directory.Exists(storeRoot))
                {
                    LoadExistingAnalysisMessages(storeRoot, existingStates, existingOutcomes);
                }

                if (existingStates.Count == 0 && existingOutcomes.Count == 0)
                {
                    throw new InvalidOperationException(
                        "preserveExistingAnalysisStore requires existing Logigram1.State or Logigram1.Outcome; loaded both empty.");
                }
            }

            IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> orderedEvents =
                AlphaBetaPathTopicOrdering.Order(
                    LoadEntryTopicEvents(dataset, lookup, Logigram1UnitTopicRegistry.AlphaBetaPathRequiredTopics));

            // Idle primes live in the same OT-ordered stream as topics (not a parallel Sequence).
            // A parallel Idle Sequence was delivering later battery Spawns before early entry posts,
            // OT-bumping ab-entry:/ab-not-gazed: out of the battery scrub window.
            var arrivalsWithIdle = new List<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)>(
                orderedEvents.Count + Math.Max(1, scopes.Count) + 1);
            arrivalsWithIdle.AddRange(BuildIdlePrimeEvents(scopes));
            arrivalsWithIdle.AddRange(orderedEvents);
            IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> timeline =
                AlphaBetaPathTopicOrdering.Order(arrivalsWithIdle);
            DateTime flushTime = ResolveFlushTime(timeline, ResolveIdlePrimeTime(scopes));
            var eventsWithFlush = new List<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)>(timeline.Count + 1);
            eventsWithFlush.AddRange(timeline);
            eventsWithFlush.Add((
                new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.CreationWindowFlushTopic, true),
                flushTime));

            var capturedStates = new List<(LogigramState State, DateTime OriginatingTime)>();
            var capturedOutcomes = new List<(LogigramOutcome Outcome, DateTime OriginatingTime)>();

            using (Pipeline pipeline = Pipeline.Create(nameof(AlphaBetaPathPipelineRunner) + "-Run"))
            {
                var writer = new LogigramOutcomeWriter(pipeline);
                var alphaBeta = new Logigram1AlphaBetaPathUnit(pipeline, scopes);
                alphaBeta.EvidenceOut.PipeTo(writer.EvidenceIn);
                alphaBeta.RegulationDecisionWithBatteryOut.PipeTo(writer.RegulationDecisionWithBatteryIn);

                alphaBeta.StateOut.Do((state, envelope) =>
                {
                    capturedStates.Add((
                        new LogigramState
                        {
                            Status = state.Status,
                            BatteryId = state.BatteryId,
                            PersonId = state.PersonId,
                        },
                        envelope.OriginatingTime));
                });
                writer.Out.Do((outcome, envelope) =>
                {
                    capturedOutcomes.Add((
                        new LogigramOutcome
                        {
                            Regulation = outcome.Regulation,
                            BatteryId = outcome.BatteryId,
                            PersonId = outcome.PersonId,
                        },
                        envelope.OriginatingTime));
                });

                Generators.Sequence(pipeline, eventsWithFlush)
                    .PipeTo(alphaBeta.AddOrderedTopicInput());

                RunFullSpeed(pipeline);

                if (alphaBeta.IdleEmitCount == 0)
                {
                    throw new InvalidOperationException(
                        "AlphaBetaPath Idle emit produced no State messages.");
                }
            }

            // Existing Gamma messages are already scrub-shifted when preserve=true; shift only new AlphaBeta.
            var shiftedAlphaBeta = ScrubTimeShift.ApplyAndOrder(capturedStates, scrubDelaySec);
            var shiftedAlphaBetaOutcomes = ScrubTimeShift.ApplyAndOrder(capturedOutcomes, scrubDelaySec);
            var mergedStates = new List<(LogigramState State, DateTime OriginatingTime)>();
            mergedStates.AddRange(existingStates);
            mergedStates.AddRange(shiftedAlphaBeta);
            mergedStates = ScrubTimeShift.ApplyAndOrder(mergedStates, scrubDelaySec: 0);

            var mergedOutcomes = new List<(LogigramOutcome Outcome, DateTime OriginatingTime)>();
            mergedOutcomes.AddRange(existingOutcomes);
            mergedOutcomes.AddRange(shiftedAlphaBetaOutcomes);
            mergedOutcomes = ScrubTimeShift.ApplyAndOrder(mergedOutcomes, scrubDelaySec: 0);

            string stagingRoot = storeRoot + ".staging-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(stagingRoot);

                using (Pipeline pipeline = Pipeline.Create(nameof(AlphaBetaPathPipelineRunner) + "-Persist"))
                {
                    PsiExporter exporter = PsiStore.Create(pipeline, AnalysisStoreName, stagingRoot);

                    if (mergedStates.Count > 0)
                    {
                        Generators.Sequence(pipeline, mergedStates)
                            .Write(LogigramState.StreamName, exporter);
                    }

                    if (mergedOutcomes.Count > 0)
                    {
                        Generators.Sequence(pipeline, mergedOutcomes)
                            .Write(LogigramOutcome.StreamName, exporter);
                    }

                    RunFullSpeed(pipeline);
                }

                // Persist succeeded — replace live storeRoot only now.
                if (Directory.Exists(storeRoot))
                {
                    Directory.Delete(storeRoot, recursive: true);
                }

                Directory.Move(stagingRoot, storeRoot);
            }
            catch
            {
                if (Directory.Exists(stagingRoot))
                {
                    try
                    {
                        Directory.Delete(stagingRoot, recursive: true);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                throw;
            }

            SaveAnalysisDataset(resolvedOutputPds, storeRoot, inputStorePath);
        }

        private static DateTime ResolveIdlePrimeTime(
            IReadOnlyList<(int BatteryId, DateTime Start, DateTime End)> scopes)
        {
            if (scopes == null || scopes.Count == 0)
            {
                return new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            }

            DateTime earliest = scopes[0].Start;
            for (int i = 1; i < scopes.Count; i++)
            {
                if (scopes[i].Start < earliest)
                {
                    earliest = scopes[i].Start;
                }
            }

            return earliest != DateTime.MinValue
                ? earliest
                : new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        /// <summary>
        /// Builds Idle-prime topic events at each battery Spawn (Payload = BatteryId). Empty scopes → BatteryId 0.
        /// </summary>
        private static IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> BuildIdlePrimeEvents(
            IReadOnlyList<(int BatteryId, DateTime Start, DateTime End)> scopes)
        {
            if (scopes == null || scopes.Count == 0)
            {
                return new[]
                {
                    (
                        new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.IdlePrimeTopic, 0),
                        ResolveIdlePrimeTime(scopes)),
                };
            }

            return scopes
                .Select(scope => (
                    new AlphaBetaPathTopicEvent(Logigram1AlphaBetaPathUnit.IdlePrimeTopic, scope.BatteryId),
                    scope.Start != DateTime.MinValue ? scope.Start : ResolveIdlePrimeTime(scopes)))
                .ToList();
        }

        private static DateTime ResolveFlushTime(
            IReadOnlyList<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> orderedEvents,
            DateTime idlePrimeTime)
        {
            DateTime last = idlePrimeTime;
            if (orderedEvents != null)
            {
                foreach ((AlphaBetaPathTopicEvent _, DateTime time) in orderedEvents)
                {
                    if (time > last)
                    {
                        last = time;
                    }
                }
            }

            // One tick after the last topic so flush runs after all OT-ordered inputs.
            return last.AddTicks(1);
        }

        private static List<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)> LoadEntryTopicEvents(
            Dataset dataset,
            Func<Dataset, string, IStreamMetadata> lookup,
            IReadOnlyList<string> requiredTopics)
        {
            var arrivals = new List<(AlphaBetaPathTopicEvent Event, DateTime OriginatingTime)>();
            var gate = new object();
            Action<AlphaBetaPathTopicEvent, DateTime> sink = (topicEvent, time) =>
            {
                lock (gate)
                {
                    arrivals.Add((topicEvent, time));
                }
            };

            using (Pipeline loader = Pipeline.Create(nameof(AlphaBetaPathPipelineRunner) + "-Load"))
            {
                var importers = new Dictionary<string, PsiImporter>(StringComparer.Ordinal);
                var attachedTopics = new HashSet<string>(StringComparer.Ordinal);

                foreach (string topic in requiredTopics)
                {
                    if (!attachedTopics.Add(topic))
                    {
                        continue;
                    }

                    IStreamMetadata metadata = lookup(dataset, topic);
                    if (metadata == null)
                    {
                        throw new InvalidOperationException(
                            $"Required Logic topic stream missing at run time: {topic}.");
                    }

                    PsiImporter importer = GetOrOpenImporter(loader, importers, metadata);
                    AttachEntryTopic(importer, topic, metadata.Name, sink);
                }

                RunFullSpeed(loader);
            }

            return arrivals;
        }

        private static PsiImporter GetOrOpenImporter(
            Pipeline pipeline,
            Dictionary<string, PsiImporter> importers,
            IStreamMetadata metadata)
        {
            string key = metadata.StorePath + "\0" + metadata.StoreName;
            if (!importers.TryGetValue(key, out PsiImporter importer))
            {
                importer = PsiStore.Open(pipeline, metadata.StoreName, metadata.StorePath);
                importers[key] = importer;
            }

            return importer;
        }

        private static void AttachEntryTopic(
            PsiImporter importer,
            string topicName,
            string streamName,
            Action<AlphaBetaPathTopicEvent, DateTime> sink)
        {
            switch (topicName)
            {
                case "Module status":
                    Collect<ValueTuple<int, string>>(importer, topicName, streamName, sink);
                    break;

                case "Porte1 ouverture":
                case "Porte2 ouverture":
                    Collect<ValueTuple<bool, Vector3>>(importer, topicName, streamName, sink);
                    break;

                case "M1-SelectModule":
                case "M2-SelectModule":
                    Collect<string>(importer, topicName, streamName, sink);
                    break;

                case "M1-Validation":
                case "M2-Validation":
                    Collect<bool>(importer, topicName, streamName, sink);
                    break;

                case "ObjectBound":
                    Collect<ValueTuple<string, Vector3, Vector3>>(importer, topicName, streamName, sink);
                    break;

                case "1-GazeHeadOrientation":
                case "2-GazeHeadOrientation":
                    // Own the tuple: do not keep a reference into importer-owned message state.
                    Collect<Tuple<Vector3, Vector3>>(
                        importer,
                        topicName,
                        streamName,
                        sink,
                        gaze => Tuple.Create(gaze.Item1, gaze.Item2));
                    break;

                default:
                    throw new InvalidOperationException(
                        $"No catalogue type mapping for AlphaBeta topic \"{topicName}\".");
            }
        }

        private static void Collect<T>(
            PsiImporter importer,
            string topicName,
            string streamName,
            Action<AlphaBetaPathTopicEvent, DateTime> sink,
            Func<T, object> copy = null)
        {
            importer.OpenStream<T>(streamName)
                .Do((payload, envelope) => sink(
                    new AlphaBetaPathTopicEvent(topicName, copy != null ? copy(payload) : payload),
                    envelope.OriginatingTime));
        }

        private static void LoadExistingAnalysisMessages(
            string storeRoot,
            List<(LogigramState State, DateTime OriginatingTime)> states,
            List<(LogigramOutcome Outcome, DateTime OriginatingTime)> outcomes)
        {
            using (Pipeline loader = Pipeline.Create(nameof(AlphaBetaPathPipelineRunner) + "-LoadExisting"))
            {
                PsiImporter importer = PsiStore.Open(loader, AnalysisStoreName, storeRoot);
                bool hasState = importer.AvailableStreams != null
                    && importer.AvailableStreams.Any(stream =>
                        string.Equals(stream.Name, LogigramState.StreamName, StringComparison.Ordinal));
                bool hasOutcome = importer.AvailableStreams != null
                    && importer.AvailableStreams.Any(stream =>
                        string.Equals(stream.Name, LogigramOutcome.StreamName, StringComparison.Ordinal));

                if (hasState)
                {
                    importer.OpenStream<LogigramState>(LogigramState.StreamName)
                        .Do((state, envelope) => states.Add((
                            new LogigramState
                            {
                                Status = state.Status,
                                BatteryId = state.BatteryId,
                                PersonId = state.PersonId,
                            },
                            envelope.OriginatingTime)));
                }

                if (hasOutcome)
                {
                    importer.OpenStream<LogigramOutcome>(LogigramOutcome.StreamName)
                        .Do((outcome, envelope) => outcomes.Add((
                            new LogigramOutcome
                            {
                                Regulation = outcome.Regulation,
                                BatteryId = outcome.BatteryId,
                                PersonId = outcome.PersonId,
                            },
                            envelope.OriginatingTime)));
                }

                RunFullSpeed(loader);
            }
        }

        private static void RunFullSpeed(Pipeline pipeline)
        {
            Exception pipelineError = null;
            pipeline.PipelineExceptionNotHandled += (_, args) =>
            {
                pipelineError = args.Exception;
            };
            try
            {
                pipeline.Run(ReplayDescriptor.ReplayAll);
            }
            catch (AggregateException aggregate) when (pipelineError != null || aggregate.InnerExceptions.Count > 0)
            {
                Exception root = pipelineError ?? aggregate.Flatten().InnerException ?? aggregate;
                throw new InvalidOperationException(
                    $"AlphaBetaPath FullSpeed pipeline failed: {root.GetType().Name}: {root.Message}",
                    root);
            }

            if (pipelineError != null)
            {
                throw new InvalidOperationException(
                    $"AlphaBetaPath FullSpeed pipeline failed: {pipelineError.GetType().Name}: {pipelineError.Message}",
                    pipelineError);
            }
        }

        private static void SaveAnalysisDataset(
            string resolvedOutputPds,
            string storeRoot,
            string inputStorePath)
        {
            string directory = Path.GetDirectoryName(resolvedOutputPds);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string stagingPds = resolvedOutputPds + ".staging-" + Guid.NewGuid().ToString("N");
            try
            {
                var dataset = new Dataset(
                    Path.GetFileNameWithoutExtension(resolvedOutputPds),
                    stagingPds,
                    autoSave: true);

                Session session = dataset.AddEmptySession(
                    FirstUnitPipelineRunner.FormatAnalysisSessionName(inputStorePath));
                session.AddPartitionFromPsiStoreAsync(AnalysisStoreName, storeRoot).GetAwaiter().GetResult();
                dataset.Save();

                if (File.Exists(resolvedOutputPds))
                {
                    File.Delete(resolvedOutputPds);
                }

                File.Move(stagingPds, resolvedOutputPds);
            }
            catch
            {
                if (File.Exists(stagingPds))
                {
                    try
                    {
                        File.Delete(stagingPds);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                throw;
            }
        }
    }
}
