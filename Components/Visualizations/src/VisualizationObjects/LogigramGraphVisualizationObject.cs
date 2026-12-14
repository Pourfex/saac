// Licensed under the CeCILL-C License. See LICENSE.md file in the project root for full license information.
// This software is distributed under the CeCILL-C FREE SOFTWARE LICENSE AGREEMENT.
// See https://cecill.info/licences/Licence_CeCILL-C_V1-en.html for details.

namespace SAAC.Visualizations
{
    using System;
    using System.Collections.ObjectModel;
    using System.ComponentModel;
    using System.Globalization;
    using System.Runtime.Serialization;
    using System.Text.RegularExpressions;
    using System.Windows;
    using Microsoft.Psi.Visualization;
    using Microsoft.Psi.Visualization.Data;
    using Microsoft.Psi.Visualization.Helpers;
    using Microsoft.Psi.Visualization.Navigation;
    using Microsoft.Psi.Visualization.VisualizationObjects;
    using Microsoft.Psi.Visualization.VisualizationPanels;
    using SAAC.Logigram1;
    using SAAC.Visualizations.Views;

    /// <summary>
    /// Canvas Logigram graph at the playhead for one Battery under view: Gamma 1→2→3→C plus
    /// AlphaBeta Idle / Entry / Gazed / Not-gazed / Press-same / Press-different on the same panel (EXTEND_GRAPH).
    /// ONE_PANEL_TWO_SKELETONS: stacked person-1 (yellow) and person-2 (orange) skeletons.
    /// In-panel Battery picker: <c>auto</c> (default) follows the cursor State's BatteryId, or pin a BatteryId.
    /// Primary bind is <see cref="LogigramState"/>; <see cref="LogigramOutcome"/> is a paired cursor value
    /// (auto-subscribed from the same partition when present) that lights terminal C for Gamma only
    /// when Outcome.BatteryId matches <see cref="EffectiveBatteryId"/> and Outcome.PersonId matches the row.
    /// CURSOR_ONLY / PARSE_STATUS — never invents regulation or accumulates prior nodes.
    /// AB_LABEL prefixes <c>ab-idle:</c> / <c>ab-entry:</c> / <c>ab-gazed:</c> / <c>ab-not-gazed:</c> /
    /// <c>ab-press-same:</c> / <c>ab-press-different:</c> do not collide with Gamma <c>node-N:</c>.
    /// Idle unlights when entry State is current at the playhead.
    /// </summary>
    [VisualizationObject("Logigram Graph")]
    [VisualizationPanelType(VisualizationPanelType.Canvas)]
    public class LogigramGraphVisualizationObject : StreamValueVisualizationObject<LogigramState>
    {
        /// <summary>
        /// Honest label when the cursor has no State message (unbound, gap, or empty store).
        /// </summary>
        public const string EmptyDisplayText = "no graph state";

        /// <summary>
        /// In-panel picker value for auto-follow (cursor Battery).
        /// </summary>
        public const string AutoBatteryFocusLabel = "auto";

        /// <summary>
        /// Label when the cursor State belongs to a different Battery than <see cref="EffectiveBatteryId"/>.
        /// </summary>
        public const string OtherBatteryDisplayTextPrefix = "other Battery (under view BatteryId=";

        /// <summary>
        /// Static Gamma-path skeleton node numbers (GRAPH_SCOPE = GAMMA_PATH). Easy to extend later.
        /// </summary>
        public static readonly int[] GammaPathNodeNumbers = { 1, 2, 3 };

        /// <summary>Terminal C label on the Gamma path.</summary>
        public const string TerminalCLabel = "C";

        /// <summary>AlphaBeta Idle skeleton label.</summary>
        public const string AlphaBetaIdleLabel = "Idle";

        /// <summary>AlphaBeta Entry skeleton label.</summary>
        public const string AlphaBetaEntryLabel = "Entry";

        /// <summary>AlphaBeta Gazed skeleton label.</summary>
        public const string AlphaBetaGazedLabel = "Gazed";

        /// <summary>AlphaBeta Not-gazed skeleton label.</summary>
        public const string AlphaBetaNotGazedLabel = "Not-gazed";

        /// <summary>AlphaBeta Press-same skeleton label.</summary>
        public const string AlphaBetaPressSameLabel = "Press-same";

        /// <summary>AlphaBeta Press-different skeleton label.</summary>
        public const string AlphaBetaPressDifferentLabel = "Press-different";

