// <copyright file="Logigram1AlphaBetaPathUnit.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace SAAC.Logigram1.Logic
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Psi;
    using SAAC.Logigram1;

    /// <summary>
    /// <c>Logigram1.AlphaBetaPath</c> — Alpha/Beta path unit.
    /// Idle prime plus entry: side-keyed Validation → wait <see cref="CreationMs"/>; no new Module-status
    /// id in-window → emit <c>ab-entry:</c> and remember baseline SelectModule (Decision A / CO_ARRIVAL_2S).
    /// New Module in-window → stay Idle. No Alpha/Beta Outcomes, gaze, door, or press detectors yet.
    /// Independent of <see cref="Logigram1GammaPathUnit"/>.
    /// </summary>
    public class Logigram1AlphaBetaPathUnit
    {
        /// <summary>Canonical enabled-unit id (matches Analysis registry / config).</summary>
        public const string UnitId = "Logigram1.AlphaBetaPath";

        /// <summary>Status prefix for Idle (AB_LABEL; distinct from Gamma <c>node-N:</c>).</summary>
        public const string IdleStatusPrefix = "ab-idle:";

        /// <summary>Status prefix for Entry (AB_ENTRY).</summary>
        public const string EntryStatusPrefix = "ab-entry:";

        /// <summary>Status prefix for Gazed (viz skeleton; FSM in later stories).</summary>
        public const string GazedStatusPrefix = "ab-gazed:";

        /// <summary>Status prefix for Not-gazed (viz skeleton; FSM in later stories).</summary>
        public const string NotGazedStatusPrefix = "ab-not-gazed:";

        /// <summary>
        /// Locked creation-window ms (story 4.2 Notes): max Validation→new-Module-status OT, no margin.
        /// </summary>
        public const int CreationMs = 38587;

        /// <summary>
        /// SELECT_PAIR = CO_ARRIVAL_2S: same-side, same-Battery SelectModule and Validation must co-arrive within this many ms OT.
        /// </summary>
        public const int SelectPairMs = 2000;

        /// <summary>
        /// Synthetic end-of-sequence topic (Analysis runner). Flushes remaining creation windows offline.
        /// </summary>
        public const string CreationWindowFlushTopic = "__ab-creation-flush__";

        private readonly Pipeline pipeline;
        private readonly string name;
        private readonly IReadOnlyList<(int BatteryId, DateTime Start, DateTime End)> batteryScopes;

        private readonly Dictionary<int, HashSet<int>> seenModuleIdsByBattery = new Dictionary<int, HashSet<int>>();

        // One pending creation-window per Battery×Person; while pending, ignore further Validations for that cycle.
        private readonly Dictionary<(int BatteryId, int PersonId), PendingCreationWindow> pendingByCycle =
            new Dictionary<(int BatteryId, int PersonId), PendingCreationWindow>();
        private readonly Dictionary<(int BatteryId, int PersonId), bool> enteredByCycle =
            new Dictionary<(int BatteryId, int PersonId), bool>();
        private readonly Dictionary<(int BatteryId, int PersonId), string> baselineSelectByCycle =
            new Dictionary<(int BatteryId, int PersonId), string>();
        private readonly Dictionary<(int BatteryId, int PersonId), (string Selection, DateTime Time)> lastSelectByCycle =
            new Dictionary<(int BatteryId, int PersonId), (string, DateTime)>();

        private int topicInputCount;
        private DateTime lastStateOriginatingTime = DateTime.MinValue;
        private DateTime lastEvidenceOriginatingTime = DateTime.MinValue;
        private bool idleEmitted;

        /// <summary>
        /// Initializes a new instance of the <see cref="Logigram1AlphaBetaPathUnit"/> class.
        /// </summary>
        /// <param name="pipeline">Pipeline hosting the component.</param>
        /// <param name="batteryScopes">
        /// Closed Spawn→Finish segments for BatteryId stamping. Empty → Idle posts with BatteryId 0.
        /// </param>
        /// <param name="name">Name of the component, prefix of its streams.</param>
        public Logigram1AlphaBetaPathUnit(
            Pipeline pipeline,
            IReadOnlyList<(int BatteryId, DateTime Start, DateTime End)> batteryScopes,
            string name = nameof(Logigram1AlphaBetaPathUnit))
        {
            this.pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
            this.name = name;
            this.batteryScopes = batteryScopes ?? Array.Empty<(int, DateTime, DateTime)>();

            this.StateOut = pipeline.CreateEmitter<LogigramState>(this, $"{name}-State");
            this.EvidenceOut = pipeline.CreateEmitter<LogigramEvidence>(this, $"{name}-Evidence");
        }

        /// <summary>
        /// Gets the Battery-scoped progress State emitter (AD-11). Persist as <see cref="LogigramState.StreamName"/>.
        /// </summary>
        public Emitter<LogigramState> StateOut { get; }

        /// <summary>
        /// Gets the path/node evidence emitter (unused for Outcomes this story; reserved for later FSM).
        /// </summary>
        public Emitter<LogigramEvidence> EvidenceOut { get; }

        /// <summary>Gets how many topic hits were observed (any input).</summary>
        public long TopicHitCount { get; private set; }

        /// <summary>Gets how many State messages were emitted.</summary>
        public long StateEmitCount { get; private set; }

        /// <summary>Gets how many Evidence messages were emitted.</summary>
        public long EvidenceEmitCount { get; private set; }

        /// <summary>Gets how many Idle States were posted (person × Battery scopes).</summary>
        public long IdleEmitCount { get; private set; }

        /// <summary>Gets how many entry States were posted (no-create success).</summary>
        public long EntryEmitCount { get; private set; }

        /// <summary>
        /// Adds a receiver that primes Idle State emission once (Analysis sibling runner).
        /// Call before the pipeline runs.
        /// </summary>
        /// <returns>The Idle-prime receiver.</returns>
        public Receiver<bool> AddIdlePrimeInput()
        {
            int id = this.topicInputCount++;
            return this.pipeline.CreateReceiver<bool>(
                this,
                (prime, envelope) =>
                {
                    if (prime)
                    {
                        this.EmitIdleStates(envelope.OriginatingTime);
                    }
                },
                $"{this.name}-IdlePrime-{id}");
        }

        /// <summary>
        /// Adds one receiver for a globally originating-time-ordered topic sequence (ENTRY topics now;
        /// gaze later). Consumes <see cref="AlphaBetaPathTopicEvent.Payload"/>.
        /// </summary>
        /// <returns>The ordered topic receiver.</returns>
        public Receiver<AlphaBetaPathTopicEvent> AddOrderedTopicInput()
        {
            int id = this.topicInputCount++;
            return this.pipeline.CreateReceiver<AlphaBetaPathTopicEvent>(
                this,
                (topicEvent, envelope) =>
                {
                    if (topicEvent == null)
                    {
                        throw new ArgumentNullException(nameof(topicEvent));
                    }

                    this.OnTopicEvent(topicEvent, envelope.OriginatingTime);
                },
                $"{this.name}-Ordered-{id}");
        }

        /// <summary>
        /// Resolves BatteryId for an originating time against closed Spawn→Finish scopes.
        /// Unscoped → 0 (never invents ids).
        /// </summary>
        /// <param name="originatingTime">Message originating time.</param>
        /// <returns>Matching segment BatteryId, or 0 when outside all scopes.</returns>
        public int ResolveBatteryId(DateTime originatingTime)
        {
            foreach ((int batteryId, DateTime start, DateTime end) in this.batteryScopes)
            {
                if (originatingTime >= start && originatingTime <= end)
                {
                    return batteryId;
                }
            }

            return 0;
        }

        /// <summary>
        /// Returns the baseline SelectModule captured at entry for <paramref name="batteryId"/> ×
        /// <paramref name="personId"/>, or null when not entered / empty baseline.
        /// </summary>
        /// <param name="batteryId">Battery scope id.</param>
        /// <param name="personId">Person id (1 or 2).</param>
        /// <returns>Baseline select string, empty string when entered with empty baseline, or null if never entered.</returns>
        public string TryGetBaselineSelectModule(int batteryId, int personId)
        {
            if (this.baselineSelectByCycle.TryGetValue((batteryId, personId), out string baseline))
            {
                return baseline;
            }

            return null;
        }

        private static DateTime EnsureStrictlyIncreasing(DateTime candidate, ref DateTime lastPosted)
        {
            DateTime time = candidate;
            if (time <= lastPosted)
            {
                time = lastPosted.AddTicks(1);
            }

            lastPosted = time;
            return time;
        }

        private static int? TryParseSelectValidationSide(string topicName)
        {
            if (string.Equals(topicName, "M1-SelectModule", StringComparison.Ordinal)
                || string.Equals(topicName, "M1-Validation", StringComparison.Ordinal))
            {
                return 1;
            }

            if (string.Equals(topicName, "M2-SelectModule", StringComparison.Ordinal)
                || string.Equals(topicName, "M2-Validation", StringComparison.Ordinal))
            {
                return 2;
            }

            return null;
        }

        private void OnTopicEvent(AlphaBetaPathTopicEvent topicEvent, DateTime originatingTime)
        {
            this.TopicHitCount++;
            this.ResolvePendingPastDeadline(originatingTime);

            string topicName = topicEvent.TopicName;
            object payload = topicEvent.Payload;

            switch (topicName)
            {
                case CreationWindowFlushTopic:
                    this.FlushPendingCreationWindows();
                    return;

                case "Module status":
                    this.OnModuleStatus((ValueTuple<int, string>)payload, originatingTime);
                    return;

                case "Porte1 ouverture":
                case "Porte2 ouverture":
                    // Streamed this story but unused for entry.
                    return;

                case "M1-SelectModule":
                case "M2-SelectModule":
                    this.OnSelectModule((string)payload, topicName, originatingTime);
                    return;

                case "M1-Validation":
                case "M2-Validation":
                    this.OnValidation((bool)payload, topicName, originatingTime);
                    return;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported AlphaBetaPath topic \"{topicName}\".");
            }
        }

        private void OnModuleStatus(ValueTuple<int, string> moduleStatus, DateTime originatingTime)
        {
            int moduleId = moduleStatus.Item1;
            int batteryId = this.ResolveBatteryId(originatingTime);
            HashSet<int> seenInBattery = this.GetOrCreateSeenModules(batteryId);
            if (!seenInBattery.Add(moduleId))
            {
                return;
            }

            // New Module-status id for this Battery: cancel any pending creation window that covers this OT.
            var cancelledKeys = new List<(int BatteryId, int PersonId)>();
            foreach (KeyValuePair<(int BatteryId, int PersonId), PendingCreationWindow> pair in this.pendingByCycle)
            {
                if (pair.Key.BatteryId != batteryId)
                {
                    continue;
                }

                PendingCreationWindow pending = pair.Value;

                // Window is (Val, Val+CREATION_MS] — exclusive at Validation OT.
                if (originatingTime > pending.ValidationTime
                    && originatingTime <= pending.ValidationTime.AddMilliseconds(CreationMs))
                {
                    cancelledKeys.Add(pair.Key);
                }
            }

            foreach ((int BatteryId, int PersonId) key in cancelledKeys)
            {
                this.pendingByCycle.Remove(key);
            }
        }

        private void OnSelectModule(string selection, string topicName, DateTime originatingTime)
        {
            int? side = TryParseSelectValidationSide(topicName);
            if (!side.HasValue)
            {
                return;
            }

            int personId = side.Value;
            int batteryId = this.ResolveBatteryId(originatingTime);
            (int BatteryId, int PersonId) key = (batteryId, personId);
            string value = selection ?? string.Empty;
            this.lastSelectByCycle[key] = (value, originatingTime);

            if (!this.pendingByCycle.TryGetValue(key, out PendingCreationWindow pending))
            {
                return;
            }

            // Late Select within CO_ARRIVAL_2S of the entry Validation (same Battery×Person) can still set baseline.
            if (IsWithinSelectPair(pending.ValidationTime, originatingTime))
            {
                pending.BaselineSelect = value;
            }
        }

        private void OnValidation(bool validationPressed, string topicName, DateTime originatingTime)
        {
            if (!validationPressed)
            {
                return;
            }

            int? side = TryParseSelectValidationSide(topicName);
            if (!side.HasValue)
            {
                return;
            }

            int personId = side.Value;
            int batteryId = this.ResolveBatteryId(originatingTime);
            (int BatteryId, int PersonId) key = (batteryId, personId);

            // One pending creation-window per Battery×Person; ignore further Validations until it resolves.
            if (this.pendingByCycle.ContainsKey(key))
            {
                return;
            }

            if (this.enteredByCycle.TryGetValue(key, out bool entered) && entered)
            {
                // Already on path for this Battery×Person — entry is once per cycle this story.
                return;
            }

            string baseline = string.Empty;
            if (this.lastSelectByCycle.TryGetValue(key, out (string Selection, DateTime Time) lastSelect)
                && IsWithinSelectPair(originatingTime, lastSelect.Time))
            {
                baseline = lastSelect.Selection ?? string.Empty;
            }

            this.pendingByCycle[key] = new PendingCreationWindow
            {
                BatteryId = batteryId,
                PersonId = personId,
                ValidationTime = originatingTime,
                BaselineSelect = baseline,
            };
        }

        private static bool IsWithinSelectPair(DateTime a, DateTime b)
        {
            double deltaMs = Math.Abs((a - b).TotalMilliseconds);
            return deltaMs <= SelectPairMs;
        }

        private void ResolvePendingPastDeadline(DateTime originatingTime)
        {
            var ready = new List<PendingCreationWindow>();
            foreach (PendingCreationWindow pending in this.pendingByCycle.Values)
            {
                DateTime deadline = pending.ValidationTime.AddMilliseconds(CreationMs);
                if (originatingTime > deadline)
                {
                    ready.Add(pending);
                }
            }

            foreach (PendingCreationWindow pending in ready)
            {
                this.EnterPath(pending);
            }
        }

        private void FlushPendingCreationWindows()
        {
            var remaining = new List<PendingCreationWindow>(this.pendingByCycle.Values);
            foreach (PendingCreationWindow pending in remaining)
            {
                this.EnterPath(pending);
            }
        }

        private void EnterPath(PendingCreationWindow pending)
        {
            (int BatteryId, int PersonId) key = (pending.BatteryId, pending.PersonId);
            this.pendingByCycle.Remove(key);
            this.enteredByCycle[key] = true;
            this.baselineSelectByCycle[key] = pending.BaselineSelect ?? string.Empty;

            // Entry State OT = Validation + CREATION_MS (locked wait resolved). Flush before the
            // deadline (end-of-store) still enters — no further Module can appear offline.
            DateTime emitTime = pending.ValidationTime.AddMilliseconds(CreationMs);

            this.EmitNodeFire(
                status: $"{EntryStatusPrefix} Validation no-create",
                evidenceId: $"{EntryStatusPrefix}Validation:no-create",
                originatingTime: emitTime,
                batteryId: pending.BatteryId,
                personId: pending.PersonId);
            this.EntryEmitCount++;
        }

        private HashSet<int> GetOrCreateSeenModules(int batteryId)
        {
            if (!this.seenModuleIdsByBattery.TryGetValue(batteryId, out HashSet<int> seen))
            {
                seen = new HashSet<int>();
                this.seenModuleIdsByBattery[batteryId] = seen;
            }

            return seen;
        }

        /// <summary>
        /// Posts stamped <c>ab-idle:</c> State (+ Evidence) once per PersonId under each Battery scope
        /// (or BatteryId 0 when scopes are empty). Idempotent for a single pipeline run.
        /// </summary>
        private void EmitIdleStates(DateTime fallbackOriginatingTime)
        {
            if (this.idleEmitted)
            {
                return;
            }

            this.idleEmitted = true;

            if (this.batteryScopes.Count == 0)
            {
                this.EmitIdleForBattery(batteryId: 0, fallbackOriginatingTime, personId: 1);
                this.EmitIdleForBattery(
                    batteryId: 0,
                    fallbackOriginatingTime.AddMilliseconds(1),
                    personId: 2);
                return;
            }

            foreach ((int batteryId, DateTime start, DateTime _) in this.batteryScopes)
            {
                DateTime time = start != DateTime.MinValue ? start : fallbackOriginatingTime;
                this.EmitIdleForBattery(batteryId, time, personId: 1);
                this.EmitIdleForBattery(batteryId, time.AddMilliseconds(1), personId: 2);
            }
        }

        private void EmitIdleForBattery(int batteryId, DateTime originatingTime, int personId)
        {
            this.EmitNodeFire(
                status: $"{IdleStatusPrefix} AlphaBetaPath",
                evidenceId: $"{IdleStatusPrefix}AlphaBetaPath",
                originatingTime: originatingTime,
                batteryId: batteryId,
                personId: personId);
            this.IdleEmitCount++;
        }

        private DateTime EmitNodeFire(
            string status,
            string evidenceId,
            DateTime originatingTime,
            int batteryId,
            int personId)
        {
            DateTime stateTime = EnsureStrictlyIncreasing(originatingTime, ref this.lastStateOriginatingTime);
            DateTime evidenceTime = EnsureStrictlyIncreasing(originatingTime, ref this.lastEvidenceOriginatingTime);

            this.StateOut.Post(
                new LogigramState
                {
                    Status = status,
                    BatteryId = batteryId,
                    PersonId = personId,
                },
                stateTime);
            this.StateEmitCount++;

            this.EvidenceOut.Post(
                new LogigramEvidence
                {
                    NodeOrPathId = evidenceId,
                    BatteryId = batteryId,
                    PersonId = personId,
                },
                evidenceTime);
            this.EvidenceEmitCount++;
            return stateTime;
        }

        private sealed class PendingCreationWindow
        {
            public int BatteryId { get; set; }

            public int PersonId { get; set; }

            public DateTime ValidationTime { get; set; }

            public string BaselineSelect { get; set; }
        }
    }
}
