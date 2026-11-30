// <copyright file="Logigram1AlphaBetaPathUnit.cs" company="SAAC">
// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.
// </copyright>

namespace SAAC.Logigram1.Logic
{
    using System;
    using System.Collections.Generic;
    using System.Numerics;
    using Microsoft.Psi;
    using SAAC.Logigram1;

    /// <summary>
    /// <c>Logigram1.AlphaBetaPath</c> — Alpha/Beta path unit.
    /// Idle prime + entry (Validation → wait <see cref="EntryNoCreateMs"/>; no new Module → <c>ab-entry:</c>)
    /// then a <see cref="GazeWindowMs"/> gaze window: cumulative same-side sphere-raycast dwell
    /// ≥ <see cref="GazeDwellMs"/> → <c>ab-gazed:</c>; else at window end → <c>ab-not-gazed:</c>.
    /// From Gazed or Not-gazed: same-side door closed → cycle Idle (<c>ab-idle:</c>); door open → Press-same (<c>ab-press-same:</c>).
    /// While Press-same, Alpha posts via <see cref="RegulationDecisionWithBatteryOut"/> when either
    /// three true Validations land inside <see cref="AlphaWindowMs"/>, or three same-baseline
    /// SelectModule+Validation pairs land inside that window (separate burst; empty baseline skips
    /// the pair detector). A non-validation SelectModule ≠ entry baseline leaves Press-same into
    /// Press-different (<c>ab-press-different:</c>, State only on enter). While Press-different is
    /// latched, a later non-validation SelectModule ≠ baseline posts Beta via the writer then
    /// cycle Idle; else a same-side Porte false → Idle, Porte true → re-post <c>ab-entry:</c> and
    /// re-arm the gaze window (baseline kept; already-open door at enter does not auto-loop).
    /// The designated writer remains the sole Outcome producer.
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

        /// <summary>Status prefix for Gazed.</summary>
        public const string GazedStatusPrefix = "ab-gazed:";

        /// <summary>Status prefix for Not-gazed.</summary>
        public const string NotGazedStatusPrefix = "ab-not-gazed:";

        /// <summary>Status prefix for Press-same (door open after Gazed or Not-gazed).</summary>
        public const string PressSameStatusPrefix = "ab-press-same:";

        /// <summary>Status prefix for Press-different (DIFF_BUTTON exit from Press-same; holding until Beta or door Idle/gaze loop).</summary>
        public const string PressDifferentStatusPrefix = "ab-press-different:";

        /// <summary>
        /// Spike evidence only (story 4.2 Notes): max observed Validation→new-Module-status OT on Casper5.
        /// Not used by the entry FSM — see <see cref="EntryNoCreateMs"/>.
        /// </summary>
        public const int CreationMs = 38587;

        /// <summary>
        /// Product entry wait (ms): after Validation true, if no new Module-status id in
        /// (Val, Val+EntryNoCreateMs], emit <c>ab-entry:</c> at Val+EntryNoCreateMs.
        /// </summary>
        public const int EntryNoCreateMs = 2000;

        /// <summary>
        /// SELECT_PAIR = CO_ARRIVAL_2S: same-side, same-Battery SelectModule and Validation must co-arrive within this many ms OT.
        /// </summary>
        public const int SelectPairMs = 2000;

        /// <summary>
        /// Press-same Validation×3 burst (ms). The first counted true Validation starts the window;
        /// the third must have originating time ≤ first + <see cref="AlphaWindowMs"/>.
        /// </summary>
        public const int AlphaWindowMs = 10000;

        /// <summary>Post-entry gaze window duration (ms).</summary>
        public const int GazeWindowMs = 3000;

        /// <summary>Cumulative same-side hit dwell required for Gazed (ms).</summary>
        public const int GazeDwellMs = 250;

        /// <summary>Sphere-raycast radius (m); 0 = pure ray (RAYCAST_RADIUS = KEEP_0).</summary>
        public const float RaycastRadiusM = 0.0f;

        /// <summary>Sphere-raycast max distance (m).</summary>
        public const float RaycastMaxDistanceM = 3.0f;

        /// <summary>ObjectBound label for Person 1 (door OR generator collapsed).</summary>
        public const string Generateur1Label = "Generateur1";

        /// <summary>ObjectBound label for Person 2 (door OR generator collapsed).</summary>
        public const string Generateur2Label = "Generateur2";

        /// <summary>
        /// Synthetic end-of-sequence topic (Analysis runner). Flushes remaining creation / gaze windows offline.
        /// </summary>
        public const string CreationWindowFlushTopic = "__ab-creation-flush__";