        /// <summary>Status prefix for Idle (AB_LABEL).</summary>
        public const string AlphaBetaIdleStatusPrefix = "ab-idle:";

        /// <summary>Status prefix for Entry (AB_ENTRY).</summary>
        public const string AlphaBetaEntryStatusPrefix = "ab-entry:";

        /// <summary>Status prefix for Gazed (AB_LABEL).</summary>
        public const string AlphaBetaGazedStatusPrefix = "ab-gazed:";

        /// <summary>Status prefix for Not-gazed (AB_LABEL).</summary>
        public const string AlphaBetaNotGazedStatusPrefix = "ab-not-gazed:";

        /// <summary>Status prefix for Press-same (AB_LABEL).</summary>
        public const string AlphaBetaPressSameStatusPrefix = "ab-press-same:";

        /// <summary>Status prefix for Press-different (AB_LABEL).</summary>
        public const string AlphaBetaPressDifferentStatusPrefix = "ab-press-different:";

        /// <summary>Person 1 highlight fill (yellow).</summary>
        public const string Person1HighlightColor = "#FFCC00";

        /// <summary>Person 2 highlight fill (orange).</summary>
        public const string Person2HighlightColor = "#E87A2E";

        private static readonly Regex NodeStatusPrefix = new Regex(@"^node-(\d+)", RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private bool followCursorBattery = true;
        private int batteryId = 1;
        private int? autoTargetBatteryId;
        private int lastAppliedEffectiveBatteryId = int.MinValue;
        private LogigramState? heldStatePerson1;
        private DateTime heldStatePerson1Time = DateTime.MinValue;
        private LogigramState? heldStatePerson2;
        private DateTime heldStatePerson2Time = DateTime.MinValue;
        private LogigramOutcome? heldOutcomePerson1;
        private DateTime heldOutcomePerson1Time = DateTime.MinValue;
        private LogigramOutcome? heldOutcomePerson2;
        private DateTime heldOutcomePerson2Time = DateTime.MinValue;
        private Guid outcomeSubscriberId = Guid.Empty;
        private StreamSource? outcomeStreamSource;

        /// <summary>
        /// Initializes a new instance of the <see cref="LogigramGraphVisualizationObject"/> class.
        /// </summary>
        public LogigramGraphVisualizationObject()
        {
            this.BatteryFocusOptions = new ObservableCollection<string> { AutoBatteryFocusLabel };
        }

        /// <summary>
        /// Gets the in-panel Battery picker options (<see cref="AutoBatteryFocusLabel"/> plus seen / pinned ids).
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public ObservableCollection<string> BatteryFocusOptions { get; }

        /// <summary>
        /// Gets or sets the in-panel Battery picker selection: <see cref="AutoBatteryFocusLabel"/> (default)
        /// or a pinned BatteryId string.
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public string SelectedBatteryFocus
        {
            get => this.followCursorBattery
                ? AutoBatteryFocusLabel
                : this.batteryId.ToString(CultureInfo.InvariantCulture);
            set => this.ApplyBatteryFocusSelection(value);
        }

        /// <summary>
        /// Gets or sets a value indicating whether the panel follows the cursor State's BatteryId
        /// (<c>true</c>, default) or uses the pinned <see cref="BatteryId"/> (<c>false</c>).
        /// </summary>
        [DataMember]
        [DisplayName("Follow Cursor Battery")]
        [Description("When true (default), under-view Battery follows the State under the cursor. When false, uses BatteryId as a pin.")]
        public bool FollowCursorBattery
        {
            get => this.followCursorBattery;
            set
            {
                if (this.followCursorBattery == value)
                {
                    return;
                }

                // Leaving auto: pin last clear target when present; never invent Battery 1 with no target.
                if (this.followCursorBattery && !value)
                {
                    int pinId = this.autoTargetBatteryId ?? 0;
                    if (pinId > 0)
                    {
                        if (this.batteryId != pinId)
                        {
                            this.batteryId = pinId;
                            this.RaisePropertyChanged(nameof(this.BatteryId));
                        }

                        this.RememberBatteryId(pinId);
                    }
                    else if (this.batteryId != 0)
                    {
                        this.batteryId = 0;
                        this.RaisePropertyChanged(nameof(this.BatteryId));
                    }
                }

                this.Set(nameof(this.FollowCursorBattery), ref this.followCursorBattery, value);
                this.OnBatteryFocusChanged();
            }
        }

        /// <summary>
        /// Gets or sets the pinned BatteryId used when <see cref="FollowCursorBattery"/> is false.
        /// While scrubbing a pinned Battery, holds the last matching message per PersonId whose originating
        /// time is still at or before the playhead (other-Battery cursor values are ignored).
        /// </summary>
        [DataMember]
        [DisplayName("BatteryId")]
        [Description("Pinned Battery under view when Follow Cursor Battery is false. Ignored while auto-follow is on.")]
        public int BatteryId
        {
            get => this.batteryId;
            set
            {
                if (this.batteryId == value)
                {
                    return;
                }

                this.Set(nameof(this.BatteryId), ref this.batteryId, value);
                this.RememberBatteryId(value);
                if (!this.followCursorBattery)
                {
                    this.OnBatteryFocusChanged();
                }
                else
                {
                    this.RaisePropertyChanged(nameof(this.SelectedBatteryFocus));
                }
            }
        }

        /// <summary>
        /// Gets the effective Battery under view: cursor-followed target when auto, else pinned <see cref="BatteryId"/>.
        /// Zero when auto has no clear target yet (honest empty — never invents a Battery).
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public int EffectiveBatteryId
        {
            get
            {
                if (this.followCursorBattery)
                {
                    return this.autoTargetBatteryId ?? 0;
                }

                return this.batteryId;
            }
        }

        /// <summary>
        /// Gets a value indicating whether auto-follow has a clear Battery target from the cursor.
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool HasAutoTarget => this.autoTargetBatteryId.HasValue;

        /// <summary>
        /// Gets the in-panel under-view label (honest empty when there is no clear Battery).
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public string UnderViewBatteryLabel =>
            this.EffectiveBatteryId > 0
                ? $"under view: {this.EffectiveBatteryId}"
                : "under view: (none)";

        /// <summary>
        /// Gets the combined status label for both persons under the viewed Battery (or honest empty).
        /// </summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public string DisplayText => FormatDisplayText(
            this.heldStatePerson1,
            this.heldStatePerson2,
            this.EffectiveBatteryId);

