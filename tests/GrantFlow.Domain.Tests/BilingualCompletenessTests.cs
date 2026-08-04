using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Eligibility;
using GrantFlow.Domain.PeerReview;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests
{
    /// <summary>
    /// The build gate that holds the bilingual line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Bilingual delivery does not fail because someone decides French does not matter. It
    /// fails one string at a time, under deadline, in a rule added on the Thursday before a
    /// competition closes. By the time anyone notices, there are two hundred of them.
    /// </para>
    /// <para>
    /// <see cref="LocalizedText"/> makes an English-only string impossible to construct by
    /// accident. These tests close the two gaps the type cannot: text that reaches a user
    /// through the deliberate <c>SystemText</c> escape hatch, and text whose placeholders
    /// were never substituted — which produces a message reading "the reviewer and {0}".
    /// </para>
    /// <para>
    /// This suite has already earned its place: it caught five conflict of interest messages
    /// shipping a literal <c>{0}</c> to users.
    /// </para>
    /// </remarks>
    public class BilingualCompletenessTests
    {
        private static readonly Regex UnsubstitutedPlaceholder = new Regex(@"\{\d+\}", RegexOptions.Compiled);

        private static readonly DateTime ScreeningDate = new DateTime(2026, 7, 1);

        // ── Rule metadata ─────────────────────────────────────────────────────────────

        [Fact]
        public void Every_eligibility_rule_describes_itself_in_both_official_languages()
        {
            foreach (var rule in EligibilityRuleEngine.StandardRules())
            {
                Assert.True(
                    rule.Description.IsUserFacingComplete,
                    $"Rule {rule.Code} describes itself with system text.");

                Assert.False(
                    string.Equals(rule.Description.English, rule.Description.French, StringComparison.Ordinal),
                    $"Rule {rule.Code} has identical English and French descriptions, which almost " +
                    "always means the French was pasted from the English.");
            }
        }

        [Fact]
        public void Every_eligibility_rule_has_a_code_in_the_expected_shape()
        {
            // Codes are what dashboards aggregate, what support desks search, and what
            // programme staff cite when a decision is challenged. They are an interface.
            foreach (var rule in EligibilityRuleEngine.StandardRules())
            {
                Assert.Matches(@"^ELIG-\d{3}$", rule.Code);
            }
        }

        // ── Findings actually produced ────────────────────────────────────────────────

        [Fact]
        public void No_eligibility_finding_reaches_a_user_with_an_unsubstituted_placeholder()
        {
            foreach (var message in AllEligibilityFindings())
            {
                Assert.False(
                    UnsubstitutedPlaceholder.IsMatch(message.Message.English),
                    $"{message.Code} (English) contains an unsubstituted placeholder: {message.Message.English}");

                Assert.False(
                    UnsubstitutedPlaceholder.IsMatch(message.Message.French),
                    $"{message.Code} (French) contains an unsubstituted placeholder: {message.Message.French}");
            }
        }

        [Fact]
        public void No_eligibility_finding_reaches_a_user_in_only_one_language()
        {
            foreach (var message in AllEligibilityFindings())
            {
                Assert.True(
                    message.Message.IsUserFacingComplete,
                    $"{message.Code} was built as system text but is shown to applicants.");
            }
        }

        [Fact]
        public void No_eligibility_finding_has_identical_english_and_french()
        {
            foreach (var message in AllEligibilityFindings())
            {
                Assert.False(
                    string.Equals(message.Message.English, message.Message.French, StringComparison.Ordinal),
                    $"{message.Code} has identical text in both languages.");
            }
        }

        [Fact]
        public void No_conflict_finding_reaches_a_user_with_an_unsubstituted_placeholder()
        {
            // The regression this suite exists for. Five conflict messages shipped a literal
            // "{0}" because the bilingual text was built but never formatted.
            foreach (var conflict in AllConflictFindings())
            {
                Assert.False(
                    UnsubstitutedPlaceholder.IsMatch(conflict.Rationale.English),
                    $"{conflict.Code} (English) contains an unsubstituted placeholder: {conflict.Rationale.English}");

                Assert.False(
                    UnsubstitutedPlaceholder.IsMatch(conflict.Rationale.French),
                    $"{conflict.Code} (French) contains an unsubstituted placeholder: {conflict.Rationale.French}");
            }
        }

        [Fact]
        public void No_conflict_finding_reaches_a_user_in_only_one_language()
        {
            foreach (var conflict in AllConflictFindings())
            {
                Assert.True(
                    conflict.Rationale.IsUserFacingComplete,
                    $"{conflict.Code} was built as system text but is shown to reviewers and chairs.");
            }
        }

        [Fact]
        public void No_conflict_finding_has_identical_english_and_french()
        {
            foreach (var conflict in AllConflictFindings())
            {
                Assert.False(
                    string.Equals(conflict.Rationale.English, conflict.Rationale.French, StringComparison.Ordinal),
                    $"{conflict.Code} has identical text in both languages.");
            }
        }

        [Fact]
        public void All_twelve_conflict_rules_are_exercised_by_this_gate()
        {
            // A completeness gate that only reaches half the messages provides half the
            // assurance while reading as though it provides all of it.
            var covered = AllConflictFindings().Select(c => c.Code).Distinct().OrderBy(c => c).ToList();

            Assert.Equal(12, covered.Count);
        }

        [Fact]
        public void At_least_twenty_eligibility_findings_are_exercised_by_this_gate()
        {
            var covered = AllEligibilityFindings().Select(m => m.Code).Distinct().ToList();

            Assert.True(
                covered.Count >= 20,
                $"Only {covered.Count} distinct eligibility findings were triggered; the gate is not " +
                "reaching the whole rule set.");
        }

        // ── Fixtures that trigger everything ──────────────────────────────────────────

        private static List<ValidationMessage> AllEligibilityFindings()
        {
            var findings = new List<ValidationMessage>();
            var engine = new EligibilityRuleEngine();

            foreach (var context in ViolatingContexts())
            {
                findings.AddRange(engine.Evaluate(context).Messages);
            }

            return findings;
        }

        private static IEnumerable<EligibilityContext> ViolatingContexts()
        {
            // A deliberately terrible application: late, wrong duration, empty budget, a
            // trainee as principal investigator, no ORCID, no endorsement, no summary.
            yield return new EligibilityContext(
                Build.Application(
                    principal: Build.Person(
                        position: AcademicPosition.GraduateStudent,
                        orcid: null,
                        appointmentEndsOn: new DateTime(2026, 12, 31),
                        activeAwards: new[] { 500 }),
                    budget: BudgetRequest.Empty,
                    durationYears: 9,
                    withPublicSummary: false,
                    endorsed: false,
                    submittedOn: new DateTime(2026, 8, 15),
                    required: CertificationRequirement.HumanParticipants
                              | CertificationRequirement.Animals
                              | CertificationRequirement.Biohazards
                              | CertificationRequirement.EnvironmentalAssessment),
                Build.Competition(
                    earliestStart: new DateTime(2027, 1, 1),
                    policy: Build.Policy(maximumCoApplicants: 0)),
                Build.Institution(status: InstitutionEligibilityStatus.Suspended, businessNumber: null),
                ScreeningDate,
                EligibilityStage.AwardRelease,
                principalHasAnotherApplicationInCompetition: true);

            // Budget-shaped violations, which the first context cannot reach because it has
            // no budget at all.
            var principal = Build.Person(10);

            yield return new EligibilityContext(
                Build.Application(
                    principal: principal,
                    coApplicants: new[] { principal, Build.Person(50), Build.Person(50) },
                    durationYears: 3,
                    budget: Build.Budget(
                        (BudgetCategory.Equipment, 1, 40_000m),
                        (BudgetCategory.Travel, 1, 80_000m),
                        (BudgetCategory.Other, 1, 5_000m),
                        (BudgetCategory.Personnel, 3, 1_000m))),
                Build.Competition(policy: Build.Policy(maximumRequest: 50_000m)),
                Build.Institution(eligibilityExpiresOn: new DateTime(2026, 1, 1)),
                ScreeningDate,
                EligibilityStage.Submission);

            // A start date past the latest permitted, which the first context cannot produce
            // because it triggers the earliest-date branch instead.
            yield return new EligibilityContext(
                Build.Application(startDate: new DateTime(2029, 1, 1)),
                Build.Competition(latestStart: new DateTime(2026, 12, 31)),
                Build.Institution(),
                ScreeningDate,
                EligibilityStage.Submission);

            // A duration below the permitted minimum.
            yield return new EligibilityContext(
                Build.Application(durationYears: 1, budget: Build.EvenBudget(1)),
                Build.Competition(policy: Build.Policy(minimumDurationYears: 3)),
                Build.Institution(),
                ScreeningDate,
                EligibilityStage.Submission);
        }

        private static List<Conflict> AllConflictFindings()
        {
            var findings = new List<Conflict>();
            var detector = new ConflictOfInterestDetector();
            var today = new DateTime(2026, 6, 1);

            var application = Build.Application(
                principal: Build.Person(10, institutionId: 1),
                institutionId: 1);

            // COI-001: the reviewer is the applicant.
            findings.AddRange(detector.Assess(new ConflictAssessmentRequest(
                Build.Person(10, institutionId: 1), application, today)).Conflicts);

            // COI-002: identical institution.
            findings.AddRange(detector.Assess(new ConflictAssessmentRequest(
                Build.Person(20, institutionId: 1), application, today)).Conflicts);

            // COI-003: affiliated organisation.
            var affiliate = Build.Institution(3, "Affiliated Institute", parentId: 1);
            findings.AddRange(detector.Assess(new ConflictAssessmentRequest(
                Build.Person(20, institutionId: 3),
                application,
                today,
                affiliate,
                new Dictionary<Guid, Institution>
                {
                    [Build.Id(3)] = affiliate,
                    [Build.Id(1)] = Build.Institution(1)
                })).Conflicts);

            // COI-004 through COI-011: one request per relationship kind, plus the older
            // co-authorship window that produces COI-005 rather than COI-004.
            var kinds = new[]
            {
                (RelationshipKind.CoAuthorship, today.AddYears(-1)),
                (RelationshipKind.CoAuthorship, today.AddYears(-8)),
                (RelationshipKind.Supervision, today.AddYears(-20)),
                (RelationshipKind.CoInvestigator, today.AddYears(-1)),
                (RelationshipKind.FamilyOrPersonal, today),
                (RelationshipKind.CommercialInterest, today),
                (RelationshipKind.Adversarial, today),
                (RelationshipKind.Mentorship, today)
            };

            foreach (var (kind, mostRecent) in kinds)
            {
                findings.AddRange(detector.Assess(new ConflictAssessmentRequest(
                    Build.Person(20, institutionId: 2),
                    application,
                    today,
                    relationships: new RelationshipGraph(new[]
                    {
                        new Relationship(Build.Id(20), Build.Id(10), kind, mostRecent)
                    }))).Conflicts);
            }

            // COI-012: the reviewer is competing in the same competition.
            findings.AddRange(detector.Assess(new ConflictAssessmentRequest(
                Build.Person(20, institutionId: 2),
                application,
                today,
                reviewerHasApplicationInSameCompetition: true)).Conflicts);

            return findings;
        }
    }
}
