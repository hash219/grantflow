using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>
    /// Shared plumbing for eligibility rules.
    /// </summary>
    /// <remarks>
    /// Exists so a rule class contains its decision and nothing else. The helpers bind
    /// findings to the rule's own <see cref="IEligibilityRule.Code"/>, which removes the
    /// copy-paste defect where a new rule reports under the code it was copied from.
    /// </remarks>
    public abstract class EligibilityRuleBase : IEligibilityRule
    {
        /// <inheritdoc />
        public abstract string Code { get; }

        /// <inheritdoc />
        public abstract LocalizedText Description { get; }

        /// <inheritdoc />
        public abstract EvaluationOutcome Evaluate(EligibilityContext context);

        /// <summary>No finding. The rule is satisfied.</summary>
        protected static EvaluationOutcome Pass => EvaluationOutcome.Empty;

        /// <summary>Produces a blocking finding under this rule's code.</summary>
        protected EvaluationOutcome Block(LocalizedText message, string? field = null, string? evidence = null) =>
            EvaluationOutcome.FromMessage(ValidationMessage.Blocking(Code, message, field, evidence));

        /// <summary>Produces a warning under this rule's code.</summary>
        protected EvaluationOutcome Warn(LocalizedText message, string? field = null, string? evidence = null) =>
            EvaluationOutcome.FromMessage(ValidationMessage.Warning(Code, message, field, evidence));

        /// <summary>
        /// Produces a finding whose severity depends on the gate: a warning at submission,
        /// blocking before funds are released.
        /// </summary>
        /// <remarks>
        /// The escalating pattern. Used for anything an applicant can reasonably still be
        /// chasing at the deadline — certificates, payment details — but which must be
        /// resolved before money moves.
        /// </remarks>
        protected EvaluationOutcome BlockAtAward(
            EligibilityContext context, LocalizedText message, string? field = null, string? evidence = null) =>
            context.IsAwardRelease
                ? Block(message, field, evidence)
                : Warn(message, field, evidence);
    }
}