        /// <summary>Gets person-1 status line for the stacked skeleton label.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public string Person1DisplayText => FormatPersonDisplayText(this.heldStatePerson1, personId: 1, this.EffectiveBatteryId);

        /// <summary>Gets person-2 status line for the stacked skeleton label.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public string Person2DisplayText => FormatPersonDisplayText(this.heldStatePerson2, personId: 2, this.EffectiveBatteryId);

        /// <summary>Gets the held Outcome for person 1 (null when none yet).</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public LogigramOutcome? CurrentOutcomePerson1 => this.heldOutcomePerson1;

        /// <summary>Gets the held Outcome for person 2 (null when none yet).</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public LogigramOutcome? CurrentOutcomePerson2 => this.heldOutcomePerson2;

        /// <summary>Gets a value indicating whether person-1 AlphaBeta Idle is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1IdleHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaIdleStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 Entry is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1EntryHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaEntryStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 Gazed is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1GazedHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaGazedStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 Not-gazed is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1NotGazedHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaNotGazedStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 Press-same is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1PressSameHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaPressSameStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 Press-different is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1PressDifferentHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaPressDifferentStatusPrefix, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 node 1 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1Node1Highlighted => IsPathNodeHighlighted(1, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 node 2 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1Node2Highlighted => IsPathNodeHighlighted(2, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 node 3 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1Node3Highlighted => IsPathNodeHighlighted(3, this.heldStatePerson1, this.EffectiveBatteryId, personId: 1);

        /// <summary>Gets a value indicating whether person-1 terminal C is highlighted (Gamma only).</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson1TerminalCHighlighted => IsTerminalCHighlightedFromOutcome(
            this.heldOutcomePerson1,
            this.EffectiveBatteryId,
            personId: 1);

