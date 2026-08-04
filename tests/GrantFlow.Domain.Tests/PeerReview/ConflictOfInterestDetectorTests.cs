using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.PeerReview;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests.PeerReview
{
    public class ConflictOfInterestDetectorTests
    {
        private static readonly DateTime Today = new DateTime(2026, 6, 1);

        private const int PrincipalId = 10;
        private const int CoApplicantId = 11;
        private const int ReviewerId = 20;
        private const int ApplicantInstitution = 1;
        private const int ReviewerInstitution = 2;

        private static ConflictAssessment Assess(
            IEnumerable<Relationship>? relationships = null,
            int reviewerInstitutionId = ReviewerInstitution,
            bool withCoApplicant = false,
            bool reviewerIsPrincipal = false,
            bool reviewerHasOwnApplication = false,
            ConflictPolicy? policy = null,
            IReadOnlyDictionary<Guid, Institution>? institutions = null,
            Institution? reviewerInstitution = null)
        {
            var reviewer = Build.Person(
                id: reviewerIsPrincipal ? PrincipalId : ReviewerId,
                institutionId: reviewerInstitutionId,
                familyName: "Nguyen");

            var application = Build.Application(
                principal: Build.Person(PrincipalId, ApplicantInstitution),
                institutionId: ApplicantInstitution,
                coApplicants: withCoApplicant
                    ? new[] { Build.Person(CoApplicantId, ApplicantInstitution, familyName: "Okonkwo") }
                    : null);

            var request = new ConflictAssessmentRequest(
                reviewer,
                application,
                Today,
                reviewerInstitution,
                institutions,
                new RelationshipGraph(relationships),
                reviewerHasOwnApplication);

            return new ConflictOfInterestDetector(policy).Assess(request);
        }

        private static Relationship With(
            RelationshipKind kind, int otherPersonId = PrincipalId, DateTime? mostRecentOn = null) =>
            new Relationship(Build.Id(ReviewerId), Build.Id(otherPersonId), kind, mostRecentOn);

        // ── The clear case ────────────────────────────────────────────────────────────

        [Fact]
        public void An_unconnected_reviewer_at_another_institution_is_clear()
        {
            var assessment = Assess();

            Assert.True(assessment.IsClear);
            Assert.False(assessment.IsDisqualified);
            Assert.Empty(assessment.Conflicts);
        }

        // ── COI-001 the reviewer is on the application ────────────────────────────────

        [Fact]
        public void A_reviewer_who_is_the_applicant_is_disqualified()
        {
            var assessment = Assess(reviewerIsPrincipal: true, reviewerInstitutionId: ApplicantInstitution);

            Assert.True(assessment.IsDisqualified);
            Assert.Equal("COI-001", Assert.Single(assessment.Conflicts).Code);
        }

        [Fact]
        public void Being_on_the_application_is_reported_alone()
        {
            // Once someone is assessing their own application, listing the other ways they
            // are also conflicted tells a chair nothing they can act on.
            var assessment = Assess(reviewerIsPrincipal: true, reviewerInstitutionId: ApplicantInstitution);

            Assert.Single(assessment.Conflicts);
        }

        // ── COI-002 / COI-003 institutional ───────────────────────────────────────────

        [Fact]
        public void A_reviewer_at_the_applicants_institution_is_disqualified()
        {
            var assessment = Assess(reviewerInstitutionId: ApplicantInstitution);

            Assert.True(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-002");
        }

        [Fact]
        public void A_reviewer_at_an_affiliated_organisation_is_disqualified()
        {
            // The identifiers differ — an affiliated teaching hospital is not the university —
            // so a naive equality check clears this reviewer. It is the most common miss in
            // conflict detection, and it clears exactly the colleagues who share a corridor.
            const int affiliateId = 3;
            const int parentId = ApplicantInstitution;

            var affiliate = Build.Institution(affiliateId, "Affiliated Research Institute", parentId: parentId);
            var parent = Build.Institution(parentId, "University of Testing");

            var assessment = Assess(
                reviewerInstitutionId: affiliateId,
                reviewerInstitution: affiliate,
                institutions: new Dictionary<Guid, Institution>
                {
                    [Build.Id(affiliateId)] = affiliate,
                    [Build.Id(parentId)] = parent
                });

            Assert.True(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-003");
        }

        [Fact]
        public void Affiliate_detection_can_be_switched_off_by_policy()
        {
            const int affiliateId = 3;
            var affiliate = Build.Institution(affiliateId, "Affiliated Research Institute", parentId: ApplicantInstitution);

            var assessment = Assess(
                reviewerInstitutionId: affiliateId,
                reviewerInstitution: affiliate,
                institutions: new Dictionary<Guid, Institution>
                {
                    [Build.Id(affiliateId)] = affiliate,
                    [Build.Id(ApplicantInstitution)] = Build.Institution(ApplicantInstitution)
                },
                policy: new ConflictPolicy(treatAffiliatedInstitutionsAsConflict: false));

            Assert.True(assessment.IsClear);
        }

        [Fact]
        public void The_institutional_conflict_is_reported_once_not_once_per_participant()
        {
            var assessment = Assess(reviewerInstitutionId: ApplicantInstitution, withCoApplicant: true);

            Assert.Single(assessment.Conflicts.Where(c => c.Code == "COI-002").ToList());
        }

        // ── COI-004 / COI-005 co-authorship ───────────────────────────────────────────

        [Fact]
        public void Recent_co_authorship_disqualifies()
        {
            var assessment = Assess(new[] { With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-2)) });

            Assert.True(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-004");
        }

        [Fact]
        public void Older_co_authorship_must_be_declared_but_does_not_disqualify()
        {
            // In a small field almost everyone has published with almost everyone eventually.
            // A rule that excludes them all leaves no panel; a rule that ignores it entirely
            // hides a real relationship. Declaring is the workable middle.
            var assessment = Assess(new[] { With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-7)) });

            Assert.False(assessment.IsDisqualified);
            Assert.True(assessment.RequiresDeclaration);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-005");
        }

        [Fact]
        public void Co_authorship_beyond_the_declarable_window_is_not_reported()
        {
            var assessment = Assess(new[] { With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-15)) });

            Assert.True(assessment.IsClear);
        }

        [Theory]
        [InlineData(0, "COI-004")]
        [InlineData(1, "COI-004")]
        [InlineData(4, "COI-004")]
        [InlineData(6, "COI-005")]
        [InlineData(9, "COI-005")]
        public void The_co_authorship_windows_are_honoured(int yearsAgo, string expectedCode)
        {
            var assessment = Assess(new[]
            {
                With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-yearsAgo))
            });

            Assert.Contains(assessment.Conflicts, c => c.Code == expectedCode);
        }

        [Fact]
        public void Window_lengths_are_configurable()
        {
            var assessment = Assess(
                new[] { With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-7)) },
                policy: new ConflictPolicy(coAuthorshipDisqualifyingYears: 10, coAuthorshipDeclarableYears: 20));

            Assert.True(assessment.IsDisqualified);
        }

        // ── COI-006 supervision ───────────────────────────────────────────────────────

        [Fact]
        public void Supervision_disqualifies_regardless_of_how_long_ago_it_was()
        {
            // The relationship between a supervisor and their former student does not become
            // neutral because two decades passed.
            var assessment = Assess(new[]
            {
                With(RelationshipKind.Supervision, mostRecentOn: Today.AddYears(-30))
            });

            Assert.True(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-006");
        }

        // ── COI-007 to COI-011 ────────────────────────────────────────────────────────

        [Theory]
        [InlineData(RelationshipKind.CoInvestigator, "COI-007", ConflictSeverity.Absolute)]
        [InlineData(RelationshipKind.FamilyOrPersonal, "COI-008", ConflictSeverity.Absolute)]
        [InlineData(RelationshipKind.CommercialInterest, "COI-009", ConflictSeverity.Absolute)]
        [InlineData(RelationshipKind.Adversarial, "COI-010", ConflictSeverity.Absolute)]
        [InlineData(RelationshipKind.Mentorship, "COI-011", ConflictSeverity.Manageable)]
        public void Each_relationship_kind_produces_its_finding(
            RelationshipKind kind, string expectedCode, ConflictSeverity expectedSeverity)
        {
            var assessment = Assess(new[] { With(kind, mostRecentOn: Today.AddYears(-1)) });

            var conflict = assessment.Conflicts.Single(c => c.Code == expectedCode);

            Assert.Equal(expectedSeverity, conflict.Severity);
        }

        [Fact]
        public void A_documented_dispute_disqualifies_as_firmly_as_a_close_relationship()
        {
            // A reviewer with a reason to be unfair against an applicant is as disqualified as
            // one with a reason to favour them, and far more likely to go undetected because
            // nothing about the relationship looks like closeness.
            var assessment = Assess(new[] { With(RelationshipKind.Adversarial) });

            Assert.True(assessment.IsDisqualified);
        }

        // ── COI-012 competing reviewer ────────────────────────────────────────────────

        [Fact]
        public void A_reviewer_with_their_own_application_must_declare_it()
        {
            var assessment = Assess(reviewerHasOwnApplication: true);

            Assert.True(assessment.RequiresDeclaration);
            Assert.False(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-012");
        }

        // ── The co-applicant case ─────────────────────────────────────────────────────

        [Fact]
        public void A_conflict_with_a_co_applicant_is_a_conflict()
        {
            // Checking only the principal investigator is the most common implementation
            // shortcut, and the most common way a compromised review reaches a committee.
            var assessment = Assess(
                new[] { With(RelationshipKind.Supervision, otherPersonId: CoApplicantId) },
                withCoApplicant: true);

            Assert.True(assessment.IsDisqualified);
            Assert.Equal(Build.Id(CoApplicantId), assessment.Conflicts.Single().RelatedPersonId);
        }

        [Fact]
        public void A_relationship_with_someone_not_on_the_application_is_ignored()
        {
            var assessment = Assess(new[]
            {
                With(RelationshipKind.Supervision, otherPersonId: 99)
            });

            Assert.True(assessment.IsClear);
        }

        // ── Failing toward caution ────────────────────────────────────────────────────

        [Fact]
        public void An_undated_relationship_is_treated_as_current()
        {
            // Incomplete records must not quietly clear a reviewer. Treating unknown as
            // expired is the wrong direction for an integrity control to fail in.
            var assessment = Assess(new[] { With(RelationshipKind.CoAuthorship, mostRecentOn: null) });

            Assert.True(assessment.IsDisqualified);
            Assert.Contains(assessment.Conflicts, c => c.Code == "COI-004");
        }

        [Fact]
        public void An_unknown_institution_does_not_clear_the_identical_institution_check()
        {
            // No reference data supplied at all, so affiliation cannot be established — but
            // the stronger identical-institution check still fires.
            var assessment = Assess(reviewerInstitutionId: ApplicantInstitution, institutions: null);

            Assert.True(assessment.IsDisqualified);
        }

        // ── Output shape ──────────────────────────────────────────────────────────────

        [Fact]
        public void Findings_carry_evidence_for_the_audit_trail()
        {
            var assessment = Assess(new[]
            {
                With(RelationshipKind.CoAuthorship, mostRecentOn: new DateTime(2024, 3, 15))
            });

            var conflict = assessment.Conflicts.Single(c => c.Code == "COI-004");

            Assert.NotNull(conflict.Evidence);
            Assert.Contains("2024-03-15", conflict.Evidence!, StringComparison.Ordinal);
        }

        [Fact]
        public void Evidence_carries_identifiers_rather_than_names()
        {
            // Evidence is carried into logs and telemetry. Names belong in the rationale,
            // which is shown to people; personal information must not reach a log sink.
            var assessment = Assess(new[] { With(RelationshipKind.Supervision) });

            var conflict = assessment.Conflicts.Single();

            Assert.DoesNotContain("Tremblay", conflict.Evidence!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Tremblay", conflict.Rationale.English, StringComparison.Ordinal);
        }

        [Fact]
        public void Several_conflicts_are_all_reported()
        {
            var assessment = Assess(new[]
            {
                With(RelationshipKind.CoAuthorship, mostRecentOn: Today.AddYears(-1)),
                With(RelationshipKind.CoInvestigator, mostRecentOn: Today.AddYears(-1)),
                With(RelationshipKind.Mentorship)
            });

            Assert.Equal(3, assessment.Conflicts.Count);
            Assert.Equal(ConflictSeverity.Absolute, assessment.Severity);
        }

        [Fact]
        public void The_decision_summary_is_available_in_both_official_languages()
        {
            var assessment = Assess(new[] { With(RelationshipKind.Supervision) });

            var english = assessment.ToDecisionSummary(Language.English);
            var french = assessment.ToDecisionSummary(Language.French);

            Assert.Contains("COI-006", english, StringComparison.Ordinal);
            Assert.Contains("COI-006", french, StringComparison.Ordinal);
            Assert.NotEqual(english, french);
        }

        [Fact]
        public void A_clear_assessment_says_so_in_both_languages()
        {
            var assessment = Assess();

            Assert.Contains("No conflict", assessment.ToDecisionSummary(Language.English), StringComparison.Ordinal);
            Assert.Contains("Aucun conflit", assessment.ToDecisionSummary(Language.French), StringComparison.Ordinal);
        }

        [Fact]
        public void The_assessment_date_is_recorded()
        {
            // Conflicts expire. A committee needs to know whether it is reading a current
            // judgement or one made against a lookback window that has since moved on.
            Assert.Equal(Today, Assess().AssessedOn);
        }

        // ── Panel filtering ───────────────────────────────────────────────────────────

        [Fact]
        public void Eligible_reviewers_excludes_the_disqualified()
        {
            var assessments = new[]
            {
                Assess(),
                Assess(new[] { With(RelationshipKind.Supervision) }),
                Assess(reviewerHasOwnApplication: true)
            };

            var strict = ConflictOfInterestDetector.EligibleReviewers(assessments);
            var permissive = ConflictOfInterestDetector.EligibleReviewers(assessments, includeDeclarable: true);

            Assert.Single(strict);
            Assert.Equal(2, permissive.Count);
        }

        [Fact]
        public void A_panel_can_be_assessed_in_one_call()
        {
            var application = Build.Application();

            var requests = Enumerable.Range(20, 5).Select(id => new ConflictAssessmentRequest(
                Build.Person(id, institutionId: 2),
                application,
                Today));

            Assert.Equal(5, new ConflictOfInterestDetector().AssessMany(requests).Count);
        }

        // ── Guards ────────────────────────────────────────────────────────────────────

        [Fact]
        public void A_relationship_with_oneself_is_refused()
        {
            Assert.Throws<ArgumentException>(() =>
                new Relationship(Build.Id(1), Build.Id(1), RelationshipKind.CoAuthorship));
        }

        [Fact]
        public void A_relationship_lookup_is_direction_independent()
        {
            var graph = new RelationshipGraph(new[]
            {
                new Relationship(Build.Id(1), Build.Id(2), RelationshipKind.Supervision)
            });

            Assert.Single(graph.Between(Build.Id(1), Build.Id(2)));
            Assert.Single(graph.Between(Build.Id(2), Build.Id(1)));
        }

        [Fact]
        public void An_empty_graph_returns_nothing_rather_than_failing()
        {
            Assert.Empty(RelationshipGraph.Empty.Between(Build.Id(1), Build.Id(2)));
        }

        [Fact]
        public void A_policy_with_a_declarable_window_shorter_than_the_disqualifying_one_is_refused()
        {
            Assert.Throws<ArgumentException>(() =>
                new ConflictPolicy(coAuthorshipDisqualifyingYears: 10, coAuthorshipDeclarableYears: 5));
        }
    }
}
