using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility
{
    /// <summary>
    /// One eligibility rule.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each rule is a separate class with a stable code, one reason to change, and its own
    /// tests. Adding a policy requirement means adding a class and registering it; it does
    /// not mean editing a method that twenty other requirements already share.
    /// </para>
    /// <para>
    /// This matters most when policy changes under time pressure. A programme officer asking
    /// for a new screen two weeks before a deadline should be a small, reviewable, testable
    /// addition — not an edit to a four-hundred-line method that every other screen depends
    /// on.
    /// </para>
    /// </remarks>
    public interface IEligibilityRule
    {
        /// <summary>The stable code this rule reports findings under, for example <c>ELIG-001</c>.</summary>
        string Code { get; }

        /// <summary>A short description of what the rule checks, for documentation and audit.</summary>
        LocalizedText Description { get; }

        /// <summary>Evaluates the rule and returns every finding it produces.</summary>
        EvaluationOutcome Evaluate(EligibilityContext context);
    }
}
