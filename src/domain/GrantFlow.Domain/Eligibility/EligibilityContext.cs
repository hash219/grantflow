using System;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Programs;

namespace GrantFlow.Domain.Eligibility
{
    /// <summary>
    /// Which gate the rules are being run at.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The same rule set runs twice in an application's life, at different strictness. A
    /// missing animal care certificate should not stop a researcher from submitting six
    /// weeks before the deadline — it must stop money from leaving the building.
    /// </para>
    /// <para>
    /// Encoding the gate in the context rather than maintaining two rule sets means the two
    /// gates cannot drift apart, which they always do when they are maintained separately.
    /// </para>
    /// </remarks>
    public enum EligibilityStage
    {
        /// <summary>Screening at submission. Blocks only what makes an application unassessable.</summary>
        Submission = 0,

        /// <summary>Screening before funds are released. Blocks anything that would make payment improper.</summary>
        AwardRelease = 1
    }

    /// <summary>
    /// Everything the eligibility rules need in order to reach a decision.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The context is assembled by the caller — a plugin, a portal API, a batch job — and
    /// the rules themselves perform no lookups. That is what keeps the rule set free of
    /// infrastructure, and it makes every rule trivially testable: construct a context,
    /// assert on the outcome.
    /// </para>
    /// <para>
    /// It also makes the data dependencies explicit. Every field on this type is a query
    /// the adapter must satisfy before evaluation, which is visible at a glance instead of
    /// hidden inside a rule that quietly calls out to a service.
    /// </para>
    /// </remarks>
    public sealed class EligibilityContext
    {
        /// <summary>Creates an evaluation context.</summary>
        public EligibilityContext(
            Application application,
            Competition competition,
            Institution administeringInstitution,
            DateTime evaluatedOn,
            EligibilityStage stage = EligibilityStage.Submission,
            bool principalHasAnotherApplicationInCompetition = false)
        {
            Application = application ?? throw new ArgumentNullException(nameof(application));
            Competition = competition ?? throw new ArgumentNullException(nameof(competition));
            AdministeringInstitution = administeringInstitution
                ?? throw new ArgumentNullException(nameof(administeringInstitution));
            EvaluatedOn = evaluatedOn;
            Stage = stage;
            PrincipalHasAnotherApplicationInCompetition = principalHasAnotherApplicationInCompetition;
        }

        /// <summary>The application under assessment.</summary>
        public Application Application { get; }

        /// <summary>The competition it was submitted to.</summary>
        public Competition Competition { get; }

        /// <summary>The institution that will administer the funds.</summary>
        public Institution AdministeringInstitution { get; }

        /// <summary>
        /// The date the rules are being evaluated against.
        /// </summary>
        /// <remarks>
        /// Supplied rather than read from the clock. Rules that call <c>DateTime.Now</c>
        /// cannot be tested at a boundary, behave differently in a batch re-run than they
        /// did on the day, and are unreproducible when a decision is challenged months
        /// later. Time is an input.
        /// </remarks>
        public DateTime EvaluatedOn { get; }

        /// <summary>Which gate is being applied.</summary>
        public EligibilityStage Stage { get; }

        /// <summary>
        /// Whether the principal investigator already has another live application in this
        /// competition. Resolved by the caller.
        /// </summary>
        public bool PrincipalHasAnotherApplicationInCompetition { get; }

        /// <summary>Convenience accessor for the competition's policy.</summary>
        public EligibilityPolicy Policy => Competition.Policy;

        /// <summary>True when the strict, pre-payment gate is being applied.</summary>
        public bool IsAwardRelease => Stage == EligibilityStage.AwardRelease;
    }
}
