using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Eligibility.Rules;

namespace GrantFlow.Domain.Eligibility
{
    /// <summary>
    /// Runs the eligibility rule set over an application and returns every finding.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine does not short-circuit. An applicant is entitled to be told everything
    /// that is wrong, once, rather than to discover it one item at a time across six
    /// resubmissions.
    /// </para>
    /// <para>
    /// A rule that throws is contained rather than allowed to bring down the whole
    /// evaluation. A defect in one rule must not make an application unassessable — it
    /// surfaces as a blocking finding naming the rule, which is both safe and immediately
    /// diagnosable.
    /// </para>
    /// </remarks>
    public sealed class EligibilityRuleEngine
    {
        private readonly IReadOnlyList<IEligibilityRule> _rules;

        /// <summary>Creates an engine with the standard rule set.</summary>
        public EligibilityRuleEngine()
            : this(StandardRules())
        {
        }

        /// <summary>
        /// Creates an engine with a specific rule set. Used by tests, and by programmes that
        /// need a variant screen.
        /// </summary>
        public EligibilityRuleEngine(IEnumerable<IEligibilityRule> rules)
        {
            if (rules is null)
            {
                throw new ArgumentNullException(nameof(rules));
            }

            _rules = rules.Where(r => r != null).ToList();

            var duplicates = _rules
                .GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Count > 0)
            {
                // Two rules sharing a code makes findings ambiguous in reporting and in any
                // downstream automation keyed on the code. Caught at construction so it
                // cannot reach an environment.
                throw new ArgumentException(
                    "Duplicate rule codes: " + string.Join(", ", duplicates), nameof(rules));
            }
        }

        /// <summary>The rules this engine will apply, in order.</summary>
        public IReadOnlyList<IEligibilityRule> Rules => _rules;

        /// <summary>
        /// The standard rule set applied to every competition.
        /// </summary>
        /// <remarks>
        /// Ordering is presentational only — findings are grouped by subject so the
        /// applicant reads a coherent list rather than an arbitrary one. No rule depends on
        /// another having run first; that independence is what allows them to be tested in
        /// isolation.
        /// </remarks>
        public static IReadOnlyList<IEligibilityRule> StandardRules() => new IEligibilityRule[]
        {
            new CompetitionOpenRule(),
            new ProjectStartWindowRule(),
            new DurationWithinPolicyRule(),
            new DurationMatchesBudgetRule(),

            new PrincipalMayHoldGrantRule(),
            new AppointmentCoversProjectRule(),
            new OrcidRequiredRule(),
            new ConcurrentAwardLimitRule(),
            new DuplicateApplicationRule(),
            new CoApplicantCountRule(),
            new DistinctParticipantsRule(),

            new InstitutionEligibleRule(),
            new InstitutionEndorsementRule(),
            new InstitutionPaymentDetailsRule(),

            new BudgetNotEmptyRule(),
            new BudgetWithinMaximumRule(),
            new EquipmentJustificationRule(),
            new OtherCategoryJustificationRule(),
            new TravelCapRule(),
            new BudgetYearGapRule(),

            new BilingualPublicSummaryRule(),
            new CertificationsRule()
        };

        /// <summary>Evaluates every rule and returns the combined findings.</summary>
        public EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (context is null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var findings = new List<ValidationMessage>();

            foreach (var rule in _rules)
            {
                EvaluationOutcome outcome;

                try
                {
                    outcome = rule.Evaluate(context) ?? EvaluationOutcome.Empty;
                }
                catch (Exception exception)
                {
                    // Fail closed. An unevaluable rule must not read as a pass — that would
                    // let a defect quietly widen eligibility. The rule code and exception
                    // type are recorded as evidence; the message text is not, because it may
                    // contain data that should not reach a user-facing surface.
                    findings.Add(ValidationMessage.Blocking(
                        "ELIG-000",
                        LocalizedText.Create(
                            english: "An eligibility check could not be completed. Programme staff have been notified.",
                            french: "Une vérification d'admissibilité n'a pas pu être effectuée. Le personnel du programme a été avisé."),
                        field: null,
                        evidence: $"Rule {rule.Code} threw {exception.GetType().Name}"));

                    continue;
                }

                findings.AddRange(outcome.Messages);
            }

            return EvaluationOutcome.FromMessages(findings);
        }

        /// <summary>Evaluates a single rule by code. Used for targeted re-checks and diagnostics.</summary>
        public EvaluationOutcome EvaluateOnly(string ruleCode, EligibilityContext context)
        {
            var rule = _rules.FirstOrDefault(
                r => string.Equals(r.Code, ruleCode, StringComparison.OrdinalIgnoreCase));

            if (rule is null)
            {
                throw new ArgumentException($"No rule is registered with code '{ruleCode}'.", nameof(ruleCode));
            }

            return new EligibilityRuleEngine(new[] { rule }).Evaluate(context);
        }
    }
}
