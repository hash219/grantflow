using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Fiscal;

namespace GrantFlow.Domain.Awards
{
    /// <summary>
    /// Turns an award into a schedule of instalments aligned to federal fiscal years.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A three-year award starting in September does not divide into three equal payments.
    /// It divides across <em>four</em> fiscal years — a part year, two full years, and
    /// another part year — because the federal year runs 1 April to 31 March. Each of those
    /// years commits a different appropriation, so the split is not presentational.
    /// </para>
    /// <para>
    /// The distribution happens in two stages, and the order matters:
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// The award is split across <b>project years</b> using the shape of the approved budget,
    /// so a project that buys its equipment in year one is paid for it in year one.
    /// </description></item>
    /// <item><description>
    /// Each project year is then split across the <b>fiscal years</b> it straddles, pro-rated
    /// by days.
    /// </description></item>
    /// </list>
    /// <para>
    /// Doing it the other way round — fiscal years first — loses the budget's shape entirely
    /// and pays a front-loaded project in flat instalments.
    /// </para>
    /// <para>
    /// Every division goes through <see cref="Money.Allocate"/>, so the instalments sum to
    /// the award exactly. A schedule that sums to $149,999.99 against a $150,000 award is a
    /// rejected payment file and a reconciliation ticket, and it is the kind of defect that
    /// only appears for certain combinations of amount and duration — which is exactly the
    /// kind that survives manual testing.
    /// </para>
    /// </remarks>
    public sealed class PaymentScheduleGenerator
    {
        private readonly PaymentScheduleOptions _options;

        /// <summary>Creates a generator using the supplied options, or the standard ones.</summary>
        public PaymentScheduleGenerator(PaymentScheduleOptions? options = null)
        {
            _options = options ?? PaymentScheduleOptions.Default;
        }

        /// <summary>The options in force.</summary>
        public PaymentScheduleOptions Options => _options;

        /// <summary>Builds the schedule for an award.</summary>
        /// <param name="award">The award to schedule.</param>
        /// <param name="frequency">
        /// How often funds are released within a year. Falls back to the configured default.
        /// </param>
        public PaymentSchedule Generate(Award award, InstalmentFrequency? frequency = null)
        {
            if (award is null)
            {
                throw new ArgumentNullException(nameof(award));
            }

            var byFiscalYear = DistributeAcrossFiscalYears(
                award.ScheduledAmount, award.StartDate, award.EndDate, NormaliseWeights(award));

            var instalments = BuildInstalments(
                byFiscalYear, award.StartDate, award.EndDate, frequency ?? _options.Frequency);

            var holdback = award.HoldbackAmount;

            if (holdback.IsPositive)
            {
                var releaseOn = award.EndDate.AddDays(_options.HoldbackReleaseOffsetDays);

                instalments.Add(new Instalment(
                    sequence: instalments.Count + 1,
                    fiscalYear: FiscalYear.Containing(releaseOn),
                    scheduledOn: releaseOn,
                    amount: holdback,
                    isHoldback: true));
            }

            var schedule = new PaymentSchedule(award.Id, Renumber(instalments));

            // The whole point of the two-stage allocation is that this cannot be off by a
            // cent. Asserting it here means a future change that breaks the invariant fails
            // at the point of the defect rather than in a payment file three months later.
            if (schedule.Total != award.TotalAmount)
            {
                throw new InvalidOperationException(
                    $"Schedule generation produced {schedule.Total} against an award of " +
                    $"{award.TotalAmount}. This is a defect in the allocation, not in the input.");
            }

            return schedule;
        }