        /// <summary>Gets a value indicating whether person-2 AlphaBeta Idle is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2IdleHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaIdleStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 Entry is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2EntryHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaEntryStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 Gazed is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2GazedHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaGazedStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 Not-gazed is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2NotGazedHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaNotGazedStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 Press-same is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2PressSameHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaPressSameStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 Press-different is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2PressDifferentHighlighted => IsAlphaBetaNodeHighlighted(
            AlphaBetaPressDifferentStatusPrefix, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 node 1 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2Node1Highlighted => IsPathNodeHighlighted(1, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 node 2 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2Node2Highlighted => IsPathNodeHighlighted(2, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 node 3 is highlighted.</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2Node3Highlighted => IsPathNodeHighlighted(3, this.heldStatePerson2, this.EffectiveBatteryId, personId: 2);

        /// <summary>Gets a value indicating whether person-2 terminal C is highlighted (Gamma only).</summary>
        [Browsable(false)]
        [IgnoreDataMember]
        public bool IsPerson2TerminalCHighlighted => IsTerminalCHighlightedFromOutcome(
            this.heldOutcomePerson2,
            this.EffectiveBatteryId,
            personId: 2);

        /// <inheritdoc />
        [Browsable(false)]
        [IgnoreDataMember]
        public override DataTemplate DefaultViewTemplate =>
            XamlHelper.CreateTemplate(this.GetType(), typeof(LogigramGraphVisualizationObjectView));

        /// <summary>
        /// Formats the dual-person status label for the Battery under view.
        /// </summary>
        /// <param name="person1">Held State for person 1, or null.</param>
        /// <param name="person2">Held State for person 2, or null.</param>
        /// <param name="underViewBatteryId">Battery this panel is watching.</param>
        /// <returns>Label including under-view BatteryId and both person lines.</returns>
        public static string FormatDisplayText(LogigramState? person1, LogigramState? person2, int underViewBatteryId)
        {
            if (underViewBatteryId <= 0)
            {
                return EmptyDisplayText;
            }

            return $"Battery {underViewBatteryId} | "
                + FormatPersonDisplayText(person1, personId: 1, underViewBatteryId)
                + " | "
                + FormatPersonDisplayText(person2, personId: 2, underViewBatteryId);
        }

        /// <summary>
        /// Formats one person's status segment (or honest empty for that person).
        /// </summary>
        public static string FormatPersonDisplayText(LogigramState? state, int personId, int underViewBatteryId)
        {
            string prefix = $"P{personId}: ";
            if (underViewBatteryId <= 0
                || state == null
                || state.BatteryId != underViewBatteryId
                || state.PersonId != personId)
            {
                return prefix + EmptyDisplayText;
            }

            return prefix + (state.Status ?? string.Empty);
        }

        /// <summary>
        /// Timeline-aware hold for one PersonId: accept a matching Battery+Person cursor message; keep the
        /// previous hold only while the playhead is still at or after that message’s originating time.
        /// </summary>
        public static LogigramState? HoldStateForPerson(
            LogigramState? cursor,
            bool hasCursorValue,
            DateTime cursorMessageTime,
            DateTime playhead,
            int underViewBatteryId,
            int personId,
            LogigramState? previousHeld,
            DateTime previousHeldTime,
            out DateTime heldTime)
        {
            // No clear under-view Battery — never treat unset BatteryId=0 as a target.
            if (underViewBatteryId <= 0)
            {
                heldTime = DateTime.MinValue;
                return null;
            }

            if (hasCursorValue
                && cursor != null
                && cursor.BatteryId == underViewBatteryId
                && cursor.PersonId == personId)
            {
                heldTime = cursorMessageTime;
                return new LogigramState
                {
                    Status = cursor.Status ?? string.Empty,
                    BatteryId = cursor.BatteryId,
                    PersonId = cursor.PersonId,
                };
            }

            if (previousHeld != null && playhead >= previousHeldTime)
            {
                heldTime = previousHeldTime;
                return previousHeld;
            }

            heldTime = DateTime.MinValue;
            return null;
        }

        /// <summary>
        /// Timeline-aware Outcome hold for one PersonId (same rules as <see cref="HoldStateForPerson"/>).
        /// </summary>
        public static LogigramOutcome? HoldOutcomeForPerson(
            LogigramOutcome? cursor,
            bool dataAvailable,
            DateTime cursorMessageTime,
            DateTime playhead,
            int underViewBatteryId,
            int personId,
            LogigramOutcome? previousHeld,
            DateTime previousHeldTime,
            out DateTime heldTime)
        {
            if (underViewBatteryId <= 0)
            {
                heldTime = DateTime.MinValue;
                return null;
            }

            if (dataAvailable
                && cursor != null
                && cursor.BatteryId == underViewBatteryId
                && cursor.PersonId == personId)
            {
                heldTime = cursorMessageTime;
                return new LogigramOutcome
                {
                    Regulation = cursor.Regulation,
                    BatteryId = cursor.BatteryId,
                    PersonId = cursor.PersonId,
                };
            }

            if (previousHeld != null && playhead >= previousHeldTime)
            {
                heldTime = previousHeldTime;
                return previousHeld;
            }

            heldTime = DateTime.MinValue;
            return null;
        }

        /// <summary>
        /// Parses leading <c>node-N</c> from <see cref="LogigramState.Status"/> (PARSE_STATUS).
        /// </summary>
        /// <param name="status">Status string, or null.</param>
        /// <returns>Node number when the prefix matches; otherwise null (no fabricated node).</returns>
        public static int? TryParseNodeNumber(string? status)
        {
            if (string.IsNullOrEmpty(status))
            {
                return null;
            }

            Match match = NodeStatusPrefix.Match(status);
            if (!match.Success)
            {
                return null;
            }

            return int.TryParse(match.Groups[1].Value, out int nodeNumber) ? nodeNumber : (int?)null;
        }

        /// <summary>
        /// Whether <paramref name="status"/> starts with the given AlphaBeta AB_LABEL prefix.
        /// </summary>
        /// <param name="status">Status string, or null.</param>
        /// <param name="prefix">Exact prefix such as <see cref="AlphaBetaIdleStatusPrefix"/>.</param>
        /// <returns>True when Status begins with the prefix (ordinal).</returns>
        public static bool TryParseAlphaBetaPrefix(string? status, string prefix)
        {
            if (string.IsNullOrEmpty(status) || string.IsNullOrEmpty(prefix))
            {
                return false;
            }

            return status.StartsWith(prefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// CURSOR_ONLY path-node highlight: true only when current Status encodes exactly <paramref name="nodeNumber"/>
        /// and State.BatteryId / PersonId match the under-view panel row.
        /// </summary>
        public static bool IsPathNodeHighlighted(
            int nodeNumber,
            LogigramState? state,
            int underViewBatteryId,
            int personId)
        {
            if (underViewBatteryId <= 0
                || state == null
                || state.BatteryId != underViewBatteryId
                || state.PersonId != personId)
            {
                return false;
            }

            int? parsed = TryParseNodeNumber(state.Status);
            return parsed.HasValue && parsed.Value == nodeNumber;
        }

        /// <summary>
        /// CURSOR_ONLY AlphaBeta node highlight from AB_LABEL Status prefix; honest empty otherwise.
        /// </summary>
        public static bool IsAlphaBetaNodeHighlighted(
            string statusPrefix,
            LogigramState? state,
            int underViewBatteryId,
            int personId)
        {
            if (underViewBatteryId <= 0
                || state == null
                || state.BatteryId != underViewBatteryId
                || state.PersonId != personId)
            {
                return false;
            }

            return TryParseAlphaBetaPrefix(state.Status, statusPrefix);
        }

        /// <summary>
        /// Lights terminal C only when Outcome.Regulation is Gamma and BatteryId/PersonId match the row.
        /// </summary>
        public static bool IsTerminalCHighlightedFromOutcome(
            LogigramOutcome? outcome,
            int underViewBatteryId,
            int personId)
        {
            return underViewBatteryId > 0
                && outcome?.Regulation == LogigramRegulation.Gamma
                && outcome.BatteryId == underViewBatteryId
                && outcome.PersonId == personId;
        }

        /// <summary>
        /// Sets the paired Outcome cursor value (tests and Outcome companion subscription).
        /// Only messages for <see cref="EffectiveBatteryId"/> update the matching PersonId hold; others are ignored.
        /// </summary>
        /// <param name="outcome">Outcome at the playhead, or null when unavailable.</param>
        public void SetCurrentOutcome(LogigramOutcome? outcome)
        {
            if (outcome == null)
            {
                this.ClearHeldOutcome();
            }
            else
            {
                DateTime playhead = this.Navigator?.Cursor ?? DateTime.MaxValue;
                this.ApplyOutcomeCursor(outcome, dataAvailable: true, messageTime: playhead);
                return;
            }

            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson1));
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson2));
            this.RaisePropertyChanged(nameof(this.IsPerson1TerminalCHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2TerminalCHighlighted));
        }