        /// <summary>
        /// Synthetic Idle-prime topic (Analysis runner). Payload = BatteryId; emitted at that battery's Spawn OT
        /// inside the OT-ordered stream so later Spawns cannot OT-bump earlier entry/gaze States.
        /// </summary>
        public const string IdlePrimeTopic = "__ab-idle-prime__";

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
        private readonly Dictionary<(int BatteryId, int PersonId), PendingGazeWindow> gazeByCycle =
            new Dictionary<(int BatteryId, int PersonId), PendingGazeWindow>();
        // Latched after ab-gazed: until same-side door routes to Idle or Press-same (E4.3a).
        private readonly HashSet<(int BatteryId, int PersonId)> gazedLatchedByCycle =
            new HashSet<(int BatteryId, int PersonId)>();
        // Latched after ab-not-gazed: until same-side door routes to Idle or Press-same (E4.3b).
        private readonly HashSet<(int BatteryId, int PersonId)> notGazedLatchedByCycle =
            new HashSet<(int BatteryId, int PersonId)>();
        // Latched on ab-press-same: until Alpha (Idle reset) or DIFF_BUTTON → Press-different (E4.4–E4.6).
        private readonly HashSet<(int BatteryId, int PersonId)> pressSameLatchedByCycle =
            new HashSet<(int BatteryId, int PersonId)>();
        // Latched on ab-press-different: until Beta (Idle), door close → Idle, or door open → gaze re-arm.
        private readonly HashSet<(int BatteryId, int PersonId)> pressDifferentLatchedByCycle =
            new HashSet<(int BatteryId, int PersonId)>();
        private readonly Dictionary<(int BatteryId, int PersonId), DateTime> pressSameLatchOtByCycle =
            new Dictionary<(int BatteryId, int PersonId), DateTime>();
        private readonly Dictionary<(int BatteryId, int PersonId), PressSameBurst> pressSameBurstByCycle =
            new Dictionary<(int BatteryId, int PersonId), PressSameBurst>();
        // Separate from Validation×3 so MODULE_ATTR abort of 4.7 can re-arm same-select counting (E4.5).
        private readonly Dictionary<(int BatteryId, int PersonId), PressSameBurst> pressSameSameSelectBurstByCycle =
            new Dictionary<(int BatteryId, int PersonId), PressSameBurst>();
        private readonly Dictionary<(int BatteryId, int PersonId), DateTime> lastValidationOtByCycle =
            new Dictionary<(int BatteryId, int PersonId), DateTime>();
        // Latest new Module-status id OT per Battery. Side tie uses SelectPairMs; not a Battery-wide abort.
        private readonly Dictionary<int, DateTime> lastNewModuleOtByBattery = new Dictionary<int, DateTime>();
        // DOOR_TRIGGER = LATEST_AT_NODE: side-keyed latest Porte open/closed (Item1).
        private readonly Dictionary<int, bool> doorOpenBySide = new Dictionary<int, bool>();
        private readonly Dictionary<string, (Vector3 Center, Vector3 Size)> objectBoundsByName =
            new Dictionary<string, (Vector3, Vector3)>(StringComparer.Ordinal);

