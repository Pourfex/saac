// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.

namespace SAAC.Visualizations
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.ComponentModel;
    using System.Runtime.Serialization;
    using System.Windows;
    using Microsoft.Psi.Visualization;
    using Microsoft.Psi.Visualization.Data;
    using Microsoft.Psi.Visualization.Helpers;
    using Microsoft.Psi.Visualization.Navigation;
    using Microsoft.Psi.Visualization.VisualizationObjects;
    using Microsoft.Psi.Visualization.VisualizationPanels;
    using SAAC.Visualizations.Views;

    /// <summary>
    /// Instant-at-cursor Canvas feed for the Casper starter trio:
    /// <c>Module status</c>, <c>M1-Validation</c>, and <c>M2-Validation</c>.
    /// The primary stream is Module status; Validation topics are companion subscriptions.
    /// </summary>
    [VisualizationObject("Event Feed")]
    [VisualizationPanelType(VisualizationPanelType.Canvas)]
    public class EventFeedVisualizationObject : StreamValueVisualizationObject<ValueTuple<int, string>>
    {
        /// <summary>Exact Casper primary topic name.</summary>
        public const string ModuleStatusTopicName = "Module status";

        /// <summary>Exact Casper person-1 validation topic name.</summary>
        public const string M1ValidationTopicName = "M1-Validation";

        /// <summary>Exact Casper person-2 validation topic name.</summary>
        public const string M2ValidationTopicName = "M2-Validation";

        /// <summary>Starter topics in stable display order.</summary>
        public static readonly string[] StarterTopics =
        {
            ModuleStatusTopicName,
            M1ValidationTopicName,
            M2ValidationTopicName,
        };

        private readonly ObservableCollection<EventFeedRow> mutableRows;
        private readonly EventFeedRow moduleStatusRow;
        private readonly Dictionary<string, ValidationTopicState> validationTopics;

        private bool moduleStatusTopicAvailable;
        private bool hasHeldModuleStatus;
        private ValueTuple<int, string> heldModuleStatus;
        private DateTime heldModuleStatusTime = DateTime.MinValue;

        /// <summary>
        /// Initializes a new instance of the <see cref="EventFeedVisualizationObject"/> class.
        /// </summary>
        public EventFeedVisualizationObject()
        {
            this.moduleStatusRow = new EventFeedRow(ModuleStatusTopicName);
            var m1Row = new EventFeedRow(M1ValidationTopicName);
            var m2Row = new EventFeedRow(M2ValidationTopicName);
            this.mutableRows = new ObservableCollection<EventFeedRow>
            {
                this.moduleStatusRow,
                m1Row,
                m2Row,
            };
            this.Rows = new ReadOnlyObservableCollection<EventFeedRow>(this.mutableRows);
            this.validationTopics = new Dictionary<string, ValidationTopicState>(StringComparer.Ordinal)
            {
                [M1ValidationTopicName] = new ValidationTopicState(m1Row),
                [M2ValidationTopicName] = new ValidationTopicState(m2Row),
            };
        }

        /// <summary>Gets the ordered topic-row model used by the feed view.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public ReadOnlyObservableCollection<EventFeedRow> Rows { get; }

        /// <inheritdoc />
        [Browsable(false)]
        [IgnoreDataMember]
        public override DataTemplate DefaultViewTemplate =>
            XamlHelper.CreateTemplate(this.GetType(), typeof(EventFeedVisualizationObjectView));

        /// <summary>Formats the raw Module status tuple without inventing a module id or status.</summary>
        /// <param name="value">Persisted Module status value.</param>
        /// <returns>Module id and status text.</returns>
        public static string FormatModuleStatus(ValueTuple<int, string> value) =>
            $"id={value.Item1}; status={value.Item2 ?? string.Empty}";

        /// <summary>Formats a raw Validation value using invariant lower-case boolean text.</summary>
        /// <param name="value">Persisted Validation value.</param>
        /// <returns><c>true</c> or <c>false</c>.</returns>
        public static string FormatValidation(bool value) => value ? "true" : "false";

        /// <summary>
        /// Checks the primary binding name. The Casper spelling is exact and is never normalized.
        /// </summary>
        /// <param name="streamName">Bound stream name.</param>
        /// <returns>True only for exact <c>Module status</c>.</returns>
        public static bool IsModuleStatusStream(string? streamName) =>
            string.Equals(streamName, ModuleStatusTopicName, StringComparison.Ordinal);

        /// <summary>
        /// Applies one cursor sample to a timeline-aware hold. A prior value remains visible while the
        /// playhead is at or after its originating time and clears when rewound before it.
        /// </summary>
        /// <typeparam name="T">Persisted topic payload type.</typeparam>
        /// <param name="dataAvailable">Whether the cursor sample is available.</param>
        /// <param name="cursorValue">Cursor sample value.</param>
        /// <param name="cursorMessageTime">Originating time of the cursor sample.</param>
        /// <param name="playhead">Current navigator cursor time.</param>
        /// <param name="previousHasValue">Whether a prior value is held.</param>
        /// <param name="previousValue">Prior held value.</param>
        /// <param name="previousHeldTime">Originating time of the prior held value.</param>
        /// <param name="heldValue">Resulting held value.</param>
        /// <param name="heldTime">Originating time of the resulting held value.</param>
        /// <returns>True when a value exists at or before the playhead.</returns>
        public static bool HoldValueAtOrBefore<T>(
            bool dataAvailable,
            T cursorValue,
            DateTime cursorMessageTime,
            DateTime playhead,
            bool previousHasValue,
            T previousValue,
            DateTime previousHeldTime,
            out T heldValue,
            out DateTime heldTime)
        {
            if (dataAvailable && cursorMessageTime <= playhead)
            {
                heldValue = cursorValue;
                heldTime = cursorMessageTime;
                return true;
            }

            if (previousHasValue && previousHeldTime <= playhead)
            {
                heldValue = previousValue;
                heldTime = previousHeldTime;
                return true;
            }

            heldValue = default!;
            heldTime = DateTime.MinValue;
            return false;
        }

        /// <summary>
        /// Orders companion partition candidates: primary partition, other partitions in the same store,
        /// then every remaining partition. Duplicate partition names are removed.
        /// </summary>
        /// <param name="primaryPartitionName">Partition containing the bound Module status stream.</param>
        /// <param name="primaryStorePath">Store path of the bound Module status stream.</param>
        /// <param name="primaryStoreName">Store name of the bound Module status stream.</param>
        /// <param name="partitions">Available partition name, store path, and store name tuples.</param>
        /// <returns>Partition names in fallback search order.</returns>
        public static IReadOnlyList<string> GetCompanionPartitionSearchOrder(
            string? primaryPartitionName,
            string? primaryStorePath,
            string? primaryStoreName,
            IEnumerable<Tuple<string, string, string>> partitions)
        {
            var ordered = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void Add(string? partitionName)
            {
                if (!string.IsNullOrEmpty(partitionName) && seen.Add(partitionName!))
                {
                    ordered.Add(partitionName!);
                }
            }

            Add(primaryPartitionName);

            var snapshot = new List<Tuple<string, string, string>>(partitions
                ?? Array.Empty<Tuple<string, string, string>>());
            foreach (Tuple<string, string, string> partition in snapshot)
            {
                bool sameStore =
                    (!string.IsNullOrEmpty(primaryStorePath)
                        && string.Equals(partition.Item2, primaryStorePath, StringComparison.OrdinalIgnoreCase))
                    || (!string.IsNullOrEmpty(primaryStoreName)
                        && string.Equals(partition.Item3, primaryStoreName, StringComparison.OrdinalIgnoreCase));
                if (sameStore)
                {
                    Add(partition.Item1);
                }
            }

            foreach (Tuple<string, string, string> partition in snapshot)
            {
                Add(partition.Item1);
            }

            return ordered;
        }

        /// <summary>
        /// Sets a Validation companion cursor value. Used by companion callbacks and deterministic tests.
        /// Null means the topic exists but has no event at/before the current cursor.
        /// </summary>
        /// <param name="topicName">Exact starter Validation topic name.</param>
        /// <param name="value">Validation value, or null for an honest empty row.</param>
        public void SetCurrentValidation(string topicName, bool? value)
        {
            if (!this.validationTopics.TryGetValue(topicName, out ValidationTopicState? state))
            {
                throw new ArgumentException("Only starter Validation topics are supported.", nameof(topicName));
            }

            DateTime playhead = this.Navigator?.Cursor ?? DateTime.MinValue;
            DateTime messageTime = value.HasValue ? playhead : DateTime.MinValue;
            state.TopicAvailable = true;
            if (!value.HasValue)
            {
                state.HasHeldValue = false;
                state.HeldValue = default;
                state.HeldTime = DateTime.MinValue;
                state.Row.Update(topicAvailable: true, hasValue: false, valueText: null);
                return;
            }

            this.ApplyValidationCursor(state, value.HasValue, value.GetValueOrDefault(), messageTime, playhead);
        }

        /// <inheritdoc />
        protected override void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(sender, e);

            // The base constructor raises CursorEpsilon changes before this derived type's fields are initialized.
            if (this.validationTopics == null)
            {
                return;
            }

            if (e.PropertyName == nameof(this.CurrentValue) ||
                e.PropertyName == nameof(this.CurrentData) ||
                e.PropertyName == nameof(this.CurrentOriginatingTime))
            {
                this.ApplyModuleStatusCursor();
            }

            if (e.PropertyName == nameof(this.CursorEpsilon))
            {
                foreach (ValidationTopicState state in this.validationTopics.Values)
                {
                    if (state.StreamSource != null)
                    {
                        this.UnregisterValidationSubscriber(state);
                        this.RegisterValidationCompanion(state, state.StreamSource);
                    }
                }
            }
        }

        /// <inheritdoc />
        protected override void OnCursorChanged(object sender, NavigatorTimeChangedEventArgs e)
        {
            base.OnCursorChanged(sender, e);
            this.ApplyModuleStatusCursor();
            foreach (ValidationTopicState state in this.validationTopics.Values)
            {
                this.ApplyValidationCursor(
                    state,
                    dataAvailable: false,
                    cursorValue: default,
                    cursorMessageTime: DateTime.MinValue,
                    playhead: e.NewTime);
            }
        }

        /// <inheritdoc />
        protected override void OnStreamBound()
        {
            base.OnStreamBound();
            bool validPrimary = IsModuleStatusStream(this.SourceStreamName);
            this.moduleStatusTopicAvailable = validPrimary && this.StreamSource != null;
            this.ApplyModuleStatusCursor();
            if (validPrimary)
            {
                this.TryBindValidationCompanions();
            }
            else
            {
                this.UnregisterValidationCompanions();
            }
        }

        /// <inheritdoc />
        protected override void OnStreamUnbound()
        {
            this.UnregisterValidationCompanions();
            this.moduleStatusTopicAvailable = false;
            this.hasHeldModuleStatus = false;
            this.heldModuleStatus = default;
            this.heldModuleStatusTime = DateTime.MinValue;
            this.UpdateModuleStatusRow();
            base.OnStreamUnbound();
        }

        private void ApplyModuleStatusCursor()
        {
            DateTime playhead = this.Navigator?.Cursor
                ?? (this.HasCurrentValue ? this.CurrentOriginatingTime : DateTime.MinValue);
            bool bindingNameValid = this.StreamBinding == null || IsModuleStatusStream(this.SourceStreamName);
            bool dataAvailable = bindingNameValid && this.HasCurrentValue;
            ValueTuple<int, string> cursorValue = dataAvailable ? this.CurrentData : default;
            DateTime messageTime = dataAvailable ? this.CurrentOriginatingTime : DateTime.MinValue;

            if (dataAvailable)
            {
                this.moduleStatusTopicAvailable = true;
                cursorValue = new ValueTuple<int, string>(cursorValue.Item1, cursorValue.Item2);
            }

            this.hasHeldModuleStatus = HoldValueAtOrBefore(
                dataAvailable,
                cursorValue,
                messageTime,
                playhead,
                this.hasHeldModuleStatus,
                this.heldModuleStatus,
                this.heldModuleStatusTime,
                out this.heldModuleStatus,
                out this.heldModuleStatusTime);

            this.UpdateModuleStatusRow();
        }

        private void UpdateModuleStatusRow() =>
            this.moduleStatusRow.Update(
                this.moduleStatusTopicAvailable,
                this.hasHeldModuleStatus,
                this.hasHeldModuleStatus ? FormatModuleStatus(this.heldModuleStatus) : null);

        private void TryBindValidationCompanions()
        {
            foreach (ValidationTopicState state in this.validationTopics.Values)
            {
                this.ResetValidationState(state, topicAvailable: false);
                try
                {
                    StreamSource? source = this.FindCompanionStreamSource(state.Row.TopicName);
                    if (source == null)
                    {
                        continue;
                    }

                    state.StreamSource = source;
                    state.TopicAvailable = true;
                    state.Row.Update(topicAvailable: true, hasValue: false, valueText: null);
                    this.RegisterValidationCompanion(state, source);
                }
                catch (Exception)
                {
                    // A missing topic or wrong payload type remains an honest missing row.
                    this.ResetValidationState(state, topicAvailable: false);
                }
            }
        }

        private StreamSource? FindCompanionStreamSource(string topicName)
        {
            if (this.StreamBinding == null)
            {
                return null;
            }

            var session = VisualizationContext.Instance?.DatasetViewModel?.CurrentSessionViewModel;
            if (session == null)
            {
                return null;
            }

            var partitions = new List<Tuple<string, string, string>>();
            foreach (var partition in session.PartitionViewModels)
            {
                partitions.Add(Tuple.Create(
                    partition.Name ?? string.Empty,
                    partition.StorePath ?? string.Empty,
                    partition.StoreName ?? string.Empty));
            }

            string primaryStorePath = this.StreamSource?.StorePath ?? string.Empty;
            string primaryStoreName = this.StreamSource?.StoreName ?? string.Empty;
            IReadOnlyList<string> searchOrder = GetCompanionPartitionSearchOrder(
                this.StreamBinding.PartitionName,
                primaryStorePath,
                primaryStoreName,
                partitions);
            foreach (string partitionName in searchOrder)
            {
                StreamSource? source = session.CreateStreamSource(
                    new StreamBinding(topicName, partitionName),
                    null,
                    null);
                if (source != null)
                {
                    return source;
                }
            }

            return null;
        }

        private void RegisterValidationCompanion(ValidationTopicState state, StreamSource source)
        {
            if (this.Navigator == null)
            {
                this.ResetValidationState(state, topicAvailable: false);
                return;
            }

            state.SubscriberId = DataManager.Instance.RegisterStreamValueSubscriber<bool>(
                source,
                this.CursorEpsilon,
                (dataAvailable, value, originatingTime, creationTime) =>
                    this.OnValidationReceived(state, dataAvailable, value, originatingTime),
                this.Navigator.ViewRange.AsTimeInterval);

            DataManager.Instance.ReadAndPublishStreamValue(this.Navigator.Cursor);
        }

        private void OnValidationReceived(
            ValidationTopicState state,
            bool dataAvailable,
            bool value,
            DateTime originatingTime)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (state.SubscriberId == Guid.Empty)
                    {
                        return;
                    }

                    DateTime currentPlayhead = this.Navigator?.Cursor ?? DateTime.MinValue;
                    this.ApplyValidationCursor(state, dataAvailable, value, originatingTime, currentPlayhead);
                }));
            }
            else
            {
                DateTime currentPlayhead = this.Navigator?.Cursor ?? DateTime.MinValue;
                this.ApplyValidationCursor(state, dataAvailable, value, originatingTime, currentPlayhead);
            }
        }

        private void ApplyValidationCursor(
            ValidationTopicState state,
            bool dataAvailable,
            bool cursorValue,
            DateTime cursorMessageTime,
            DateTime playhead)
        {
            state.HasHeldValue = HoldValueAtOrBefore(
                dataAvailable,
                cursorValue,
                cursorMessageTime,
                playhead,
                state.HasHeldValue,
                state.HeldValue,
                state.HeldTime,
                out bool heldValue,
                out DateTime heldTime);
            state.HeldValue = heldValue;
            state.HeldTime = heldTime;
            state.Row.Update(
                state.TopicAvailable,
                state.HasHeldValue,
                state.HasHeldValue ? FormatValidation(state.HeldValue) : null);
        }

        private void UnregisterValidationCompanions()
        {
            foreach (ValidationTopicState state in this.validationTopics.Values)
            {
                this.UnregisterValidationSubscriber(state);
                this.ResetValidationState(state, topicAvailable: false);
            }
        }

        private void UnregisterValidationSubscriber(ValidationTopicState state)
        {
            if (state.SubscriberId != Guid.Empty)
            {
                DataManager.Instance.UnregisterStreamValueSubscriber<bool>(state.SubscriberId);
                state.SubscriberId = Guid.Empty;
            }
        }

        private void ResetValidationState(ValidationTopicState state, bool topicAvailable)
        {
            this.UnregisterValidationSubscriber(state);
            state.StreamSource = null;
            state.TopicAvailable = topicAvailable;
            state.HasHeldValue = false;
            state.HeldValue = default;
            state.HeldTime = DateTime.MinValue;
            state.Row.Update(topicAvailable, hasValue: false, valueText: null);
        }

        private sealed class ValidationTopicState
        {
            public ValidationTopicState(EventFeedRow row)
            {
                this.Row = row;
            }

            public EventFeedRow Row { get; }

            public bool TopicAvailable { get; set; }

            public bool HasHeldValue { get; set; }

            public bool HeldValue { get; set; }

            public DateTime HeldTime { get; set; } = DateTime.MinValue;

            public Guid SubscriberId { get; set; } = Guid.Empty;

            public StreamSource? StreamSource { get; set; }
        }
    }
}
