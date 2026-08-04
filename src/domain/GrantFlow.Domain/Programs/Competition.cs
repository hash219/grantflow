using System;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Programs
{
    /// <summary>
    /// The policy settings that govern what may be submitted to a competition.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every value here is data, not code. Programme staff change these between competition
    /// cycles far more often than developers change rules, and the two must be able to move
    /// at different speeds. A competition that raises its maximum request should not require
    /// a deployment.
    /// </para>
    /// <para>
    /// The rules that <em>interpret</em> this policy live in
    /// <c>GrantFlow.Domain.Eligibility</c> and are versioned with the code, because changing
    /// the meaning of a rule is a change to the programme's decisions and needs the same
    /// scrutiny as any other logic change.
    /// </para>
    /// </remarks>
    public sealed class EligibilityPolicy
    {
        /// <summary>Creates a policy.</summary>
        public EligibilityPolicy(
            Money maximumRequest,
            int minimumDurationYears = 1,
            int maximumDurationYears = 5,
            int maximumCoApplicants = 10,
            int maximumConcurrentAwardsAsPrincipal = 1,
            bool requiresOrcid = true,
            bool requiresInstitutionalEndorsement = true,
            bool requiresBilingualPublicSummary = true,
            decimal travelCapPercentage = 20m,
            Money equipmentJustificationThreshold = default,
            bool allowsPartialFunding = false)
        {
            if (minimumDurationYears < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minimumDurationYears), minimumDurationYears, "Minimum duration must be at least one year.");
            }

            if (maximumDurationYears < minimumDurationYears)
            {
                throw new ArgumentException(
                    "Maximum duration must not be shorter than minimum duration.", nameof(maximumDurationYears));
            }

            MaximumRequest = maximumRequest;
            MinimumDurationYears = minimumDurationYears;
            MaximumDurationYears = maximumDurationYears;
            MaximumCoApplicants = maximumCoApplicants;
            MaximumConcurrentAwardsAsPrincipal = maximumConcurrentAwardsAsPrincipal;
            RequiresOrcid = requiresOrcid;
            RequiresInstitutionalEndorsement = requiresInstitutionalEndorsement;
            RequiresBilingualPublicSummary = requiresBilingualPublicSummary;
            TravelCapPercentage = travelCapPercentage;
            EquipmentJustificationThreshold = equipmentJustificationThreshold.IsZero
                ? Money.FromDollars(5_000m)
                : equipmentJustificationThreshold;
            AllowsPartialFunding = allowsPartialFunding;
        }

        /// <summary>The largest total any single application may request.</summary>
        public Money MaximumRequest { get; }

        /// <summary>Shortest permitted project duration, in years.</summary>
        public int MinimumDurationYears { get; }

        /// <summary>Longest permitted project duration, in years.</summary>
        public int MaximumDurationYears { get; }

        /// <summary>Largest permitted number of co-applicants.</summary>
        public int MaximumCoApplicants { get; }

        /// <summary>
        /// How many awards from this programme a researcher may hold as principal
        /// investigator at once.
        /// </summary>
        public int MaximumConcurrentAwardsAsPrincipal { get; }

        /// <summary>Whether a validated ORCID iD is required from the principal investigator.</summary>
        public bool RequiresOrcid { get; }

        /// <summary>Whether the administering institution must endorse before submission is complete.</summary>
        public bool RequiresInstitutionalEndorsement { get; }

        /// <summary>
        /// Whether a public summary is required in both official languages.
        /// </summary>
        /// <remarks>
        /// Awards are disclosed publicly, and public-facing content must exist in English
        /// and French. Collecting the French summary at submission — rather than chasing it
        /// after an award is announced — is the difference between a working process and a
        /// standing backlog of translation requests.
        /// </remarks>
        public bool RequiresBilingualPublicSummary { get; }

        /// <summary>Maximum share of the total budget that may be requested for travel.</summary>
        public decimal TravelCapPercentage { get; }

        /// <summary>Equipment lines at or above this value require a written justification.</summary>
        public Money EquipmentJustificationThreshold { get; }

        /// <summary>
        /// Whether the committee may fund an application below its requested amount in order
        /// to fit the envelope.
        /// </summary>
        public bool AllowsPartialFunding { get; }

        /// <summary>A permissive default, useful in tests and for open-call programmes.</summary>
        public static EligibilityPolicy Default => new EligibilityPolicy(Money.FromDollars(500_000m));
    }

    /// <summary>
    /// A funding opportunity with a deadline, an envelope, and a policy.
    /// </summary>
    public sealed class Competition
    {
        /// <summary>Creates a competition.</summary>
        public Competition(
            Guid id,
            string code,
            LocalizedText title,
            DateTime opensOn,
            DateTime closesOn,
            Money budgetEnvelope,
            EligibilityPolicy policy,
            DateTime? earliestStartDate = null,
            DateTime? latestStartDate = null)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("A competition identifier is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("A competition code is required.", nameof(code));
            }

            if (closesOn <= opensOn)
            {
                throw new ArgumentException(
                    "A competition must close after it opens.", nameof(closesOn));
            }

            Id = id;
            Code = code.Trim().ToUpperInvariant();
            Title = title ?? throw new ArgumentNullException(nameof(title));
            OpensOn = opensOn;
            ClosesOn = closesOn;
            BudgetEnvelope = budgetEnvelope;
            Policy = policy ?? throw new ArgumentNullException(nameof(policy));
            EarliestStartDate = earliestStartDate;
            LatestStartDate = latestStartDate;
        }

        /// <summary>Unique identifier.</summary>
        public Guid Id { get; }

        /// <summary>Short public code, for example <c>DG-2026</c>.</summary>
        public string Code { get; }

        /// <summary>The competition's title in both official languages.</summary>
        public LocalizedText Title { get; }

        /// <summary>When the competition begins accepting applications.</summary>
        public DateTime OpensOn { get; }

        /// <summary>The submission deadline, inclusive of the whole day.</summary>
        public DateTime ClosesOn { get; }

        /// <summary>Total funds available to award across this competition.</summary>
        public Money BudgetEnvelope { get; }

        /// <summary>The policy governing what may be submitted.</summary>
        public EligibilityPolicy Policy { get; }

        /// <summary>Earliest permitted project start date, where the programme constrains it.</summary>
        public DateTime? EarliestStartDate { get; }

        /// <summary>Latest permitted project start date, where the programme constrains it.</summary>
        public DateTime? LatestStartDate { get; }

        /// <summary>True when the competition is accepting submissions on the supplied date.</summary>
        public bool IsOpenOn(DateTime date) =>
            date.Date >= OpensOn.Date && date.Date <= ClosesOn.Date;

        /// <inheritdoc />
        public override string ToString() => $"{Code} — {Title.English}";
    }
}