        /// <inheritdoc/>
        protected override void OnPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(sender, e);

            if (e.PropertyName == nameof(this.CurrentValue) ||
                e.PropertyName == nameof(this.CurrentData) ||
                e.PropertyName == nameof(this.CurrentOriginatingTime))
            {
                this.ApplyCursorState();
                this.RaiseGraphProperties();
            }

            if (e.PropertyName == nameof(this.CursorEpsilon) &&
                this.outcomeStreamSource != null &&
                this.outcomeSubscriberId != Guid.Empty)
            {
                StreamSource source = this.outcomeStreamSource;
                this.UnregisterOutcomeCompanion();
                this.RegisterOutcomeCompanion(source);
            }
        }

        /// <inheritdoc/>
        protected override void OnCursorChanged(object sender, NavigatorTimeChangedEventArgs e)
        {
            base.OnCursorChanged(sender, e);
            this.ApplyCursorState();
            this.ApplyOutcomePlayhead(e.NewTime);
            this.RaiseGraphProperties();
        }

        /// <inheritdoc/>
        protected override void OnStreamBound()
        {
            base.OnStreamBound();
            this.TryBindOutcomeCompanion();
        }

        /// <inheritdoc/>
        protected override void OnStreamUnbound()
        {
            this.UnregisterOutcomeCompanion();
            this.ClearHeldState();
            this.ClearHeldOutcome();
            this.autoTargetBatteryId = null;
            this.lastAppliedEffectiveBatteryId = int.MinValue;
            this.ResetBatteryFocusOptions();
            this.RaiseGraphProperties();
            base.OnStreamUnbound();
        }

        private void ApplyCursorState()
        {
            DateTime playhead = this.Navigator?.Cursor ?? DateTime.MaxValue;
            DateTime messageTime = this.HasCurrentValue ? this.CurrentOriginatingTime : DateTime.MinValue;
            LogigramState? cursor = this.HasCurrentValue ? this.CurrentData : null;
            bool hasCursor = this.HasCurrentValue;

            this.UpdateAutoTargetFromCursor(cursor, hasCursor);
            this.EnsureHoldsMatchEffectiveBattery();

            int underView = this.EffectiveBatteryId;

            this.heldStatePerson1 = HoldStateForPerson(
                cursor,
                hasCursor,
                messageTime,
                playhead,
                underView,
                personId: 1,
                this.heldStatePerson1,
                this.heldStatePerson1Time,
                out this.heldStatePerson1Time);

            this.heldStatePerson2 = HoldStateForPerson(
                cursor,
                hasCursor,
                messageTime,
                playhead,
                underView,
                personId: 2,
                this.heldStatePerson2,
                this.heldStatePerson2Time,
                out this.heldStatePerson2Time);
        }

        private void ApplyOutcomePlayhead(DateTime playhead)
        {
            int underView = this.EffectiveBatteryId;

            this.heldOutcomePerson1 = HoldOutcomeForPerson(
                cursor: null,
                dataAvailable: false,
                cursorMessageTime: DateTime.MinValue,
                playhead: playhead,
                underViewBatteryId: underView,
                personId: 1,
                this.heldOutcomePerson1,
                this.heldOutcomePerson1Time,
                out this.heldOutcomePerson1Time);

            this.heldOutcomePerson2 = HoldOutcomeForPerson(
                cursor: null,
                dataAvailable: false,
                cursorMessageTime: DateTime.MinValue,
                playhead: playhead,
                underViewBatteryId: underView,
                personId: 2,
                this.heldOutcomePerson2,
                this.heldOutcomePerson2Time,
                out this.heldOutcomePerson2Time);
        }

        private void ClearHeldState()
        {
            this.heldStatePerson1 = null;
            this.heldStatePerson1Time = DateTime.MinValue;
            this.heldStatePerson2 = null;
            this.heldStatePerson2Time = DateTime.MinValue;
        }

        private void ClearHeldOutcome()
        {
            this.heldOutcomePerson1 = null;
            this.heldOutcomePerson1Time = DateTime.MinValue;
            this.heldOutcomePerson2 = null;
            this.heldOutcomePerson2Time = DateTime.MinValue;
        }

        private void RaiseGraphProperties()
        {
            this.RaisePropertyChanged(nameof(this.DisplayText));
            this.RaisePropertyChanged(nameof(this.Person1DisplayText));
            this.RaisePropertyChanged(nameof(this.Person2DisplayText));
            this.RaisePropertyChanged(nameof(this.EffectiveBatteryId));
            this.RaisePropertyChanged(nameof(this.UnderViewBatteryLabel));
            this.RaisePropertyChanged(nameof(this.HasAutoTarget));
            this.RaisePropertyChanged(nameof(this.SelectedBatteryFocus));
            this.RaisePropertyChanged(nameof(this.IsPerson1IdleHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1EntryHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1GazedHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1NotGazedHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1PressSameHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1PressDifferentHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1Node1Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1Node2Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1Node3Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson1TerminalCHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2IdleHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2EntryHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2GazedHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2NotGazedHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2PressSameHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2PressDifferentHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2Node1Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2Node2Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2Node3Highlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2TerminalCHighlighted));
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson1));
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson2));
        }

        private void ApplyBatteryFocusSelection(string? value)
        {
            string selection = string.IsNullOrWhiteSpace(value) ? AutoBatteryFocusLabel : value.Trim();
            if (string.Equals(selection, AutoBatteryFocusLabel, StringComparison.OrdinalIgnoreCase))
            {
                if (this.followCursorBattery)
                {
                    return;
                }

                this.followCursorBattery = true;
                this.RaisePropertyChanged(nameof(this.FollowCursorBattery));
                this.OnBatteryFocusChanged();
                return;
            }

            if (!int.TryParse(selection, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pinnedId)
                || pinnedId <= 0)
            {
                return;
            }

            // Already pinned to this id — nothing to do.
            if (!this.followCursorBattery && this.batteryId == pinnedId)
            {
                return;
            }

            this.followCursorBattery = false;
            this.batteryId = pinnedId;
            this.RememberBatteryId(pinnedId);
            this.RaisePropertyChanged(nameof(this.FollowCursorBattery));
            this.RaisePropertyChanged(nameof(this.BatteryId));
            this.OnBatteryFocusChanged();
        }

        private void OnBatteryFocusChanged()
        {
            this.ClearHeldState();
            this.ClearHeldOutcome();
            this.lastAppliedEffectiveBatteryId = int.MinValue;
            this.ApplyCursorState();
            this.RaiseGraphProperties();
        }

        private void UpdateAutoTargetFromCursor(LogigramState? cursor, bool hasCursor)
        {
            if (!this.followCursorBattery)
            {
                return;
            }

            // Missing / unset BatteryId: keep last clear auto target — never invent a Battery.
            if (!hasCursor || cursor == null || cursor.BatteryId <= 0)
            {
                return;
            }

            this.RememberBatteryId(cursor.BatteryId);

            if (this.autoTargetBatteryId == cursor.BatteryId)
            {
                return;
            }

            this.autoTargetBatteryId = cursor.BatteryId;
            this.RaisePropertyChanged(nameof(this.EffectiveBatteryId));
            this.RaisePropertyChanged(nameof(this.HasAutoTarget));
        }

        private void EnsureHoldsMatchEffectiveBattery()
        {
            int underView = this.EffectiveBatteryId;
            if (underView == this.lastAppliedEffectiveBatteryId)
            {
                return;
            }

            this.ClearHeldState();
            this.ClearHeldOutcome();
            this.lastAppliedEffectiveBatteryId = underView;
        }

        private void RememberBatteryId(int batteryId)
        {
            if (batteryId <= 0)
            {
                return;
            }

            // ComboBox ItemsSource is a CollectionView — mutate only on the Dispatcher thread.
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() => this.RememberBatteryIdOnDispatcher(batteryId)));
                return;
            }

            this.RememberBatteryIdOnDispatcher(batteryId);
        }

        private void RememberBatteryIdOnDispatcher(int batteryId)
        {
            string label = batteryId.ToString(CultureInfo.InvariantCulture);
            if (this.BatteryFocusOptions.Contains(label))
            {
                return;
            }

            // Keep "auto" first; insert numeric ids in ascending order after it.
            int insertAt = 1;
            while (insertAt < this.BatteryFocusOptions.Count)
            {
                if (!int.TryParse(
                        this.BatteryFocusOptions[insertAt],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int existing)
                    || existing > batteryId)
                {
                    break;
                }

                insertAt++;
            }

            this.BatteryFocusOptions.Insert(insertAt, label);
        }

        private void ResetBatteryFocusOptions()
        {
            void Reset()
            {
                this.BatteryFocusOptions.Clear();
                this.BatteryFocusOptions.Add(AutoBatteryFocusLabel);
                if (!this.followCursorBattery && this.batteryId > 0)
                {
                    this.RememberBatteryIdOnDispatcher(this.batteryId);
                }
            }

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(Reset));
                return;
            }

            Reset();
        }

        private void TryBindOutcomeCompanion()
        {
            this.UnregisterOutcomeCompanion();

            try
            {
                if (this.StreamBinding == null || this.StreamSource == null)
                {
                    return;
                }

                var session = VisualizationContext.Instance?.DatasetViewModel?.CurrentSessionViewModel;
                if (session == null)
                {
                    return;
                }

                var outcomeBinding = new StreamBinding(
                    LogigramOutcome.StreamName,
                    this.StreamBinding.PartitionName);

                StreamSource? source = session.CreateStreamSource(outcomeBinding, null, null);
                if (source == null)
                {
                    return;
                }

                this.RegisterOutcomeCompanion(source);
            }
            catch (Exception)
            {
                // Companion bind is best-effort; graph still works for State-only scrub.
                this.UnregisterOutcomeCompanion();
            }
        }

        private void RegisterOutcomeCompanion(StreamSource source)
        {
            if (this.Navigator == null)
            {
                return;
            }

            this.outcomeStreamSource = source;
            this.outcomeSubscriberId = DataManager.Instance.RegisterStreamValueSubscriber<LogigramOutcome>(
                source,
                this.CursorEpsilon,
                this.OnOutcomeReceived,
                this.Navigator.ViewRange.AsTimeInterval);

            DataManager.Instance.ReadAndPublishStreamValue(this.Navigator.Cursor);
        }

        private void UnregisterOutcomeCompanion()
        {
            if (this.outcomeSubscriberId != Guid.Empty)
            {
                DataManager.Instance.UnregisterStreamValueSubscriber<LogigramOutcome>(this.outcomeSubscriberId);
                this.outcomeSubscriberId = Guid.Empty;
            }

            this.outcomeStreamSource = null;
            this.ClearHeldOutcome();
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson1));
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson2));
            this.RaisePropertyChanged(nameof(this.IsPerson1TerminalCHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2TerminalCHighlighted));
        }

        private void OnOutcomeReceived(bool dataAvailable, LogigramOutcome value, DateTime originatingTime, DateTime creationTime)
        {
            // Value is only valid for the duration of this callback — copy fields.
            LogigramOutcome? copy = null;
            if (dataAvailable && value != null)
            {
                copy = new LogigramOutcome
                {
                    Regulation = value.Regulation,
                    BatteryId = value.BatteryId,
                    PersonId = value.PersonId,
                };
            }

            bool available = dataAvailable && copy != null;
            DateTime messageTime = available ? originatingTime : DateTime.MinValue;

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    // Skip if unbound since this callback was queued (avoids re-lighting C).
                    if (this.outcomeSubscriberId == Guid.Empty)
                    {
                        return;
                    }

                    this.ApplyOutcomeCursor(copy, available, messageTime);
                }));
            }
            else
            {
                this.ApplyOutcomeCursor(copy, available, messageTime);
            }
        }

        private void ApplyOutcomeCursor(LogigramOutcome? cursor, bool dataAvailable, DateTime messageTime)
        {
            DateTime playhead = this.Navigator?.Cursor ?? DateTime.MaxValue;
            this.EnsureHoldsMatchEffectiveBattery();
            int underView = this.EffectiveBatteryId;

            this.heldOutcomePerson1 = HoldOutcomeForPerson(
                cursor,
                dataAvailable,
                messageTime,
                playhead,
                underView,
                personId: 1,
                this.heldOutcomePerson1,
                this.heldOutcomePerson1Time,
                out this.heldOutcomePerson1Time);

            this.heldOutcomePerson2 = HoldOutcomeForPerson(
                cursor,
                dataAvailable,
                messageTime,
                playhead,
                underView,
                personId: 2,
                this.heldOutcomePerson2,
                this.heldOutcomePerson2Time,
                out this.heldOutcomePerson2Time);

            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson1));
            this.RaisePropertyChanged(nameof(this.CurrentOutcomePerson2));
            this.RaisePropertyChanged(nameof(this.IsPerson1TerminalCHighlighted));
            this.RaisePropertyChanged(nameof(this.IsPerson2TerminalCHighlighted));
        }
    }
}