        /// <summary>
        /// Re-plans an award after an amendment, leaving disbursed history untouched.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Payments already made are facts. An amendment changes what happens next; it cannot
        /// change what already left the department, and a generator that regenerates the
        /// whole schedule from scratch silently rewrites history that a financial system has
        /// already recorded.
        /// </para>
        /// <para>
        /// Disbursed instalments are carried forward unchanged. Everything still outstanding
        /// is cancelled and replaced by a fresh schedule for the remaining value over the
        /// remaining period.
        /// </para>
        /// </remarks>
        /// <param name="existing">The schedule in force.</param>
        /// <param name="amended">The award as amended, carrying the new total and end date.</param>
        /// <param name="effectiveFrom">The date the amendment takes effect.</param>
        /// <param name="frequency">
        /// How often funds are released within a year. Falls back to the configured default.
        /// </param>
        /// <exception cref="InvalidOperationException">
        /// The amended total is less than what has already been disbursed, which requires a
        /// recovery process rather than a rescheduling.
        /// </exception>
        public PaymentSchedule Amend(
            PaymentSchedule existing,
            Award amended,
            DateTime effectiveFrom,
            InstalmentFrequency? frequency = null)
        {
            if (existing is null)
            {
                throw new ArgumentNullException(nameof(existing));
            }

            if (amended is null)
            {
                throw new ArgumentNullException(nameof(amended));
            }

            var disbursed = existing.Instalments.Where(i => i.IsDisbursed).ToList();
            var alreadyPaid = Money.Sum(disbursed.Select(i => i.Amount));

            if (alreadyPaid > amended.TotalAmount)
            {
                throw new InvalidOperationException(
                    $"{alreadyPaid} has already been disbursed against an amended award of " +
                    $"{amended.TotalAmount}. Reducing an award below what has been paid requires a " +
                    "recovery, which is a separate process from rescheduling.");
            }

            var remaining = amended.TotalAmount - alreadyPaid;

            var cancelled = existing.Instalments
                .Where(i => !i.IsDisbursed && i.IsLive)
                .Select(i => i.WithStatus(InstalmentStatus.Cancelled))
                .ToList();

            var replanStart = effectiveFrom.Date > amended.StartDate ? effectiveFrom.Date : amended.StartDate;

            var replanned = new List<Instalment>();

            if (remaining.IsPositive && replanStart <= amended.EndDate)
            {
                var holdback = amended.HoldbackAmount;

                // The holdback is only still owed if it has not already gone out. Recomputing
                // it from the amended total and paying it again would double-count.
                if (holdback > remaining)
                {
                    holdback = remaining;
                }

                var scheduled = remaining - holdback;

                if (scheduled.IsPositive)
                {
                    var byFiscalYear = DistributeAcrossFiscalYears(
                        scheduled,
                        replanStart,
                        amended.EndDate,
                        EvenWeights(CountProjectYears(replanStart, amended.EndDate)));

                    replanned.AddRange(BuildInstalments(
                        byFiscalYear, replanStart, amended.EndDate, frequency ?? _options.Frequency));
                }

                if (holdback.IsPositive)
                {
                    var releaseOn = amended.EndDate.AddDays(_options.HoldbackReleaseOffsetDays);

                    replanned.Add(new Instalment(
                        sequence: replanned.Count + 1,
                        fiscalYear: FiscalYear.Containing(releaseOn),
                        scheduledOn: releaseOn,
                        amount: holdback,
                        isHoldback: true));
                }
            }

            var combined = disbursed
                .Concat(cancelled)
                .Concat(replanned)
                .OrderBy(i => i.ScheduledOn)
                .ToList();

            var schedule = new PaymentSchedule(amended.Id, Renumber(combined));

            if (schedule.Total != amended.TotalAmount)
            {
                throw new InvalidOperationException(
                    $"Amendment produced a schedule totalling {schedule.Total} against an amended " +
                    $"award of {amended.TotalAmount}.");
            }

            return schedule;
        }

        /// <summary>
        /// Splits an amount across project years, then across the fiscal years each project
        /// year straddles.
        /// </summary>
        private static IReadOnlyList<(FiscalYear FiscalYear, Money Amount)> DistributeAcrossFiscalYears(
            Money amount, DateTime start, DateTime end, IReadOnlyList<decimal> annualWeights)
        {
            var accumulated = new Dictionary<FiscalYear, Money>();

            if (!amount.IsPositive)
            {
                return Array.Empty<(FiscalYear, Money)>();
            }

            var projectYearAmounts = amount.Allocate(annualWeights);

            for (var year = 0; year < annualWeights.Count; year++)
            {
                var yearStart = start.AddYears(year);

                if (yearStart > end)
                {
                    break;
                }

                var yearEnd = start.AddYears(year + 1).AddDays(-1);
                if (yearEnd > end)
                {
                    yearEnd = end;
                }

                var yearAmount = projectYearAmounts[year];

                if (!yearAmount.IsPositive)
                {
                    continue;
                }

                var fiscalYears = FiscalYear.Spanning(yearStart, yearEnd);

                // Pro-rate by days rather than by whole months. A project year running
                // 1 September to 31 August splits 212/153 across two fiscal years, not 7/5 —
                // and the difference on a six-figure award is thousands of dollars charged to
                // the wrong appropriation.
                var dayWeights = fiscalYears
                    .Select(fy => (decimal)fy.OverlappingDays(yearStart, yearEnd))
                    .ToList();

                var split = yearAmount.Allocate(dayWeights);

                for (var i = 0; i < fiscalYears.Count; i++)
                {
                    accumulated.TryGetValue(fiscalYears[i], out var running);
                    accumulated[fiscalYears[i]] = running + split[i];
                }
            }

            return accumulated
                .Where(pair => pair.Value.IsPositive)
                .OrderBy(pair => pair.Key)
                .Select(pair => (pair.Key, pair.Value))
                .ToList();
        }

