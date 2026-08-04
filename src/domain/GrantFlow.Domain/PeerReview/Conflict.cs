using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>
    /// How a detected conflict must be handled.
    /// </summary>
    public enum ConflictSeverity
    {
        /// <summary>No conflict found.</summary>
        None = 0,

        /// <summary>
        /// The reviewer may act, provided the conflict is declared and recorded, and the
        /// chair applies whatever handling the programme requires — commonly recusal from
        /// the discussion of that one application.
        /// </summary>
        Manageable = 1,

        /// <summary>
        /// The reviewer must not be assigned. No declaration or recusal makes this
        /// acceptable.
        /// </summary>
        Absolute = 2
    }

    /// <summary>
    /// One reason a reviewer may not — or may not straightforwardly — assess an application.
    /// </summary>
    public sealed class Conflict
    {
        /// <summary>Creates a conflict finding.</summary>
        public Conflict(
            string code,
            ConflictSeverity severity,
            LocalizedText rationale,
            Guid reviewerId,
            Guid? relatedPersonId = null,
            string? evidence = null)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("A conflict code is required.", nameof(code));
            }

            if (severity == ConflictSeverity.None)
            {
                throw new ArgumentException(
                    "A conflict finding must have a severity above None.", nameof(severity));
            }

            Code = code.Trim();
            Severity = severity;
            Rationale = rationale ?? throw new ArgumentNullException(nameof(rationale));
            ReviewerId = reviewerId;
            RelatedPersonId = relatedPersonId;
            Evidence = string.IsNullOrWhiteSpace(evidence) ? null : evidence!.Trim();
        }

        /// <summary>Stable code, for example <c>COI-004</c>.</summary>
        public string Code { get; }

        /// <summary>How the conflict must be handled.</summary>
        public ConflictSeverity Severity { get; }

        /// <summary>
        /// The bilingual explanation, written to be readable by the reviewer and the chair.
        /// </summary>
        /// <remarks>
        /// Conflict decisions get challenged. "The system removed you" is not an answer a
        /// chair can give a senior academic; the specific relationship, and the rule that
        /// makes it disqualifying, is.
        /// </remarks>
        public LocalizedText Rationale { get; }

        /// <summary>The reviewer this conflict attaches to.</summary>
        public Guid ReviewerId { get; }

        /// <summary>The person on the application the conflict runs through, where applicable.</summary>
        public Guid? RelatedPersonId { get; }

        /// <summary>
        /// Machine-readable evidence for the audit trail.
        /// </summary>
        /// <remarks>
        /// Identifiers and dates only. Names belong in <see cref="Rationale"/>, which is
        /// shown to people; evidence is carried into logs and telemetry, where personal
        /// information must not go.
        /// </remarks>
        public string? Evidence { get; }

        /// <summary>True when the reviewer must be removed.</summary>
        public bool IsDisqualifying => Severity == ConflictSeverity.Absolute;

        /// <inheritdoc />
        public override string ToString() => $"[{Code}] {Severity}: {Rationale.English}";
    }

    /// <summary>
    /// The complete conflict of interest position of one reviewer against one application.
    /// </summary>
    public sealed class ConflictAssessment
    {
        private readonly IReadOnlyList<Conflict> _conflicts;

        /// <summary>Creates an assessment.</summary>
        public ConflictAssessment(
            Guid reviewerId,
            Guid applicationId,
            DateTime assessedOn,
            IEnumerable<Conflict>? conflicts = null)
        {
            ReviewerId = reviewerId;
            ApplicationId = applicationId;
            AssessedOn = assessedOn;
            _conflicts = conflicts?.Where(c => c != null).ToList() ?? (IReadOnlyList<Conflict>)Array.Empty<Conflict>();
        }

        /// <summary>The reviewer assessed.</summary>
        public Guid ReviewerId { get; }

        /// <summary>The application assessed against.</summary>
        public Guid ApplicationId { get; }

        /// <summary>
        /// When the assessment was made.
        /// </summary>
        /// <remarks>
        /// Recorded because conflicts expire. An assessment made eighteen months ago against
        /// a five-year co-authorship window may no longer hold, and a committee needs to know
        /// whether it is reading a current judgement or a stale one.
        /// </remarks>
        public DateTime AssessedOn { get; }

        /// <summary>Every conflict found.</summary>
        public IReadOnlyList<Conflict> Conflicts => _conflicts;

        /// <summary>The most serious conflict found.</summary>
        public ConflictSeverity Severity =>
            _conflicts.Count == 0 ? ConflictSeverity.None : _conflicts.Max(c => c.Severity);

        /// <summary>True when the reviewer must not be assigned.</summary>
        public bool IsDisqualified => Severity == ConflictSeverity.Absolute;

        /// <summary>True when the reviewer may act but a declaration is required first.</summary>
        public bool RequiresDeclaration => Severity == ConflictSeverity.Manageable;

        /// <summary>True when the reviewer may be assigned without qualification.</summary>
        public bool IsClear => Severity == ConflictSeverity.None;

        /// <summary>The conflicts that disqualify.</summary>
        public IReadOnlyList<Conflict> DisqualifyingConflicts =>
            _conflicts.Where(c => c.IsDisqualifying).ToList();

        /// <summary>
        /// A summary a chair can read, act on, and put in the record.
        /// </summary>
        public string ToDecisionSummary(Language language)
        {
            if (IsClear)
            {
                return language == Language.French
                    ? "Aucun conflit d'intérêts détecté."
                    : "No conflict of interest detected.";
            }

            var header = IsDisqualified
                ? (language == Language.French
                    ? "L'évaluateur ne peut pas évaluer cette demande :"
                    : "This reviewer cannot assess this application:")
                : (language == Language.French
                    ? "Une déclaration est requise avant l'évaluation :"
                    : "A declaration is required before this review proceeds:");

            var builder = new StringBuilder(header);

            foreach (var conflict in _conflicts.OrderByDescending(c => c.Severity))
            {
                builder.AppendLine();
                builder
                    .Append("• [")
                    .Append(conflict.Code)
                    .Append("] ")
                    .Append(conflict.Rationale.In(language));
            }

            return builder.ToString();
        }

        /// <inheritdoc />
        public override string ToString() =>
            IsClear ? "Clear" : $"{Severity} ({_conflicts.Count} finding(s))";
    }

    /// <summary>
    /// The windows and switches that govern conflict detection.
    /// </summary>
    /// <remarks>
    /// Programmes differ on where they draw these lines, and the lines move. Holding them as
    /// data means a policy change is a configuration change reviewed by programme staff,
    /// not a code change waiting on a release.
    /// </remarks>
    public sealed class ConflictPolicy
    {
        /// <summary>Creates a policy.</summary>
        public ConflictPolicy(
            int coAuthorshipDisqualifyingYears = 5,
            int coAuthorshipDeclarableYears = 10,
            int coInvestigatorDisqualifyingYears = 6,
            bool treatAffiliatedInstitutionsAsConflict = true,
            bool treatCompetingReviewersAsConflict = true)
        {
            if (coAuthorshipDisqualifyingYears < 0 || coInvestigatorDisqualifyingYears < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(coAuthorshipDisqualifyingYears), "Lookback windows must not be negative.");
            }

            if (coAuthorshipDeclarableYears < coAuthorshipDisqualifyingYears)
            {
                throw new ArgumentException(
                    "The declarable window must be at least as long as the disqualifying window; " +
                    "otherwise older collaborations would be treated more leniently than they are " +
                    "recorded.",
                    nameof(coAuthorshipDeclarableYears));
            }

            CoAuthorshipDisqualifyingYears = coAuthorshipDisqualifyingYears;
            CoAuthorshipDeclarableYears = coAuthorshipDeclarableYears;
            CoInvestigatorDisqualifyingYears = coInvestigatorDisqualifyingYears;
            TreatAffiliatedInstitutionsAsConflict = treatAffiliatedInstitutionsAsConflict;
            TreatCompetingReviewersAsConflict = treatCompetingReviewersAsConflict;
        }

        /// <summary>Co-authorship inside this window disqualifies.</summary>
        public int CoAuthorshipDisqualifyingYears { get; }

        /// <summary>Co-authorship inside this longer window must be declared.</summary>
        public int CoAuthorshipDeclarableYears { get; }

        /// <summary>Holding a grant together inside this window disqualifies.</summary>
        public int CoInvestigatorDisqualifyingYears { get; }

        /// <summary>
        /// Whether a reviewer at an affiliated hospital, campus or institute is treated as
        /// sharing the applicant's institution.
        /// </summary>
        public bool TreatAffiliatedInstitutionsAsConflict { get; }

        /// <summary>
        /// Whether a reviewer who has their own application in the competition is treated as
        /// conflicted.
        /// </summary>
        public bool TreatCompetingReviewersAsConflict { get; }

        /// <summary>The standard policy.</summary>
        public static ConflictPolicy Default => new ConflictPolicy();
    }
}
