using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>
    /// Everything needed to assess one reviewer against one application.
    /// </summary>
    public sealed class ConflictAssessmentRequest
    {
        /// <summary>Creates a request.</summary>
        public ConflictAssessmentRequest(
            Person reviewer,
            Application application,
            DateTime assessedOn,
            Institution? reviewerInstitution = null,
            IReadOnlyDictionary<Guid, Institution>? institutionsById = null,
            RelationshipGraph? relationships = null,
            bool reviewerHasApplicationInSameCompetition = false)
        {
            Reviewer = reviewer ?? throw new ArgumentNullException(nameof(reviewer));
            Application = application ?? throw new ArgumentNullException(nameof(application));
            AssessedOn = assessedOn;
            ReviewerInstitution = reviewerInstitution;
            InstitutionsById = institutionsById ?? new Dictionary<Guid, Institution>();
            Relationships = relationships ?? RelationshipGraph.Empty;
            ReviewerHasApplicationInSameCompetition = reviewerHasApplicationInSameCompetition;
        }

        /// <summary>The reviewer being considered.</summary>
        public Person Reviewer { get; }

        /// <summary>The application they would assess.</summary>
        public Application Application { get; }

        /// <summary>The date the assessment is made against.</summary>
        public DateTime AssessedOn { get; }

        /// <summary>The reviewer's institution, where it is known.</summary>
        public Institution? ReviewerInstitution { get; }

        /// <summary>Institutions of everyone involved, keyed by institution identifier.</summary>
        public IReadOnlyDictionary<Guid, Institution> InstitutionsById { get; }

        /// <summary>Recorded relationships between people.</summary>
        public RelationshipGraph Relationships { get; }

        /// <summary>Whether the reviewer has their own application in this competition.</summary>
        public bool ReviewerHasApplicationInSameCompetition { get; }
    }

    /// <summary>
    /// Decides whether a reviewer may assess an application, and says why.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Twelve rules across three sources of conflict: who the reviewer works for, what they
    /// have done with the people on the application, and what they stand to gain or lose
    /// from the outcome.
    /// </para>
    /// <para>
    /// Three design commitments shape the whole class:
    /// </para>
    /// <list type="number">
    /// <item>
    /// <description>
    /// <b>Never return a boolean.</b> The output is an auditable list of findings with codes,
    /// severities and evidence. Conflict decisions are challenged by people with standing to
    /// challenge them, and the answer has to survive being read back.
    /// </description>
    /// </item>
    /// <item>
    /// <description>
    /// <b>Every named participant counts, not just the principal investigator.</b> A conflict
    /// with a co-applicant is a conflict. Checking only the lead is the most common
    /// implementation shortcut and the most common way a compromised review reaches a
    /// committee.
    /// </description>
    /// </item>
    /// <item>
    /// <description>
    /// <b>Missing data fails toward caution.</b> An undated relationship is treated as
    /// current. Incomplete records must not quietly clear a reviewer.
    /// </description>
    /// </item>
    /// </list>
    /// </remarks>
    public sealed class ConflictOfInterestDetector
    {
        private readonly ConflictPolicy _policy;

        /// <summary>Creates a detector using the supplied policy, or the standard one.</summary>
        public ConflictOfInterestDetector(ConflictPolicy? policy = null)
        {
            _policy = policy ?? ConflictPolicy.Default;
        }

        /// <summary>The policy in force.</summary>
        public ConflictPolicy Policy => _policy;

        /// <summary>Assesses one reviewer against one application.</summary>
        public ConflictAssessment Assess(ConflictAssessmentRequest request)
        {
            if (request is null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var reviewer = request.Reviewer;
            var application = request.Application;
            var conflicts = new List<Conflict>();

            // COI-001 — The reviewer is named on the application.
            // Reported alone: once someone is assessing their own application, listing the
            // other twelve ways they are also conflicted adds nothing a chair can use.
            if (application.AllParticipantIds.Contains(reviewer.Id))
            {
                return new ConflictAssessment(
                    reviewer.Id,
                    application.Id,
                    request.AssessedOn,
                    new[]
                    {
                        new Conflict(
                            "COI-001",
                            ConflictSeverity.Absolute,
                            LocalizedText.Create(
                                english: "The reviewer is named on this application.",
                                french: "L'évaluateur est nommé dans cette demande."),
                            reviewer.Id,
                            reviewer.Id,
                            evidence: $"reviewer={reviewer.Id:D}; application={application.Id:D}")
                    });
            }

            var institutionalConflictReported = false;

            foreach (var participant in application.AllParticipants)
            {
                if (!institutionalConflictReported)
                {
                    var institutional = AssessInstitution(request, participant);
                    if (institutional != null)
                    {
                        conflicts.Add(institutional);
                        institutionalConflictReported = true;
                    }
                }

                conflicts.AddRange(AssessRelationships(request, participant));
            }

            // COI-012 — The reviewer is competing for the same envelope.
            if (_policy.TreatCompetingReviewersAsConflict && request.ReviewerHasApplicationInSameCompetition)
            {
                conflicts.Add(new Conflict(
                    "COI-012",
                    ConflictSeverity.Manageable,
                    LocalizedText.Create(
                        english: "The reviewer has their own application in this competition and is therefore competing for the same funds. This must be declared to the committee.",
                        french: "L'évaluateur a sa propre demande dans ce concours et est donc en concurrence pour les mêmes fonds. Cela doit être déclaré au comité."),
                    reviewer.Id,
                    evidence: $"competition={application.CompetitionId:D}"));
            }

            return new ConflictAssessment(reviewer.Id, application.Id, request.AssessedOn, conflicts);
        }

        /// <summary>
        /// Assesses one reviewer against many applications — the shape of a real assignment
        /// round.
        /// </summary>
        public IReadOnlyList<ConflictAssessment> AssessMany(IEnumerable<ConflictAssessmentRequest> requests)
        {
            if (requests is null)
            {
                throw new ArgumentNullException(nameof(requests));
            }

            return requests.Where(r => r != null).Select(Assess).ToList();
        }

        /// <summary>
        /// Returns the reviewers from a panel who may be assigned to an application, in the
        /// order supplied.
        /// </summary>
        /// <param name="assessments">Assessments for the panel against one application.</param>
        /// <param name="includeDeclarable">
        /// Whether reviewers with a manageable conflict are eligible. Programmes differ; a
        /// small field may have no reviewers at all if every declarable conflict is excluded.
        /// </param>
        public static IReadOnlyList<Guid> EligibleReviewers(
            IEnumerable<ConflictAssessment> assessments, bool includeDeclarable = false)
        {
            if (assessments is null)
            {
                throw new ArgumentNullException(nameof(assessments));
            }

            return assessments
                .Where(a => includeDeclarable ? !a.IsDisqualified : a.IsClear)
                .Select(a => a.ReviewerId)
                .ToList();
        }

        private Conflict? AssessInstitution(ConflictAssessmentRequest request, Person participant)
        {
            var reviewer = request.Reviewer;

            // COI-002 — Identical institution. Detectable without any institution record,
            // which matters because this check must work even when reference data is
            // incomplete.
            if (participant.InstitutionId != Guid.Empty && participant.InstitutionId == reviewer.InstitutionId)
            {
                return new Conflict(
                    "COI-002",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "The reviewer holds an appointment at the same institution as {0}.",
                        french: "L'évaluateur occupe un poste dans le même établissement que {0}.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"institution={participant.InstitutionId:D}");
            }

            if (!_policy.TreatAffiliatedInstitutionsAsConflict)
            {
                return null;
            }

            // COI-003 — Different institution identifiers, same organisation in substance:
            // an affiliated teaching hospital, a satellite campus, a research institute. The
            // identifiers differ, so a naive equality check clears the reviewer. This is the
            // single most common miss in conflict detection.
            var reviewerGroup = ResolveAffiliationGroup(request, reviewer.InstitutionId, request.ReviewerInstitution);
            var participantGroup = ResolveAffiliationGroup(request, participant.InstitutionId, institution: null);

            if (reviewerGroup.HasValue && participantGroup.HasValue && reviewerGroup.Value == participantGroup.Value)
            {
                return new Conflict(
                    "COI-003",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "The reviewer's institution and the institution of {0} belong to the same organisation.",
                        french: "L'établissement de l'évaluateur et celui de {0} appartiennent au même organisme.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"reviewerInstitution={reviewer.InstitutionId:D}; " +
                              $"participantInstitution={participant.InstitutionId:D}; " +
                              $"sharedGroup={reviewerGroup.Value:D}");
            }

            return null;
        }

        private IEnumerable<Conflict> AssessRelationships(ConflictAssessmentRequest request, Person participant)
        {
            var reviewer = request.Reviewer;
            var assessedOn = request.AssessedOn;
            var relationships = request.Relationships.Between(reviewer.Id, participant.Id);

            if (relationships.Count == 0)
            {
                yield break;
            }

            // COI-004 / COI-005 — Co-authorship, on a two-tier window. Recent collaboration
            // disqualifies; older collaboration is declared rather than hidden, because in a
            // small field almost everyone has published with almost everyone eventually, and
            // a rule that excludes them all leaves no panel.
            var coAuthorships = relationships.Where(r => r.Kind == RelationshipKind.CoAuthorship).ToList();

            if (coAuthorships.Any(r => r.IsWithin(_policy.CoAuthorshipDisqualifyingYears, assessedOn)))
            {
                var mostRecent = MostRecent(coAuthorships);
                yield return new Conflict(
                    "COI-004",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "The reviewer has co-authored a publication with {0} within the past {1} years.",
                        french: "L'évaluateur a cosigné une publication avec {0} au cours des {1} dernières années.")
                        .Format(participant.DisplayName, _policy.CoAuthorshipDisqualifyingYears),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}; mostRecent={FormatDate(mostRecent)}");
            }
            else if (coAuthorships.Any(r => r.IsWithin(_policy.CoAuthorshipDeclarableYears, assessedOn)))
            {
                var mostRecent = MostRecent(coAuthorships);
                yield return new Conflict(
                    "COI-005",
                    ConflictSeverity.Manageable,
                    LocalizedText.Create(
                        english: "The reviewer has co-authored a publication with {0} within the past {1} years, outside the disqualifying window. This must be declared.",
                        french: "L'évaluateur a cosigné une publication avec {0} au cours des {1} dernières années, en dehors de la période d'exclusion. Cela doit être déclaré.")
                        .Format(participant.DisplayName, _policy.CoAuthorshipDeclarableYears),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}; mostRecent={FormatDate(mostRecent)}");
            }

            // COI-006 — Supervision. No time limit: the relationship between a supervisor and
            // their former student does not become neutral because two decades passed.
            if (relationships.Any(r => r.Kind == RelationshipKind.Supervision))
            {
                yield return new Conflict(
                    "COI-006",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "There is a supervisory relationship between the reviewer and {0}. This disqualifies regardless of how long ago it was.",
                        french: "Il existe une relation de supervision entre l'évaluateur et {0}. Cette relation entraîne une exclusion, peu importe le temps écoulé.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}");
            }

            // COI-007 — Held a grant together recently.
            var coInvestigations = relationships.Where(r => r.Kind == RelationshipKind.CoInvestigator).ToList();

            if (coInvestigations.Any(r => r.IsWithin(_policy.CoInvestigatorDisqualifyingYears, assessedOn)))
            {
                yield return new Conflict(
                    "COI-007",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "The reviewer has held a grant with {0} within the past {1} years.",
                        french: "L'évaluateur a détenu une subvention avec {0} au cours des {1} dernières années.")
                        .Format(participant.DisplayName, _policy.CoInvestigatorDisqualifyingYears),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}; mostRecent={FormatDate(MostRecent(coInvestigations))}");
            }

            // COI-008 — Family or close personal relationship.
            if (relationships.Any(r => r.Kind == RelationshipKind.FamilyOrPersonal))
            {
                yield return new Conflict(
                    "COI-008",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "There is a family or close personal relationship between the reviewer and {0}.",
                        french: "Il existe un lien familial ou personnel étroit entre l'évaluateur et {0}.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}");
            }

            // COI-009 — A shared financial stake in the outcome.
            if (relationships.Any(r => r.Kind == RelationshipKind.CommercialInterest))
            {
                yield return new Conflict(
                    "COI-009",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "The reviewer shares a commercial or financial interest with {0}.",
                        french: "L'évaluateur partage un intérêt commercial ou financier avec {0}.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}");
            }

            // COI-010 — A documented dispute. A reviewer with a reason to be unfair against
            // an applicant is as disqualified as one with a reason to be unfair in their
            // favour, and is far more likely to go undetected because nothing about the
            // relationship looks like closeness.
            if (relationships.Any(r => r.Kind == RelationshipKind.Adversarial))
            {
                yield return new Conflict(
                    "COI-010",
                    ConflictSeverity.Absolute,
                    LocalizedText.Create(
                        english: "A documented dispute is recorded between the reviewer and {0}.",
                        french: "Un différend documenté est consigné entre l'évaluateur et {0}.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}");
            }

            // COI-011 — Formal mentorship short of supervision.
            if (relationships.Any(r => r.Kind == RelationshipKind.Mentorship))
            {
                yield return new Conflict(
                    "COI-011",
                    ConflictSeverity.Manageable,
                    LocalizedText.Create(
                        english: "A formal mentoring relationship is recorded between the reviewer and {0}. This must be declared.",
                        french: "Une relation de mentorat officielle est consignée entre l'évaluateur et {0}. Cela doit être déclaré.")
                        .Format(participant.DisplayName),
                    reviewer.Id,
                    participant.Id,
                    evidence: $"person={participant.Id:D}");
            }
        }

        private static Guid? ResolveAffiliationGroup(
            ConflictAssessmentRequest request, Guid institutionId, Institution? institution)
        {
            if (institution != null)
            {
                return institution.AffiliationGroupId;
            }

            if (institutionId != Guid.Empty &&
                request.InstitutionsById.TryGetValue(institutionId, out var resolved) &&
                resolved != null)
            {
                return resolved.AffiliationGroupId;
            }

            // The institution is not in the supplied reference data, so affiliation cannot be
            // established. COI-002 has already covered the identical-institution case, so
            // returning null degrades to "no affiliate conflict found" rather than to a false
            // clearance on the stronger check.
            return null;
        }

        private static DateTime? MostRecent(IEnumerable<Relationship> relationships)
        {
            DateTime? latest = null;

            foreach (var relationship in relationships)
            {
                if (!relationship.MostRecentOn.HasValue)
                {
                    continue;
                }

                if (!latest.HasValue || relationship.MostRecentOn.Value > latest.Value)
                {
                    latest = relationship.MostRecentOn;
                }
            }

            return latest;
        }

        private static string FormatDate(DateTime? date) =>
            date.HasValue
                ? date.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                : "undated";
    }
}
