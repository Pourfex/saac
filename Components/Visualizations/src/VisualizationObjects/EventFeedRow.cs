// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.

namespace SAAC.Visualizations
{
    using System;
    using System.ComponentModel;
    using System.Runtime.CompilerServices;

    /// <summary>
    /// One display row in the extensible Casper event feed.
    /// </summary>
    public sealed class EventFeedRow : INotifyPropertyChanged
    {
        /// <summary>Honest label when a topic cannot be found in the open Dataset.</summary>
        public const string MissingTopicDisplayText = "missing topic";

        /// <summary>Honest label when a topic exists but has no message at or before the cursor.</summary>
        public const string EmptyEventDisplayText = "no event at/before cursor";

        private bool topicAvailable;
        private bool hasValue;
        private string valueText = string.Empty;

        /// <summary>
        /// Initializes a new instance of the <see cref="EventFeedRow"/> class.
        /// </summary>
        /// <param name="topicName">Exact persisted Casper topic name.</param>
        public EventFeedRow(string topicName)
        {
            this.TopicName = topicName ?? throw new ArgumentNullException(nameof(topicName));
        }

        /// <inheritdoc />
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Gets the exact persisted Casper topic name.</summary>
        public string TopicName { get; }

        /// <summary>Gets a value indicating whether the topic was found in the open Dataset.</summary>
        public bool TopicAvailable => this.topicAvailable;

        /// <summary>Gets a value indicating whether an event is held at or before the cursor.</summary>
        public bool HasValue => this.hasValue;

        /// <summary>Gets the honest row display text.</summary>
        public string DisplayText => FormatDisplayText(this.topicAvailable, this.hasValue, this.valueText);

        /// <summary>
        /// Formats a row without conflating a missing topic with a cursor before the first event.
        /// </summary>
        /// <param name="topicAvailable">Whether the exact topic exists in the open Dataset.</param>
        /// <param name="hasValue">Whether a value exists at or before the cursor.</param>
        /// <param name="valueText">Formatted raw value when present.</param>
        /// <returns>The raw value or an honest missing/empty label.</returns>
        public static string FormatDisplayText(bool topicAvailable, bool hasValue, string? valueText)
        {
            if (!topicAvailable)
            {
                return MissingTopicDisplayText;
            }

            return hasValue ? valueText ?? string.Empty : EmptyEventDisplayText;
        }

        /// <summary>Updates availability and held-value state for this row.</summary>
        /// <param name="topicAvailable">Whether the exact topic exists in the open Dataset.</param>
        /// <param name="hasValue">Whether a value exists at or before the cursor.</param>
        /// <param name="valueText">Formatted raw value when present.</param>
        internal void Update(bool topicAvailable, bool hasValue, string? valueText)
        {
            this.topicAvailable = topicAvailable;
            this.hasValue = topicAvailable && hasValue;
            this.valueText = this.hasValue ? valueText ?? string.Empty : string.Empty;
            this.OnPropertyChanged(nameof(this.TopicAvailable));
            this.OnPropertyChanged(nameof(this.HasValue));
            this.OnPropertyChanged(nameof(this.DisplayText));
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
