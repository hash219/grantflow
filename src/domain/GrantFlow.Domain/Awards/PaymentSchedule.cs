using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Fiscal;

namespace GrantFlow.Domain.Awards
{
    /// <summary>One scheduled release of funds.</summary>
    public sealed class Instalment
    {
        /// <summary>Creates an instalment.</summary>
        public Instalment(
            int sequence,
            FiscalYear fiscalYear,
            DateTime scheduledOn,
            Money amount,
            bool isHoldback = false,
            InstalmentStatus status = InstalmentStatus.Scheduled)
        {
            if (sequence < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(sequence), sequence, "Instalments are numbered from one.");
            }

            if (amount.IsNegative)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(amount), amount.Amount, "An instalment must not be negative.");
            }

            Sequence = sequence;
            FiscalYear = fiscalYear;
            ScheduledOn = scheduledOn.Date;
            Amount = amount;
            IsHoldback = isHoldback;
            Status = status;
        }

        /// <summary>Position in the schedule, from one.</summary>
        public int Sequence { get; }

        /// <summary>
        /// The fiscal year this payment falls in.
        /// </summary>
        /// <remarks>
        /// Carried on the instalment rather than derived at reporting time. It determines
        /// which appropriation the payment is charged against, so it belongs to the payment
        /// itself and must not be recomputed by whatever happens to be reading it.
        /// </remarks>
        public FiscalYear FiscalYear { get; }

        /// <summary>The date the payment is due.</summary>
        public DateTime ScheduledOn { get; }

        /// <summary>The amount to be released.</summary>
        public Money Amount { get; }

        /// <summary>True when this is the holdback released after final reporting.</summary>
        public bool IsHoldback { get; }

        /// <summary>Where this instalment stands.</summary>
        public InstalmentStatus Status { get; }

        /// <summary>True when funds have left the department.</summary>
        public bool IsDisbursed => Status == InstalmentStatus.Disbursed;

        /// <summary>True when this instalment still counts toward the award's value.</summary>
        public bool IsLive => Status != InstalmentStatus.Cancelled;

        /// <summary>Returns a copy of this instalment in a different state.</summary>
        public Instalment WithStatus(InstalmentStatus status) =>
            new Instalment(Sequence, FiscalYear, ScheduledOn, Amount, IsHoldback, status);

        /// <summary>Returns a copy of this instalment renumbered.</summary>
        public Instalment WithSequence(int sequence) =>
            new Instalment(sequence, FiscalYear, ScheduledOn, Amount, IsHoldback, Status);

        /// <inheritdoc />
        public override string ToString() =>
            $"#{Sequence} {ScheduledOn:yyyy-MM-dd} ({FiscalYear}) {Amount}" +
            (IsHoldback ? " [holdback]" : string.Empty) +
            (Status == InstalmentStatus.Scheduled ? string.Empty : $" [{Status}]");
    }

    /// <summary>The full set of instalments for an award.</summary>
    public sealed class PaymentSchedule
    {
        private readonly IReadOnlyList<Instalment> _instalments;

        /// <summary>Creates a schedule.</summary>
        public PaymentSchedule(Guid awardId, IEnumerable<Instalment> instalments)
        {
            if (instalments is null)
            {
                throw new ArgumentNullException(nameof(instalments));
            }

            AwardId = awardId;
            _instalments = instalments
                .Where(i => i != null)
                .OrderBy(i => i.ScheduledOn)
                .ThenBy(i => i.Sequence)
                .ToList();
        }

        /// <summary>The award this schedule belongs to.</summary>
        public Guid AwardId { get; }

        /// <summary>Every instalment, in date order.</summary>
        public IReadOnlyList<Instalment> Instalments => _instalments;

        /// <summary>The total value of all live instalments.</summary>
        public Money Total => Money.Sum(_instalments.Where(i => i.IsLive).Select(i => i.Amount));

        /// <summary>The total already released.</summary>
        public Money Disbursed => Money.Sum(_instalments.Where(i => i.IsDisbursed).Select(i => i.Amount));

        /// <summary>The total still to be released.</summary>
        public Money Outstanding =>
            Money.Sum(_instalments
                .Where(i => i.IsLive && !i.IsDisbursed)
                .Select(i => i.Amount));

        /// <summary>The number of live instalments.</summary>
        public int Count => _instalments.Count(i => i.IsLive);

        /// <summary>The total falling in one fiscal year.</summary>
        public Money TotalForFiscalYear(FiscalYear fiscalYear) =>
            Money.Sum(_instalments
                .Where(i => i.IsLive && i.FiscalYear == fiscalYear)
                .Select(i => i.Amount));

        /// <summary>
        /// The commitment against each fiscal year, in order.
        /// </summary>
        /// <remarks>
        /// The view finance actually asks for: what this award costs in each year's
        /// appropriation.
        /// </remarks>
        public IReadOnlyList<(FiscalYear FiscalYear, Money Amount)> ByFiscalYear() =>
            _instalments
                .Where(i => i.IsLive)
                .GroupBy(i => i.FiscalYear)
                .OrderBy(g => g.Key)
                .Select(g => (g.Key, Money.Sum(g.Select(i => i.Amount))))
                .ToList();

        /// <summary>Instalments due on or before a date that have not been released.</summary>
        public IReadOnlyList<Instalment> DueBy(DateTime date) =>
            _instalments
                .Where(i => i.IsLive && !i.IsDisbursed && i.ScheduledOn <= date.Date)
                .ToList();

        /// <inheritdoc />
        public override string ToString() =>
            $"{Count} instalment(s) totalling {Total} across {ByFiscalYear().Count} fiscal year(s)";
    }
}