        /// <summary>Turns per-fiscal-year totals into dated instalments.</summary>
        private static List<Instalment> BuildInstalments(
            IReadOnlyList<(FiscalYear FiscalYear, Money Amount)> byFiscalYear,
            DateTime awardStart,
            DateTime awardEnd,
            InstalmentFrequency frequency)
        {
            var instalments = new List<Instalment>();
            var sequence = 1;

            foreach (var (fiscalYear, amount) in byFiscalYear)
            {
                var coveredStart = fiscalYear.Start > awardStart ? fiscalYear.Start : awardStart;
                var coveredEnd = fiscalYear.End < awardEnd ? fiscalYear.End : awardEnd;

                if (coveredEnd < coveredStart)
                {
                    continue;
                }

                var coveredDays = (int)(coveredEnd - coveredStart).TotalDays + 1;
                var count = EffectiveInstalmentCount(frequency, coveredDays, fiscalYear.DayCount);
                var amounts = amount.Allocate(EvenWeights(count));
                var segmentDays = Math.Max(1, coveredDays / count);

                for (var i = 0; i < count; i++)
                {
                    var due = coveredStart.AddDays(i * segmentDays);

                    if (due > coveredEnd)
                    {
                        due = coveredEnd;
                    }

                    instalments.Add(new Instalment(sequence++, fiscalYear, due, amounts[i]));
                }
            }

            return instalments;
        }

        /// <summary>
        /// How many instalments a fiscal year gets, scaled down when the award only covers
        /// part of it.
        /// </summary>
        /// <remarks>
        /// A quarterly award that starts in February should not receive four payments in the
        /// seven weeks before the fiscal year ends.
        /// </remarks>
        private static int EffectiveInstalmentCount(
            InstalmentFrequency frequency, int coveredDays, int fiscalYearDays)
        {
            var perYear = (int)frequency;

            if (perYear <= 1 || coveredDays >= fiscalYearDays)
            {
                return Math.Max(1, perYear);
            }

            var scaled = (int)Math.Round(
                perYear * (double)coveredDays / fiscalYearDays, MidpointRounding.AwayFromZero);

            return Math.Max(1, Math.Min(perYear, scaled));
        }

        private static IReadOnlyList<decimal> NormaliseWeights(Award award)
        {
            var required = award.ProjectYearCount;
            var supplied = award.AnnualWeights;

            if (supplied.Count == required)
            {
                return supplied;
            }

            if (supplied.Count > required)
            {
                // More weights than years: the surplus belongs to the final year, because the
                // award period is authoritative and the budget was trimmed to fit it.
                var trimmed = supplied.Take(required).ToList();
                trimmed[required - 1] += supplied.Skip(required).Sum();
                return trimmed;
            }

            // Fewer weights than years: extend with the average so the extra years are funded
            // at a typical rate rather than at zero.
            var average = supplied.Count > 0 ? supplied.Average() : 1m;
            var extended = supplied.ToList();

            while (extended.Count < required)
            {
                extended.Add(average);
            }

            return extended;
        }

        private static List<decimal> EvenWeights(int count) =>
            Enumerable.Repeat(1m, Math.Max(1, count)).ToList();

        private static int CountProjectYears(DateTime start, DateTime end)
        {
            var years = 0;
            var cursor = start;

            while (cursor <= end)
            {
                years++;
                cursor = start.AddYears(years);
            }

            return Math.Max(1, years);
        }

        private static List<Instalment> Renumber(IEnumerable<Instalment> instalments) =>
            instalments
                .OrderBy(i => i.ScheduledOn)
                .Select((instalment, index) => instalment.WithSequence(index + 1))
                .ToList();
    }

    /// <summary>Settings that govern how schedules are built.</summary>
    public sealed class PaymentScheduleOptions
    {
        /// <summary>Creates options.</summary>
        /// <param name="frequency">How often funds are released within a year.</param>
        /// <param name="holdbackReleaseOffsetDays">
        /// How long after the award ends the holdback is released, allowing time for final
        /// reporting to be received and accepted.
        /// </param>
        public PaymentScheduleOptions(
            InstalmentFrequency frequency = InstalmentFrequency.Annual,
            int holdbackReleaseOffsetDays = 90)
        {
            if (holdbackReleaseOffsetDays < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(holdbackReleaseOffsetDays), holdbackReleaseOffsetDays,
                    "The holdback cannot be released before the award ends.");
            }

            Frequency = frequency;
            HoldbackReleaseOffsetDays = holdbackReleaseOffsetDays;
        }

        /// <summary>How often funds are released within a year.</summary>
        public InstalmentFrequency Frequency { get; }

        /// <summary>How long after the award ends the holdback is released.</summary>
        public int HoldbackReleaseOffsetDays { get; }

        /// <summary>The standard options.</summary>
        public static PaymentScheduleOptions Default => new PaymentScheduleOptions();
    }
}