        private int topicInputCount;
        private DateTime lastStateOriginatingTime = DateTime.MinValue;
        private DateTime lastEvidenceOriginatingTime = DateTime.MinValue;
        private DateTime lastRegulationOriginatingTime = DateTime.MinValue;
        private readonly HashSet<int> idleEmittedBatteries = new HashSet<int>();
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
            this.RegulationDecisionWithBatteryOut = pipeline.CreateEmitter<(LogigramRegulation Regulation, int BatteryId, int PersonId)>(
                this,
                $"{name}-RegulationDecisionWithBattery");
        }

        /// <summary>
        /// Gets the Battery-scoped progress State emitter (AD-11). Persist as <see cref="LogigramState.StreamName"/>.
        /// </summary>
        public Emitter<LogigramState> StateOut { get; }

        /// <summary>
        /// Gets the path/node evidence emitter. Pipe to <see cref="LogigramOutcomeWriter.EvidenceIn"/>.
        /// This unit never writes <see cref="LogigramOutcome"/>.
        /// </summary>
        public Emitter<LogigramEvidence> EvidenceOut { get; }

        /// <summary>
        /// Gets Battery+Person-scoped regulation decisions for the designated writer.
        /// Posts <see cref="LogigramRegulation.Alpha"/> when a Press-same Alpha detector fires,
        /// or <see cref="LogigramRegulation.Beta"/> when Press-different sees a Select ≠ baseline.
        /// Pipe to <see cref="LogigramOutcomeWriter.RegulationDecisionWithBatteryIn"/>.
        /// </summary>
        public Emitter<(LogigramRegulation Regulation, int BatteryId, int PersonId)> RegulationDecisionWithBatteryOut { get; }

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

        /// <summary>Gets how many Gazed States were posted.</summary>
        public long GazedEmitCount { get; private set; }

        /// <summary>Gets how many Not-gazed States were posted.</summary>
        public long NotGazedEmitCount { get; private set; }

        /// <summary>Gets how many Press-same States were posted (door open into Press-same).</summary>
        public long PressSameEmitCount { get; private set; }

        /// <summary>Gets how many Press-different States were posted (DIFF_BUTTON exit from Press-same).</summary>
        public long PressDifferentEmitCount { get; private set; }

        /// <summary>Gets how many Alpha regulation decisions were posted (Press-same Validation×3 / same-select×3).</summary>
        public long AlphaDecisionEmitCount { get; private set; }

        /// <summary>Gets how many Beta regulation decisions were posted (Press-different DIFF_SELECT_WHILE_PD).</summary>
        public long BetaDecisionEmitCount { get; private set; }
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
        /// Adds one receiver for a globally originating-time-ordered topic sequence.
        /// Consumes <see cref="AlphaBetaPathTopicEvent.Payload"/>.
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

        private static int? TryParseGazeSide(string topicName)
        {
            if (string.Equals(topicName, "1-GazeHeadOrientation", StringComparison.Ordinal))
            {
                return 1;
            }

            if (string.Equals(topicName, "2-GazeHeadOrientation", StringComparison.Ordinal))
            {
                return 2;
            }

            return null;
        }

        private static int? TryParseDoorSide(string topicName)
        {
            if (string.Equals(topicName, "Porte1 ouverture", StringComparison.Ordinal))
            {
                return 1;
            }

            if (string.Equals(topicName, "Porte2 ouverture", StringComparison.Ordinal))
            {
                return 2;
            }

            return null;
        }

        private static string GenerateurLabelForPerson(int personId)
        {
            return personId == 1 ? Generateur1Label : Generateur2Label;
        }
        private void OnTopicEvent(AlphaBetaPathTopicEvent topicEvent, DateTime originatingTime)
        {
            this.TopicHitCount++;
            this.ResolvePendingPastDeadline(originatingTime);
            this.ResolveGazeWindowsPastDeadline(originatingTime);

            string topicName = topicEvent.TopicName;
            object payload = topicEvent.Payload;

            switch (topicName)
            {
                case CreationWindowFlushTopic:
                    this.FlushPendingCreationWindows();
                    this.FlushPendingGazeWindows();
                    return;

                case IdlePrimeTopic:
                    this.EmitIdleForBatteryId((int)payload, originatingTime);
                    return;

                case "Module status":
                    this.OnModuleStatus((ValueTuple<int, string>)payload, originatingTime);
                    return;

                case "Porte1 ouverture":
                case "Porte2 ouverture":
                    this.OnDoor((ValueTuple<bool, Vector3>)payload, topicName, originatingTime);
                    return;
                case "M1-SelectModule":
                case "M2-SelectModule":
                    this.OnSelectModule((string)payload, topicName, originatingTime);
                    return;

                case "M1-Validation":
                case "M2-Validation":
                    this.OnValidation((bool)payload, topicName, originatingTime);
                    return;

                case "ObjectBound":
                    this.OnObjectBound((ValueTuple<string, Vector3, Vector3>)payload);
                    return;

                case "1-GazeHeadOrientation":
                case "2-GazeHeadOrientation":
                    this.OnGazeHeadOrientation((Tuple<Vector3, Vector3>)payload, topicName, originatingTime);
                    return;

                default:
                    throw new InvalidOperationException(
                        $"Unsupported AlphaBetaPath topic \"{topicName}\".");
            }
        }

        private void OnObjectBound(ValueTuple<string, Vector3, Vector3> bound)
        {
            string name = bound.Item1;
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            this.objectBoundsByName[name] = (bound.Item2, bound.Item3);
        }

        private void OnDoor(ValueTuple<bool, Vector3> door, string topicName, DateTime originatingTime)
        {
            int? side = TryParseDoorSide(topicName);
            if (!side.HasValue)
            {
                return;
            }

            // Always refresh side-keyed latest open/closed (DOOR_TRIGGER = LATEST_AT_NODE for Gazed/Not-gazed).
            this.doorOpenBySide[side.Value] = door.Item1;

            // Gazed (E4.3a) and Not-gazed (E4.3b) door exits — distinct latches, same Idle / Press-same routes.
            this.RouteLatchedDoorExits(this.gazedLatchedByCycle, side.Value, originatingTime);
            this.RouteLatchedDoorExits(this.notGazedLatchedByCycle, side.Value, originatingTime);

            // Press-different (E4.8): DOOR_EDGE_WHILE_PD only — react to this OnDoor, never auto-loop at enter.
            this.RoutePressDifferentDoorExits(side.Value, door.Item1, originatingTime);
        }

        private void RouteLatchedDoorExits(
            HashSet<(int BatteryId, int PersonId)> latch,
            int side,
            DateTime originatingTime)
        {
            var latchedKeys = new List<(int BatteryId, int PersonId)>();
            foreach ((int BatteryId, int PersonId) key in latch)
            {
                if (key.PersonId == side)
                {
                    latchedKeys.Add(key);
                }
            }

            foreach ((int BatteryId, int PersonId) key in latchedKeys)
            {
                this.TryRoutePostGazeDoorExit(latch, key, originatingTime);
            }
        }

        /// <summary>
        /// While Press-different latched: same-side Porte false → Idle; Porte true → clear PD latch,
        /// keep baseline/entered, re-post <c>ab-entry:</c>, re-arm gaze (no Press-same, no Outcome).
        /// </summary>
        private void RoutePressDifferentDoorExits(int side, bool doorOpen, DateTime originatingTime)
        {
            var latchedKeys = new List<(int BatteryId, int PersonId)>();
            foreach ((int BatteryId, int PersonId) key in this.pressDifferentLatchedByCycle)
            {
                if (key.PersonId == side)
                {
                    latchedKeys.Add(key);
                }
            }

            foreach ((int BatteryId, int PersonId) key in latchedKeys)
            {
                this.TryRoutePressDifferentDoorExit(key, doorOpen, originatingTime);
            }
        }

        private void TryRoutePressDifferentDoorExit(
            (int BatteryId, int PersonId) key,
            bool doorOpen,
            DateTime originatingTime)
        {
            if (!this.pressDifferentLatchedByCycle.Contains(key))
            {
                return;
            }

            if (!doorOpen)
            {
                this.EmitCycleIdle(key, originatingTime);
                return;
            }

            // RE_ENTRY + REARM_GAZE: clear PD so DiffSelect during the new window cannot Beta;
            // keep enteredByCycle + baselineSelectByCycle so a later Press-same→PD cycle can continue.
            this.pressDifferentLatchedByCycle.Remove(key);

            this.EmitNodeFire(
                status: $"{EntryStatusPrefix} door open loop",
                evidenceId: $"{EntryStatusPrefix}door:open-loop",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);
            this.EntryEmitCount++;

            this.ArmGazeWindow(key, originatingTime);
        }

        private void OnGazeHeadOrientation(Tuple<Vector3, Vector3> gaze, string topicName, DateTime originatingTime)
        {
            int? side = TryParseGazeSide(topicName);
            if (!side.HasValue || gaze == null)
            {
                return;
            }

            int personId = side.Value;

            // Key by the open window's BatteryId (entry scope), not ResolveBatteryId(gazeOT):
            // gaze samples can fall outside Spawn→Finish and would miss the pending window.
            PendingGazeWindow window = this.TryFindOpenGazeWindow(personId, originatingTime);
            if (window == null)
            {
                return;
            }

            bool hit = this.IsSameSideGenerateurHit(personId, gaze.Item1, gaze.Item2);
            this.AccumulateGazeDwell(window, hit, originatingTime);
            if (window.DwellMs >= GazeDwellMs)
            {
                this.EmitGazed(window, originatingTime);
            }
        }

        private PendingGazeWindow TryFindOpenGazeWindow(int personId, DateTime originatingTime)
        {
            foreach (KeyValuePair<(int BatteryId, int PersonId), PendingGazeWindow> pair in this.gazeByCycle)
            {
                if (pair.Key.PersonId != personId)
                {
                    continue;
                }

                PendingGazeWindow candidate = pair.Value;
                if (originatingTime >= candidate.WindowStart && originatingTime <= candidate.Deadline)
                {
                    return candidate;
                }
            }

            return null;
        }

        private bool IsSameSideGenerateurHit(int personId, Vector3 origin, Vector3 eulerDeg)
        {
            string label = GenerateurLabelForPerson(personId);
            if (!this.objectBoundsByName.TryGetValue(label, out (Vector3 Center, Vector3 Size) bounds))
            {
                return false;
            }

            Vector3 forward = GazeSphereRaycast.EulerDegreesToForward(eulerDeg);
            return GazeSphereRaycast.SphereRaycastAabb(
                origin,
                forward,
                bounds.Center,
                bounds.Size,
                RaycastRadiusM,
                RaycastMaxDistanceM,
                out _);
        }

        private void AccumulateGazeDwell(PendingGazeWindow window, bool hit, DateTime originatingTime)
        {
            if (window.LastSampleTime.HasValue && window.LastWasHit)
            {
                double deltaMs = (originatingTime - window.LastSampleTime.Value).TotalMilliseconds;
                if (deltaMs > 0)
                {
                    window.DwellMs += deltaMs;
                }
            }

            window.LastSampleTime = originatingTime;
            window.LastWasHit = hit;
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

                // Window is (Val, Val+EntryNoCreateMs] — exclusive at Validation OT.
                if (originatingTime > pending.ValidationTime
                    && originatingTime <= pending.ValidationTime.AddMilliseconds(EntryNoCreateMs))
                {
                    cancelledKeys.Add(pair.Key);
                }
            }

            foreach ((int BatteryId, int PersonId) key in cancelledKeys)
            {
                this.pendingByCycle.Remove(key);
            }

            // New id only (duplicates returned above). Entry's Battery-wide pending cancel is unchanged.
            // Attribute this Module to a person only when that side's Select or Validation co-arrives.
            this.lastNewModuleOtByBattery[batteryId] = originatingTime;
            this.AbortPressSameBurstsAttributedToModule(batteryId, originatingTime);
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

            if (this.IsNewModuleWithinSelectPair(batteryId, originatingTime))
            {
                this.AbortPressSameValidationBurst(key);
                this.AbortPressSameSameSelectBurst(key);
            }

            // END_TRIGGER = DIFF_BUTTON: non-empty non-validation Select ≠ non-empty baseline → Press-different (State only).
            // IGNORE_VALIDATION_SELECT / SAME_STAYS / EMPTY_BASELINE / empty Select stay Press-same.
            // Enter Select returns here — Beta needs a later Select while Press-different latched (4.10 / 4.11).
            if (this.pressSameLatchedByCycle.Contains(key)
                && this.baselineSelectByCycle.TryGetValue(key, out string baseline)
                && !string.IsNullOrEmpty(baseline)
                && !string.IsNullOrEmpty(value)
                && !IsValidationSelectLabel(value)
                && !string.Equals(value, baseline, StringComparison.Ordinal))
            {
                this.EmitPressDifferent(key, originatingTime);
                return;
            }

            // BETA_TRIGGER = DIFF_SELECT_WHILE_PD: while Press-different latched, non-empty non-validation
            // Select ≠ baseline → Beta via writer then Idle. Same-baseline / validation-label / empty stay.
            if (this.pressDifferentLatchedByCycle.Contains(key)
                && this.baselineSelectByCycle.TryGetValue(key, out string pdBaseline)
                && !string.IsNullOrEmpty(pdBaseline)
                && !string.IsNullOrEmpty(value)
                && !IsValidationSelectLabel(value)
                && !string.Equals(value, pdBaseline, StringComparison.Ordinal))
            {
                DateTime regulationTime = EnsureStrictlyIncreasing(
                    originatingTime,
                    ref this.lastRegulationOriginatingTime);
                this.RegulationDecisionWithBatteryOut.Post(
                    (LogigramRegulation.Beta, key.BatteryId, key.PersonId),
                    regulationTime);
                this.BetaDecisionEmitCount++;
                this.EmitCycleIdle(key, regulationTime);
                return;
            }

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
            this.lastValidationOtByCycle[key] = originatingTime;

            // Press-same detectors must run before the entered-cycle drop, or counted presses never start.
            if (this.pressSameLatchedByCycle.Contains(key))
            {
                if (this.IsNewModuleWithinSelectPair(batteryId, originatingTime))
                {
                    this.AbortPressSameValidationBurst(key);
                    this.AbortPressSameSameSelectBurst(key);
                }
                else
                {
                    // Validation×3 first: if both would reach 3 on this press, Idle clears the latch
                    // before same-select runs → exactly one Alpha.
                    this.TryCountPressSameValidation(key, originatingTime);
                    this.TryCountPressSameSameSelect(key, originatingTime);
                }

                return;
            }

            // One pending creation-window per Battery×Person; ignore further Validations until it resolves.
            if (this.pendingByCycle.ContainsKey(key))
            {
                return;
            }

            if (this.enteredByCycle.TryGetValue(key, out bool entered) && entered)
            {
                // Already on path for this Battery×Person — entry is once per cycle until Idle.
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
                DateTime deadline = pending.ValidationTime.AddMilliseconds(EntryNoCreateMs);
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

        private void ResolveGazeWindowsPastDeadline(DateTime originatingTime)
        {
            var ready = new List<PendingGazeWindow>();
            foreach (PendingGazeWindow window in this.gazeByCycle.Values)
            {
                if (originatingTime > window.Deadline)
                {
                    ready.Add(window);
                }
            }

            foreach (PendingGazeWindow window in ready)
            {
                this.ResolveGazeWindowAtDeadline(window);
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

        private void FlushPendingGazeWindows()
        {
            var remaining = new List<PendingGazeWindow>(this.gazeByCycle.Values);
            foreach (PendingGazeWindow window in remaining)
            {
                this.ResolveGazeWindowAtDeadline(window);
            }
        }

        private void ResolveGazeWindowAtDeadline(PendingGazeWindow window)
        {
            (int BatteryId, int PersonId) key = (window.BatteryId, window.PersonId);
            if (!this.gazeByCycle.ContainsKey(key))
            {
                return;
            }

            // Credit trailing hit through the deadline when the last sample was still on-target.
            if (window.LastSampleTime.HasValue && window.LastWasHit)
            {
                double deltaMs = (window.Deadline - window.LastSampleTime.Value).TotalMilliseconds;
                if (deltaMs > 0)
                {
                    window.DwellMs += deltaMs;
                }

                window.LastWasHit = false;
            }

            if (window.DwellMs >= GazeDwellMs)
            {
                this.EmitGazed(window, window.Deadline);
                return;
            }

            this.EmitNotGazed(window, window.Deadline);
        }

        private void EnterPath(PendingCreationWindow pending)
        {
            (int BatteryId, int PersonId) key = (pending.BatteryId, pending.PersonId);
            this.pendingByCycle.Remove(key);
            this.enteredByCycle[key] = true;
            this.baselineSelectByCycle[key] = pending.BaselineSelect ?? string.Empty;

            // Entry State OT = Validation + EntryNoCreateMs. Flush before the
            // deadline (end-of-store) still enters — no further Module can appear offline.
            DateTime emitTime = pending.ValidationTime.AddMilliseconds(EntryNoCreateMs);

            this.EmitNodeFire(
                status: $"{EntryStatusPrefix} Validation no-create",
                evidenceId: $"{EntryStatusPrefix}Validation:no-create",
                originatingTime: emitTime,
                batteryId: pending.BatteryId,
                personId: pending.PersonId);
            this.EntryEmitCount++;

            this.ArmGazeWindow(key, emitTime);
        }

        private void ArmGazeWindow((int BatteryId, int PersonId) key, DateTime windowStart)
        {
            this.gazeByCycle[key] = new PendingGazeWindow
            {
                BatteryId = key.BatteryId,
                PersonId = key.PersonId,
                WindowStart = windowStart,
                Deadline = windowStart.AddMilliseconds(GazeWindowMs),
            };
        }

        private void EmitGazed(PendingGazeWindow window, DateTime originatingTime)
        {
            (int BatteryId, int PersonId) key = (window.BatteryId, window.PersonId);
            if (!this.gazeByCycle.Remove(key))
            {
                return;
            }

            this.EmitNodeFire(
                status: $"{GazedStatusPrefix} Generateur dwell",
                evidenceId: $"{GazedStatusPrefix}Generateur:dwell",
                originatingTime: originatingTime,
                batteryId: window.BatteryId,
                personId: window.PersonId);
            this.GazedEmitCount++;

            // Latch Gazed; if same-side door already known, route Idle / Press-same at this OT.
            this.gazedLatchedByCycle.Add(key);
            this.TryRoutePostGazeDoorExit(this.gazedLatchedByCycle, key, originatingTime);
        }

        private void EmitNotGazed(PendingGazeWindow window, DateTime originatingTime)
        {
            (int BatteryId, int PersonId) key = (window.BatteryId, window.PersonId);
            if (!this.gazeByCycle.Remove(key))
            {
                return;
            }

            this.EmitNodeFire(
                status: $"{NotGazedStatusPrefix} window end",
                evidenceId: $"{NotGazedStatusPrefix}window:end",
                originatingTime: originatingTime,
                batteryId: window.BatteryId,
                personId: window.PersonId);
            this.NotGazedEmitCount++;

            // Latch Not-gazed; if same-side door already known, route Idle / Press-same at this OT.
            this.notGazedLatchedByCycle.Add(key);
            this.TryRoutePostGazeDoorExit(this.notGazedLatchedByCycle, key, originatingTime);
        }

        /// <summary>
        /// While latched on Gazed or Not-gazed: known closed → cycle Idle; known open → Press-same; unknown → wait.
        /// </summary>
        private void TryRoutePostGazeDoorExit(
            HashSet<(int BatteryId, int PersonId)> latch,
            (int BatteryId, int PersonId) key,
            DateTime originatingTime)
        {
            if (!latch.Contains(key))
            {
                return;
            }

            if (!this.doorOpenBySide.TryGetValue(key.PersonId, out bool doorOpen))
            {
                // Unknown — wait for first same-side Porte.
                return;
            }

            latch.Remove(key);

            if (doorOpen)
            {
                this.EmitPressSame(key, originatingTime);
            }
            else
            {
                this.EmitCycleIdle(key, originatingTime);
            }
        }

        private void EmitPressSame((int BatteryId, int PersonId) key, DateTime originatingTime)
        {
            // Press-same keeps the cycle entered. Burst clocks start at the first counted press/pair, not this door OT.
            this.pressSameLatchedByCycle.Add(key);
            this.pressSameLatchOtByCycle[key] = originatingTime;
            this.pressSameBurstByCycle[key] = new PressSameBurst();
            this.pressSameSameSelectBurstByCycle[key] = new PressSameBurst();

            this.EmitNodeFire(
                status: $"{PressSameStatusPrefix} door open",
                evidenceId: $"{PressSameStatusPrefix}door:open",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);
            this.PressSameEmitCount++;
        }

        private void EmitPressDifferent((int BatteryId, int PersonId) key, DateTime originatingTime)
        {
            // Leave Press-same: clear latch + both bursts / latch OT; keep baseline for 4.10; latch Press-different; no Outcome.
            this.pressSameLatchedByCycle.Remove(key);
            this.pressSameLatchOtByCycle.Remove(key);
            this.pressSameBurstByCycle.Remove(key);
            this.pressSameSameSelectBurstByCycle.Remove(key);
            this.pressDifferentLatchedByCycle.Add(key);

            this.EmitNodeFire(
                status: $"{PressDifferentStatusPrefix} different button",
                evidenceId: $"{PressDifferentStatusPrefix}different:button",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);
            this.PressDifferentEmitCount++;
        }

        private void EmitCycleIdle((int BatteryId, int PersonId) key, DateTime originatingTime)
        {
            // Cycle return: clear Battery×Person so a later Validation can re-enter.
            // Bypass once-per-battery idleEmittedBatteries prime gate — fresh per-person ab-idle:.
            this.enteredByCycle.Remove(key);
            this.baselineSelectByCycle.Remove(key);
            this.gazedLatchedByCycle.Remove(key);
            this.notGazedLatchedByCycle.Remove(key);
            this.pressSameLatchedByCycle.Remove(key);
            this.pressDifferentLatchedByCycle.Remove(key);
            this.pressSameLatchOtByCycle.Remove(key);
            this.pressSameBurstByCycle.Remove(key);
            this.pressSameSameSelectBurstByCycle.Remove(key);
            this.lastValidationOtByCycle.Remove(key);
            this.lastSelectByCycle.Remove(key);

            this.EmitNodeFire(
                status: $"{IdleStatusPrefix} AlphaBetaPath",
                evidenceId: $"{IdleStatusPrefix}AlphaBetaPath",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);
            this.IdleEmitCount++;
        }

        private void TryCountPressSameValidation((int BatteryId, int PersonId) key, DateTime originatingTime)
        {
            if (!this.pressSameBurstByCycle.TryGetValue(key, out PressSameBurst burst) || burst.Aborted)
            {
                return;
            }

            if (!burst.WindowStart.HasValue)
            {
                burst.WindowStart = originatingTime;
                burst.Count = 1;
            }
            else if (IsWithinAlphaWindow(burst.WindowStart.Value, originatingTime))
            {
                burst.Count++;
            }
            else
            {
                // Past the deadline: seal this burst so a later reverse-ordered in-window OT cannot finish Alpha.
                // Stay on Press-same (4.9 owns the no-Alpha exit).
                burst.Aborted = true;
                return;
            }

            int n = burst.Count;
            if (n < 1 || n > 3)
            {
                return;
            }

            DateTime stateTime = this.EmitNodeFire(
                status: $"{PressSameStatusPrefix}val:{n}",
                evidenceId: $"{PressSameStatusPrefix}val:{n}",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);

            if (n < 3)
            {
                return;
            }

            // Outcome must not precede the val:3 State. Idle reset follows the regulation post.
            DateTime regulationTime = EnsureStrictlyIncreasing(
                stateTime > originatingTime ? stateTime : originatingTime,
                ref this.lastRegulationOriginatingTime);
            this.RegulationDecisionWithBatteryOut.Post(
                (LogigramRegulation.Alpha, key.BatteryId, key.PersonId),
                regulationTime);
            this.AlphaDecisionEmitCount++;

            this.EmitCycleIdle(key, regulationTime);
        }

        private void TryCountPressSameSameSelect((int BatteryId, int PersonId) key, DateTime originatingTime)
        {
            if (!this.pressSameLatchedByCycle.Contains(key))
            {
                return;
            }

            // When 4.7 Validation×3 is still live it owns this press — no same-select emit/Alpha.
            if (this.pressSameBurstByCycle.TryGetValue(key, out PressSameBurst validationBurst)
                && !validationBurst.Aborted)
            {
                return;
            }

            // EMPTY_BASELINE: pair detector never counts; Validation×3 still owns empty-baseline Alpha.
            if (!this.baselineSelectByCycle.TryGetValue(key, out string baseline)
                || string.IsNullOrEmpty(baseline))
            {
                return;
            }

            if (!this.pressSameLatchOtByCycle.TryGetValue(key, out DateTime latchOt)
                || !this.lastSelectByCycle.TryGetValue(key, out (string Selection, DateTime Time) lastSelect)
                || lastSelect.Time < latchOt
                || !IsWithinSelectPair(lastSelect.Time, originatingTime)
                || !string.Equals(lastSelect.Selection ?? string.Empty, baseline, StringComparison.Ordinal))
            {
                return;
            }

            if (!this.pressSameSameSelectBurstByCycle.TryGetValue(key, out PressSameBurst burst)
                || burst.Aborted)
            {
                // REARM: fresh burst after MODULE_ATTR / late seal (4.7 stays Aborted).
                burst = new PressSameBurst();
                this.pressSameSameSelectBurstByCycle[key] = burst;
            }

            if (!burst.WindowStart.HasValue)
            {
                burst.WindowStart = originatingTime;
                burst.Count = 1;
            }
            else if (IsWithinAlphaWindow(burst.WindowStart.Value, originatingTime))
            {
                burst.Count++;
            }
            else
            {
                burst.Aborted = true;
                return;
            }

            // One Select satisfies at most one Validation pair.
            this.lastSelectByCycle.Remove(key);

            int n = burst.Count;
            if (n < 1 || n > 3)
            {
                return;
            }

            DateTime stateTime = this.EmitNodeFire(
                status: $"{PressSameStatusPrefix}val:{n}",
                evidenceId: $"{PressSameStatusPrefix}val:{n}",
                originatingTime: originatingTime,
                batteryId: key.BatteryId,
                personId: key.PersonId);

            if (n < 3)
            {
                return;
            }

            DateTime regulationTime = EnsureStrictlyIncreasing(
                stateTime > originatingTime ? stateTime : originatingTime,
                ref this.lastRegulationOriginatingTime);
            this.RegulationDecisionWithBatteryOut.Post(
                (LogigramRegulation.Alpha, key.BatteryId, key.PersonId),
                regulationTime);
            this.AlphaDecisionEmitCount++;

            this.EmitCycleIdle(key, regulationTime);
        }

        private void AbortPressSameBurstsAttributedToModule(int batteryId, DateTime moduleTime)
        {
            var matched = new List<(int BatteryId, int PersonId)>();
            foreach ((int BatteryId, int PersonId) key in this.pressSameLatchedByCycle)
            {
                if (key.BatteryId == batteryId && this.PersonCoArrivesWithModule(key, moduleTime))
                {
                    matched.Add(key);
                }
            }

            foreach ((int BatteryId, int PersonId) key in matched)
            {
                this.AbortPressSameValidationBurst(key);
                this.AbortPressSameSameSelectBurst(key);
            }
        }

        private void AbortPressSameValidationBurst((int BatteryId, int PersonId) key)
        {
            if (!this.pressSameLatchedByCycle.Contains(key))
            {
                return;
            }

            if (!this.pressSameBurstByCycle.TryGetValue(key, out PressSameBurst burst))
            {
                burst = new PressSameBurst();
                this.pressSameBurstByCycle[key] = burst;
            }

            // Stay on Press-same. Clear this person's ×3 only; the other person is a different key.
            burst.Aborted = true;
            burst.Count = 0;
            burst.WindowStart = null;
        }

        private void AbortPressSameSameSelectBurst((int BatteryId, int PersonId) key)
        {
            if (!this.pressSameLatchedByCycle.Contains(key))
            {
                return;
            }

            if (!this.pressSameSameSelectBurstByCycle.TryGetValue(key, out PressSameBurst burst))
            {
                burst = new PressSameBurst();
                this.pressSameSameSelectBurstByCycle[key] = burst;
            }

            // Stay on Press-same. Same-select can re-arm on the next qualifying pair (unlike 4.7).
            burst.Aborted = true;
            burst.Count = 0;
            burst.WindowStart = null;
        }

        private bool PersonCoArrivesWithModule((int BatteryId, int PersonId) key, DateTime moduleTime)
        {
            if (this.lastSelectByCycle.TryGetValue(key, out (string Selection, DateTime Time) select)
                && IsWithinSelectPair(select.Time, moduleTime))
            {
                return true;
            }

            if (this.lastValidationOtByCycle.TryGetValue(key, out DateTime validationTime)
                && IsWithinSelectPair(validationTime, moduleTime))
            {
                return true;
            }

            return false;
        }

        private bool IsNewModuleWithinSelectPair(int batteryId, DateTime originatingTime)
        {
            return this.lastNewModuleOtByBattery.TryGetValue(batteryId, out DateTime moduleTime)
                && IsWithinSelectPair(moduleTime, originatingTime);
        }

        private static bool IsWithinAlphaWindow(DateTime first, DateTime candidate)
        {
            double deltaMs = (candidate - first).TotalMilliseconds;
            return deltaMs >= 0 && deltaMs <= AlphaWindowMs;
        }

        /// <summary>
        /// IGNORE_VALIDATION_SELECT: SelectModule payloads whose text (after optional <c>1_</c>/<c>2_</c>)
        /// equals "Bouton de validation" (case-insensitive) do not leave Press-same and do not emit Beta.
        /// </summary>
        private static bool IsValidationSelectLabel(string selection)
        {
            if (string.IsNullOrEmpty(selection))
            {
                return false;
            }

            string label = selection;
            if (label.Length >= 2
                && (label[0] == '1' || label[0] == '2')
                && label[1] == '_')
            {
                label = label.Substring(2);
            }

            label = label.Trim();
            return string.Equals(label, "Bouton de validation", StringComparison.OrdinalIgnoreCase);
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
        /// Legacy IdlePrime receiver: emit idle for batteries whose Spawn equals the prime OT
        /// (unit tests). Prefer <see cref="IdlePrimeTopic"/> on the ordered stream in Analysis.
        /// </summary>
        private void EmitIdleStates(DateTime primeOriginatingTime)
        {
            if (this.batteryScopes.Count == 0)
            {
                this.EmitIdleForBatteryId(batteryId: 0, primeOriginatingTime);
                return;
            }

            foreach ((int batteryId, DateTime start, DateTime _) in this.batteryScopes)
            {
                DateTime time = start != DateTime.MinValue ? start : primeOriginatingTime;
                if (time != primeOriginatingTime)
                {
                    continue;
                }

                this.EmitIdleForBatteryId(batteryId, time);
            }
        }

        private void EmitIdleForBatteryId(int batteryId, DateTime originatingTime)
        {
            if (!this.idleEmittedBatteries.Add(batteryId))
            {
                return;
            }

            this.EmitIdleForBattery(batteryId, originatingTime, personId: 1);
            this.EmitIdleForBattery(batteryId, originatingTime.AddMilliseconds(1), personId: 2);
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

        private sealed class PendingGazeWindow
        {
            public int BatteryId { get; set; }

            public int PersonId { get; set; }

            public DateTime WindowStart { get; set; }

            public DateTime Deadline { get; set; }

            public double DwellMs { get; set; }

            public DateTime? LastSampleTime { get; set; }

            public bool LastWasHit { get; set; }
        }

        private sealed class PressSameBurst
        {
            public int Count { get; set; }

            public DateTime? WindowStart { get; set; }

            public bool Aborted { get; set; }
        }
    }
}
