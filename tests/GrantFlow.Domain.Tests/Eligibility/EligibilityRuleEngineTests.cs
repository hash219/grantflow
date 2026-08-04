using System;
using System.Linq;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Eligibility;
using GrantFlow.Domain.Eligibility.Rules;
using GrantFlow.Domain.Programs;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests.Eligibility
{
    public class EligibilityRuleEngineTests
    {
        private static readonly DateTime ScreeningDate = new DateTime(2026, 7, 1);

        private static EvaluationOutcome Evaluate(
            Application? application = null,
            Competition? competition = null,
            Institution? institution = null,
            EligibilityStage stage = EligibilityStage.Submission,
            bool duplicateApplication = false)
        {
            var context = new EligibilityContext(
                application ?? Build.Application(),
                competition ?? Build.Competition(),
                institution ?? Build.Institution(),
                ScreeningDate,
                stage,
                duplicateApplication);

            return new EligibilityRuleEngine().Evaluate(context);
        }

        // ── The clean case ────────────────────────────────────────────────────────────

        [Fact]
        public void A_complete_and_correct_application_produces_no_findings()
        {
            var outcome = Evaluate();

            Assert.True(outcome.IsClean);
            Assert.True(outcome.IsSatisfied);
        }

        // ── Every rule fires when it should ───────────────────────────────────────────

        [Fact]
        public void ELIG_001_catches_a_late_submission()
        {
            var outcome = Evaluate(Build.Application(submittedOn: new DateTime(2026, 7, 15)));

            Assert.Contains("ELIG-001", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_001_does_not_judge_a_draft()
        {
            // Screening a draft against the deadline shows the applicant an error for a
            // deadline they have not yet missed.
            var outcome = Evaluate(Build.Application(
                status: ApplicationStatus.Draft, submittedOn: null));

            Assert.DoesNotContain("ELIG-001", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_002_catches_a_start_date_outside_the_window()
        {
            var outcome = Evaluate(
                Build.Application(startDate: new DateTime(2026, 5, 1)),
                Build.Competition(earliestStart: new DateTime(2026, 9, 1)));

            Assert.Contains("ELIG-002", outcome.Messages.Select(m => m.Code));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(7)]
        public void ELIG_003_catches_a_duration_outside_the_permitted_range(int years)
        {
            var application = years == 0
                ? Build.Application(durationYears: 0, budget: BudgetRequest.Empty)
                : Build.Application(durationYears: years);

            var outcome = Evaluate(application);

            Assert.Contains("ELIG-003", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_004_catches_a_budget_that_does_not_match_the_stated_duration()
        {
            // A three-year project with four years of budget is either a data entry error or
            // an attempt to exceed the duration cap.
            var outcome = Evaluate(Build.Application(durationYears: 3, budget: Build.EvenBudget(4)));

            Assert.Contains("ELIG-004", outcome.Messages.Select(m => m.Code));
        }

        [Theory]
        [InlineData(AcademicPosition.GraduateStudent)]
        [InlineData(AcademicPosition.PostdoctoralFellow)]
        [InlineData(AcademicPosition.ResearchAssociate)]
        [InlineData(AcademicPosition.Unspecified)]
        public void ELIG_010_catches_an_appointment_that_cannot_hold_a_grant(AcademicPosition position)
        {
            var outcome = Evaluate(Build.Application(principal: Build.Person(position: position)));

            Assert.Contains("ELIG-010", outcome.Messages.Select(m => m.Code));
        }

        [Theory]
        [InlineData(AcademicPosition.FullProfessor)]
        [InlineData(AcademicPosition.AssociateProfessor)]
        [InlineData(AcademicPosition.AssistantProfessor)]
        [InlineData(AcademicPosition.Emeritus)]
        public void ELIG_010_permits_an_independent_appointment(AcademicPosition position)
        {
            var outcome = Evaluate(Build.Application(principal: Build.Person(position: position)));

            Assert.DoesNotContain("ELIG-010", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_011_warns_but_does_not_block_a_term_appointment_ending_early()
        {
            // Term appointments are routinely renewed, and the institution that endorses the
            // application is accountable for confirming continued eligibility. Blocking here
            // would screen out legitimate applicants over an administrative date.
            var outcome = Evaluate(Build.Application(
                principal: Build.Person(appointmentEndsOn: new DateTime(2027, 6, 30))));

            var finding = outcome.Messages.Single(m => m.Code == "ELIG-011");

            Assert.Equal(Severity.Warning, finding.Severity);
            Assert.True(outcome.IsSatisfied);
        }

        [Fact]
        public void ELIG_012_catches_a_missing_orcid()
        {
            var outcome = Evaluate(Build.Application(principal: Build.Person(orcid: null)));

            Assert.Contains("ELIG-012", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_012_is_skipped_when_the_competition_does_not_require_one()
        {
            var outcome = Evaluate(
                Build.Application(principal: Build.Person(orcid: null)),
                Build.Competition(policy: Build.Policy(requiresOrcid: false)));

            Assert.DoesNotContain("ELIG-012", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_013_catches_a_researcher_at_their_concurrent_award_limit()
        {
            var outcome = Evaluate(Build.Application(
                principal: Build.Person(activeAwards: new[] { 500 })));

            Assert.Contains("ELIG-013", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_014_catches_a_second_application_to_the_same_competition()
        {
            var outcome = Evaluate(duplicateApplication: true);

            Assert.Contains("ELIG-014", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_015_catches_too_many_co_applicants()
        {
            var outcome = Evaluate(
                Build.Application(coApplicants: Enumerable.Range(50, 4).Select(i => Build.Person(i))),
                Build.Competition(policy: Build.Policy(maximumCoApplicants: 3)));

            Assert.Contains("ELIG-015", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_016_catches_the_principal_investigator_listed_twice()
        {
            // Usually caused by a form that pre-fills the first co-applicant row. It distorts
            // conflict detection and inflates reported team size.
            var principal = Build.Person(10);

            var outcome = Evaluate(Build.Application(
                principal: principal, coApplicants: new[] { principal }));

            Assert.Contains("ELIG-016", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_016_catches_a_repeated_co_applicant()
        {
            var duplicate = Build.Person(50);

            var outcome = Evaluate(Build.Application(coApplicants: new[] { duplicate, duplicate }));

            Assert.Contains("ELIG-016", outcome.Messages.Select(m => m.Code));
        }

        [Theory]
        [InlineData(InstitutionEligibilityStatus.Ineligible)]
        [InlineData(InstitutionEligibilityStatus.Suspended)]
        public void ELIG_020_catches_an_institution_that_may_not_administer_funds(
            InstitutionEligibilityStatus status)
        {
            var outcome = Evaluate(institution: Build.Institution(status: status));

            Assert.Contains("ELIG-020", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_020_catches_lapsed_recognition()
        {
            // Eligibility can lapse between submission and award, which is why it is evaluated
            // against a date rather than read as a static flag.
            var outcome = Evaluate(institution: Build.Institution(
                eligibilityExpiresOn: new DateTime(2026, 1, 31)));

            Assert.Contains("ELIG-020", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_021_catches_a_missing_institutional_endorsement()
        {
            var outcome = Evaluate(Build.Application(endorsed: false));

            Assert.Contains("ELIG-021", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_022_escalates_from_a_warning_to_a_block_before_payment()
        {
            // Requiring a Business Number from a researcher at the point of application asks
            // them for something their finance office owns. It must, however, stop a payment.
            var institution = Build.Institution(businessNumber: null);

            var atSubmission = Evaluate(institution: institution);
            var atAward = Evaluate(institution: institution, stage: EligibilityStage.AwardRelease);

            Assert.Equal(Severity.Warning, atSubmission.Messages.Single(m => m.Code == "ELIG-022").Severity);
            Assert.Equal(Severity.Blocking, atAward.Messages.Single(m => m.Code == "ELIG-022").Severity);
            Assert.True(atSubmission.IsSatisfied);
            Assert.False(atAward.IsSatisfied);
        }

        [Fact]
        public void ELIG_030_catches_an_empty_budget()
        {
            var outcome = Evaluate(Build.Application(budget: BudgetRequest.Empty));

            Assert.Contains("ELIG-030", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_031_catches_a_request_above_the_competition_maximum()
        {
            var outcome = Evaluate(
                Build.Application(budget: Build.EvenBudget(3, 200_000m)),
                Build.Competition(policy: Build.Policy(maximumRequest: 100_000m)));

            Assert.Contains("ELIG-031", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_032_catches_unjustified_equipment_above_the_threshold()
        {
            var outcome = Evaluate(Build.Application(
                durationYears: 1,
                budget: Build.Budget((BudgetCategory.Equipment, 1, 40_000m))));

            Assert.Contains("ELIG-032", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_032_reports_each_offending_line_separately()
        {
            var outcome = Evaluate(Build.Application(
                durationYears: 2,
                budget: Build.Budget(
                    (BudgetCategory.Equipment, 1, 40_000m),
                    (BudgetCategory.Equipment, 2, 30_000m))));

            Assert.Equal(2, outcome.Messages.Count(m => m.Code == "ELIG-032"));
        }

        [Fact]
        public void ELIG_033_catches_an_unjustified_other_line()
        {
            var outcome = Evaluate(Build.Application(
                durationYears: 1,
                budget: Build.Budget((BudgetCategory.Other, 1, 500m))));

            Assert.Contains("ELIG-033", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_034_warns_about_a_travel_heavy_budget_without_blocking_it()
        {
            // Field research and community-based work in remote regions produce legitimately
            // travel-heavy budgets. The right response is committee attention, not rejection.
            var outcome = Evaluate(Build.Application(
                durationYears: 1,
                budget: Build.Budget(
                    (BudgetCategory.Travel, 1, 60_000m),
                    (BudgetCategory.Personnel, 1, 40_000m))));

            Assert.Equal(Severity.Warning, outcome.Messages.Single(m => m.Code == "ELIG-034").Severity);
            Assert.True(outcome.IsSatisfied);
        }

        [Fact]
        public void ELIG_035_warns_about_a_year_with_no_funding()
        {
            var outcome = Evaluate(Build.Application(
                durationYears: 3,
                budget: Build.Budget(
                    (BudgetCategory.Personnel, 1, 50_000m),
                    (BudgetCategory.Personnel, 3, 50_000m))));

            Assert.Contains("ELIG-035", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_040_catches_a_missing_public_summary()
        {
            var outcome = Evaluate(Build.Application(withPublicSummary: false));

            Assert.Contains("ELIG-040", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void ELIG_041_escalates_outstanding_certifications_before_payment()
        {
            var application = Build.Application(
                required: CertificationRequirement.HumanParticipants | CertificationRequirement.Animals,
                held: CertificationRequirement.HumanParticipants);

            var atSubmission = Evaluate(application);
            var atAward = Evaluate(application, stage: EligibilityStage.AwardRelease);

            Assert.Equal(Severity.Warning, atSubmission.Messages.Single(m => m.Code == "ELIG-041").Severity);
            Assert.Equal(Severity.Blocking, atAward.Messages.Single(m => m.Code == "ELIG-041").Severity);
        }

        [Fact]
        public void ELIG_041_names_only_the_certifications_still_outstanding()
        {
            var outcome = Evaluate(Build.Application(
                required: CertificationRequirement.HumanParticipants | CertificationRequirement.Animals,
                held: CertificationRequirement.HumanParticipants));

            var message = outcome.Messages.Single(m => m.Code == "ELIG-041").Message;

            Assert.Contains("animal", message.English, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("human", message.English, StringComparison.OrdinalIgnoreCase);
        }

        // ── Engine behaviour ──────────────────────────────────────────────────────────

        [Fact]
        public void Every_problem_is_reported_at_once_rather_than_one_at_a_time()
        {
            // An applicant who fixes one problem, resubmits, and is told about the next
            // problem — six times — is an applicant the programme has failed.
            var outcome = Evaluate(Build.Application(
                principal: Build.Person(position: AcademicPosition.GraduateStudent, orcid: null),
                withPublicSummary: false,
                endorsed: false,
                budget: BudgetRequest.Empty,
                durationYears: 9));

            Assert.True(outcome.BlockingMessages.Count >= 5);
        }

        [Fact]
        public void A_rule_that_throws_fails_closed_rather_than_passing_silently()
        {
            // A defect in one rule must not quietly widen eligibility.
            var engine = new EligibilityRuleEngine(new[] { new ThrowingRule() });

            var outcome = engine.Evaluate(new EligibilityContext(
                Build.Application(), Build.Competition(), Build.Institution(), ScreeningDate));

            Assert.True(outcome.HasBlockingFailures);
            Assert.Contains("ELIG-000", outcome.Messages.Select(m => m.Code));
        }

        [Fact]
        public void A_contained_rule_failure_records_which_rule_broke()
        {
            var engine = new EligibilityRuleEngine(new[] { new ThrowingRule() });

            var outcome = engine.Evaluate(new EligibilityContext(
                Build.Application(), Build.Competition(), Build.Institution(), ScreeningDate));

            Assert.Contains("ELIG-999", outcome.Messages.Single().Evidence!, StringComparison.Ordinal);
        }

        [Fact]
        public void A_contained_rule_failure_does_not_leak_details_to_the_user()
        {
            var engine = new EligibilityRuleEngine(new[] { new ThrowingRule() });

            var outcome = engine.Evaluate(new EligibilityContext(
                Build.Application(), Build.Competition(), Build.Institution(), ScreeningDate));

            Assert.DoesNotContain(
                "secret", outcome.Messages.Single().Message.English, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Duplicate_rule_codes_are_refused_at_construction()
        {
            // Two rules sharing a code makes findings ambiguous in reporting and in any
            // automation keyed on the code. Caught before it can reach an environment.
            Assert.Throws<ArgumentException>(() =>
                new EligibilityRuleEngine(new[] { new ThrowingRule(), new ThrowingRule() }));
        }

        [Fact]
        public void The_standard_rule_set_has_no_duplicate_codes()
        {
            var codes = EligibilityRuleEngine.StandardRules().Select(r => r.Code).ToList();

            Assert.Equal(codes.Count, codes.Distinct().Count());
        }

        [Fact]
        public void A_single_rule_can_be_evaluated_on_its_own()
        {
            var engine = new EligibilityRuleEngine();

            var outcome = engine.EvaluateOnly("ELIG-030", new EligibilityContext(
                Build.Application(budget: BudgetRequest.Empty),
                Build.Competition(), Build.Institution(), ScreeningDate));

            Assert.Equal("ELIG-030", outcome.Messages.Single().Code);
        }

        [Fact]
        public void Evaluating_an_unknown_rule_code_is_refused()
        {
            Assert.Throws<ArgumentException>(() => new EligibilityRuleEngine().EvaluateOnly(
                "ELIG-XXX",
                new EligibilityContext(
                    Build.Application(), Build.Competition(), Build.Institution(), ScreeningDate)));
        }

        [Fact]
        public void The_user_message_lists_only_blocking_findings()
        {
            // An error dialog that also lists warnings trains users to dismiss the whole thing
            // without reading it.
            var outcome = Evaluate(Build.Application(
                withPublicSummary: false,
                principal: Build.Person(appointmentEndsOn: new DateTime(2027, 1, 1))));

            var message = outcome.ToUserMessage(Language.English);

            Assert.Contains("ELIG-040", outcome.BlockingMessages.Select(m => m.Code));
            Assert.Contains("public summary", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("appointment", message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void The_user_message_is_produced_in_the_requested_language()
        {
            var outcome = Evaluate(Build.Application(withPublicSummary: false));

            Assert.Contains("cannot proceed", outcome.ToUserMessage(Language.English), StringComparison.Ordinal);
            Assert.Contains("ne peut pas", outcome.ToUserMessage(Language.French), StringComparison.Ordinal);
        }

        [Fact]
        public void A_clean_outcome_produces_no_user_message()
        {
            Assert.Equal(string.Empty, Evaluate().ToUserMessage(Language.English));
        }

        [Fact]
        public void The_audit_string_includes_warnings_as_well_as_blocks()
        {
            var outcome = Evaluate(Build.Application(
                withPublicSummary: false,
                principal: Build.Person(appointmentEndsOn: new DateTime(2027, 1, 1))));

            var audit = outcome.ToAuditString(Language.English);

            Assert.Contains("BLOCKING", audit, StringComparison.Ordinal);
            Assert.Contains("WARNING", audit, StringComparison.Ordinal);
        }

        private sealed class ThrowingRule : EligibilityRuleBase
        {
            public override string Code => "ELIG-999";

            public override LocalizedText Description =>
                LocalizedText.Create("A rule that fails.", "Une règle qui échoue.");

            public override EvaluationOutcome Evaluate(EligibilityContext context) =>
                throw new InvalidOperationException("secret internal detail");
        }
    }
}
