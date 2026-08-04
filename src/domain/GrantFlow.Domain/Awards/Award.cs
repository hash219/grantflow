using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Fiscal;

namespace GrantFlow.Domain.Awards
{
    /// <summary>How often funds are released within a year.</summary>
    public enum InstalmentFrequency
    {
        /// <summary>One payment per fiscal year.</summary>
        Annual = 1,

        /// <summary>Two payments per fiscal year.</summary>
        SemiAnnual = 2,

        /// <summary>Four payments per fiscal year.</summary>
        Quarterly = 4
    }

    /// <summary>Where an instalment stands.</summary>
    public enum InstalmentStatus
    {
        /// <summary>Planned but not yet released.</summary>
        Scheduled = 0,

        /// <summary>Released to the institution.</summary>
        Disbursed = 1,

        /// <summary>Cancelled, typically by an amendment.</summary>
        Cancelled = 2,

        /// <summary>Withheld pending resolution of a compliance matter.</summary>
        Suspended = 3
    }

    /// <summary>
    /// A funded grant.
    /// </summary>
    public sealed class Award
    {
        private readonly IReadOnlyList<decimal> _annualWeights;

        /// <summary>Creates an award.</summary>
        /// <param name="id">Unique identifier.</param>
        /// <param name="referenceNumber">The reference quoted in correspondence and on payments.</param>
        /// <param name="applicationId">The application this award arose from.</param>
        /// <param name="institutionId">The institution funds are paid to.</param>
        /// <param name="totalAmount">The total value of the award.</param>
        /// <param name="startDate">The first day of the award period.</param>
        /// <param name="endDate">The last day of the award period.</param>
        /// <param name="annualWeights">
        /// The relative size of each project year, normally taken from the approved budget.
        /// Null spreads the award evenly, which is right only when the budget was even.
        /// </param>
        /// <param name="holdbackPercentage">
        /// The share withheld until final reporting obligations are met.
        /// </param>
        public Award(
            Guid id,
            string referenceNumber,
            Guid applicationId,
            Guid institutionId,
            Money totalAmount,
            DateTime startDate,
            DateTime endDate,
            IEnumerable<decimal>? annualWeights = null,
            decimal holdbackPercentage = 0m)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("An award identifier is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(referenceNumber))
            {
                throw new ArgumentException("A reference number is required.", nameof(referenceNumber));
            }

            if (!totalAmount.IsPositive)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(totalAmount), totalAmount.Amount, "An award must be for a positive amount.");
            }

            if (endDate.Date < startDate.Date)
            {
                throw new ArgumentException("An award must end on or after it starts.", nameof(endDate));
            }

            if (holdbackPercentage < 0m || holdbackPercentage >= 100m)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(holdbackPercentage), holdbackPercentage,
                    "The holdback must be at least zero and less than the whole award.");
            }

            Id = id;
            ReferenceNumber = referenceNumber.Trim().ToUpperInvariant();
            ApplicationId = applicationId;
            InstitutionId = institutionId;
            TotalAmount = totalAmount;
            StartDate = startDate.Date;
            EndDate = endDate.Date;
            HoldbackPercentage = holdbackPercentage;

            var weights = annualWeights?.ToList();
            _annualWeights = weights != null && weights.Count > 0 && weights.Sum() > 0m
                ? weights
                : Enumerable.Repeat(1m, Math.Max(1, ProjectYearCount)).ToList();
        }

        /// <summary>Unique identifier.</summary>
        public Guid Id { get; }

        /// <summary>The reference quoted in correspondence and on payments.</summary>
        public string ReferenceNumber { get; }

        /// <summary>The application this award arose from.</summary>
        public Guid ApplicationId { get; }

        /// <summary>The institution funds are paid to.</summary>
        public Guid InstitutionId { get; }

        /// <summary>The total value of the award.</summary>
        public Money TotalAmount { get; }

        /// <summary>The first day of the award period.</summary>
        public DateTime StartDate { get; }

        /// <summary>The last day of the award period.</summary>
        public DateTime EndDate { get; }

        /// <summary>
        /// The share of the award withheld until final reporting obligations are met.
        /// </summary>
        public decimal HoldbackPercentage { get; }

        /// <summary>The relative size of each project year.</summary>
        public IReadOnlyList<decimal> AnnualWeights => _annualWeights;

        /// <summary>The number of project years the award runs for, rounded up.</summary>
        public int ProjectYearCount
        {
            get
            {
                var years = 0;
                var cursor = StartDate;

                while (cursor <= EndDate)
                {
                    years++;
                    cursor = StartDate.AddYears(years);
                }

                return Math.Max(1, years);
            }
        }

        /// <summary>The amount withheld as holdback.</summary>
        public Money HoldbackAmount =>
            HoldbackPercentage <= 0m ? Money.Zero : TotalAmount.Percentage(HoldbackPercentage);

        /// <summary>The amount released through the scheduled instalments.</summary>
        public Money ScheduledAmount => TotalAmount - HoldbackAmount;

        /// <summary>Every fiscal year the award period touches.</summary>
        public IReadOnlyList<FiscalYear> FiscalYearsSpanned => FiscalYear.Spanning(StartDate, EndDate);

        /// <summary>The period covered by one project year, numbered from one.</summary>
        public (DateTime Start, DateTime End) ProjectYearPeriod(int projectYear)
        {
            if (projectYear < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(projectYear), projectYear, "Project years are numbered from one.");
            }

            var start = StartDate.AddYears(projectYear - 1);
            var end = StartDate.AddYears(projectYear).AddDays(-1);

            if (end > EndDate)
            {
                end = EndDate;
            }

            return (start, end);
        }

        /// <inheritdoc />
        public override string ToString() =>
            $"{ReferenceNumber} — {TotalAmount} from {StartDate:yyyy-MM-dd} to {EndDate:yyyy-MM-dd}";
    }
}
