using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Awards;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Fiscal;
using Xunit;

namespace GrantFlow.Domain.Tests.Awards
{
    public class PaymentScheduleGeneratorTests
    {
        private static readonly Guid AwardId = new Guid("00000000-0000-0000-0000-000000000900");

        private static Award Award(
            decimal total = 150_000m,
            DateTime? start = null,
            int years = 3,
            decimal holdback = 0m,
            IEnumerable<decimal>? weights = null)
        {
            var startDate = start ?? new DateTime(2026, 9, 1);

            return new Award(
                AwardId,
                "AWD-001",
                Guid.NewGuid(),
                Guid.NewGuid(),
                Money.FromDollars(total),
                startDate,
                startDate.AddYears(years).AddDays(-1),
                weights,
                holdback);
        }

        // ── The invariant everything else depends on ──────────────────────────────────

        [Theory]
        [MemberData(nameof(AwardScenarios))]
        public void Schedule_always_sums_exactly_to_the_award(
            decimal total, int startYear, int startMonth, int startDay, int years,
            decimal holdback, InstalmentFrequency frequency)
        {
            var award = Award(total, new DateTime(startYear, startMonth, startDay), years, holdback);

            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            // A schedule that sums to $149,999.99 against a $150,000 award is a rejected
            // payment file and a reconciliation ticket. It is also the kind of defect that
            // only appears for particular combinations of amount, duration and start date —
            // which is exactly the kind manual testing does not find.
            Assert.Equal(award.TotalAmount, schedule.Total);
        }

        [Theory]
        [MemberData(nameof(AwardScenarios))]
        public void Fiscal_year_totals_also_sum_exactly_to_the_award(
            decimal total, int startYear, int startMonth, int startDay, int years,
            decimal holdback, InstalmentFrequency frequency)
        {
            var award = Award(total, new DateTime(startYear, startMonth, startDay), years, holdback);

            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            Assert.Equal(award.TotalAmount, Money.Sum(schedule.ByFiscalYear().Select(y => y.Amount)));
        }

        [Theory]
        [MemberData(nameof(AwardScenarios))]
        public void No_instalment_is_negative(
            decimal total, int startYear, int startMonth, int startDay, int years,
            decimal holdback, InstalmentFrequency frequency)
        {
            var award = Award(total, new DateTime(startYear, startMonth, startDay), years, holdback);

            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            Assert.All(schedule.Instalments, i => Assert.False(i.Amount.IsNegative));
        }

        [Theory]
        [MemberData(nameof(AwardScenarios))]
        public void Every_instalment_falls_in_the_fiscal_year_it_is_tagged_with(
            decimal total, int startYear, int startMonth, int startDay, int years,
            decimal holdback, InstalmentFrequency frequency)
        {
            var award = Award(total, new DateTime(startYear, startMonth, startDay), years, holdback);

            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            // The fiscal year on the instalment determines which appropriation is charged.
            // If it disagrees with the payment date, the commitment and the cash land in
            // different years.
            Assert.All(schedule.Instalments, i => Assert.True(
                i.FiscalYear.Contains(i.ScheduledOn),
                $"Instalment dated {i.ScheduledOn:yyyy-MM-dd} is tagged {i.FiscalYear}."));
        }

        [Theory]
        [MemberData(nameof(AwardScenarios))]
        public void Scheduled_instalments_fall_inside_the_award_period(
            decimal total, int startYear, int startMonth, int startDay, int years,
            decimal holdback, InstalmentFrequency frequency)
        {
            var award = Award(total, new DateTime(startYear, startMonth, startDay), years, holdback);

            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            foreach (var instalment in schedule.Instalments.Where(i => !i.IsHoldback))
            {
                Assert.InRange(instalment.ScheduledOn, award.StartDate, award.EndDate);
            }
        }

        public static IEnumerable<object[]> AwardScenarios()
        {
            var totals = new[] { 1_000m, 150_000m, 33_333.33m, 999_999.99m, 0.03m };
            var starts = new[]
            {
                (2026, 4, 1),    // aligned to the fiscal year
                (2026, 9, 1),    // the common mid-year start
                (2026, 3, 31),   // the last day of a fiscal year
                (2026, 1, 15),   // inside the final quarter
                (2028, 2, 29)    // a leap day
            };
            var durations = new[] { 1, 2, 3, 5 };
            var holdbacks = new[] { 0m, 10m };
            var frequencies = new[]
            {
                InstalmentFrequency.Annual,
                InstalmentFrequency.SemiAnnual,
                InstalmentFrequency.Quarterly
            };

            foreach (var total in totals)
            {
                foreach (var (year, month, day) in starts)
                {
                    foreach (var duration in durations)
                    {
                        foreach (var holdback in holdbacks)
                        {
                            foreach (var frequency in frequencies)
                            {
                                yield return new object[]
                                {
                                    total, year, month, day, duration, holdback, frequency
                                };
                            }
                        }
                    }
                }
            }
        }

        // ── Fiscal-year behaviour ─────────────────────────────────────────────────────

        [Fact]
        public void A_three_year_award_starting_in_september_commits_against_four_fiscal_years()
        {
            var schedule = new PaymentScheduleGenerator().Generate(Award(start: new DateTime(2026, 9, 1)));

            var years = schedule.ByFiscalYear();

            Assert.Equal(4, years.Count);
            Assert.Equal(new[] { 2026, 2027, 2028, 2029 }, years.Select(y => y.FiscalYear.StartYear));
        }

        [Fact]
        public void A_three_year_award_aligned_to_the_fiscal_year_commits_against_exactly_three()
        {
            var schedule = new PaymentScheduleGenerator().Generate(Award(start: new DateTime(2026, 4, 1)));

            Assert.Equal(3, schedule.ByFiscalYear().Count);
        }

        [Fact]
        public void Partial_fiscal_years_receive_less_than_full_ones()
        {
            var schedule = new PaymentScheduleGenerator().Generate(Award(start: new DateTime(2026, 9, 1)));

            var years = schedule.ByFiscalYear();

            // The first year covers 212 of 365 days and the last covers 153, so both must be
            // smaller than the full years in between. A flat division would make all four
            // equal, quietly overcommitting the first appropriation.
            Assert.True(years[0].Amount < years[1].Amount);
            Assert.True(years[3].Amount < years[2].Amount);
        }

        [Fact]
        public void The_split_is_pro_rated_by_days_not_by_months()
        {
            var award = Award(total: 36_500m, start: new DateTime(2026, 9, 1), years: 1);

            var schedule = new PaymentScheduleGenerator().Generate(award);
            var years = schedule.ByFiscalYear();

            // 212 days in the first fiscal year, 153 in the second, out of 365.
            Assert.Equal(Money.FromDollars(21_200m), years[0].Amount);
            Assert.Equal(Money.FromDollars(15_300m), years[1].Amount);
        }

        // ── The budget's shape ────────────────────────────────────────────────────────

        [Fact]
        public void A_front_loaded_budget_produces_a_front_loaded_schedule()
        {
            var award = Award(
                total: 100_000m,
                start: new DateTime(2026, 4, 1),
                years: 2,
                weights: new[] { 3m, 1m });

            var schedule = new PaymentScheduleGenerator().Generate(award);
            var years = schedule.ByFiscalYear();

            // A project that buys its equipment in year one has to be paid for it in year one.
            Assert.Equal(Money.FromDollars(75_000m), years[0].Amount);
            Assert.Equal(Money.FromDollars(25_000m), years[1].Amount);
        }

        [Fact]
        public void An_even_budget_produces_an_even_schedule_when_aligned_to_the_fiscal_year()
        {
            var award = Award(total: 90_000m, start: new DateTime(2026, 4, 1), years: 3);

            var years = new PaymentScheduleGenerator().Generate(award).ByFiscalYear();

            Assert.All(years, y => Assert.Equal(Money.FromDollars(30_000m), y.Amount));
        }

        // ── Holdback ──────────────────────────────────────────────────────────────────

        [Fact]
        public void Holdback_is_a_separate_instalment_after_the_award_ends()
        {
            var award = Award(total: 100_000m, holdback: 10m);

            var schedule = new PaymentScheduleGenerator().Generate(award);
            var holdbacks = schedule.Instalments.Where(i => i.IsHoldback).ToList();

            Assert.Single(holdbacks);
            Assert.Equal(Money.FromDollars(10_000m), holdbacks[0].Amount);
            Assert.True(holdbacks[0].ScheduledOn > award.EndDate);
        }

        [Fact]
        public void Holdback_is_charged_to_the_fiscal_year_it_is_released_in()
        {
            var award = Award(start: new DateTime(2026, 4, 1), years: 3, holdback: 10m);

            var schedule = new PaymentScheduleGenerator().Generate(award);
            var holdback = schedule.Instalments.Single(i => i.IsHoldback);

            // The holdback is released after the award ends, which usually falls in a later
            // fiscal year than the final scheduled instalment. It has to be committed against
            // the year it is actually paid in.
            Assert.Equal(FiscalYear.Containing(holdback.ScheduledOn), holdback.FiscalYear);
        }

        [Fact]
        public void A_holdback_of_the_whole_award_is_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Award(holdback: 100m));
        }

        // ── Frequency ─────────────────────────────────────────────────────────────────

        [Theory]
        [InlineData(InstalmentFrequency.Annual, 3)]
        [InlineData(InstalmentFrequency.SemiAnnual, 6)]
        [InlineData(InstalmentFrequency.Quarterly, 12)]
        public void Frequency_determines_the_instalment_count_for_an_aligned_award(
            InstalmentFrequency frequency, int expected)
        {
            var award = Award(start: new DateTime(2026, 4, 1), years: 3);

            Assert.Equal(expected, new PaymentScheduleGenerator().Generate(award, frequency).Count);
        }

        [Fact]
        public void A_short_final_period_does_not_receive_a_full_years_worth_of_payments()
        {
            // Quarterly payments across a period that only covers part of a fiscal year must
            // scale down. Four payments in the seven weeks before year end is not a schedule,
            // it is a burst.
            var award = Award(start: new DateTime(2026, 2, 1), years: 1);

            var schedule = new PaymentScheduleGenerator().Generate(award, InstalmentFrequency.Quarterly);
            var firstYear = schedule.Instalments.Where(i => i.FiscalYear.StartYear == 2025).ToList();

            Assert.True(firstYear.Count < 4);
            Assert.NotEmpty(firstYear);
        }

        [Fact]
        public void Instalments_are_numbered_sequentially_in_date_order()
        {
            var schedule = new PaymentScheduleGenerator()
                .Generate(Award(holdback: 5m), InstalmentFrequency.Quarterly);

            Assert.Equal(
                Enumerable.Range(1, schedule.Instalments.Count),
                schedule.Instalments.Select(i => i.Sequence));

            Assert.Equal(
                schedule.Instalments.OrderBy(i => i.ScheduledOn).Select(i => i.Sequence),
                schedule.Instalments.Select(i => i.Sequence));
        }

        // ── Amendment ─────────────────────────────────────────────────────────────────

        [Fact]
        public void An_amendment_leaves_disbursed_instalments_untouched()
        {
            var original = new PaymentScheduleGenerator().Generate(Award(total: 90_000m, years: 3));

            var withPayment = new PaymentSchedule(
                original.AwardId,
                original.Instalments
                    .Select((i, index) => index == 0 ? i.WithStatus(InstalmentStatus.Disbursed) : i));

            var paid = withPayment.Instalments.Single(i => i.IsDisbursed);

            var amended = new PaymentScheduleGenerator().Amend(
                withPayment,
                Award(total: 120_000m, years: 3),
                effectiveFrom: new DateTime(2027, 4, 1));

            // Money that has left the department is a fact. An amendment changes what happens
            // next; it cannot rewrite what a financial system has already recorded.
            var carried = amended.Instalments.Single(i => i.IsDisbursed);

            Assert.Equal(paid.Amount, carried.Amount);
            Assert.Equal(paid.ScheduledOn, carried.ScheduledOn);
        }

        [Fact]
        public void An_amendment_reaches_the_new_total_exactly()
        {
            var original = new PaymentScheduleGenerator().Generate(Award(total: 90_000m, years: 3));

            var withPayment = new PaymentSchedule(
                original.AwardId,
                original.Instalments
                    .Select((i, index) => index == 0 ? i.WithStatus(InstalmentStatus.Disbursed) : i));

            var amended = new PaymentScheduleGenerator().Amend(
                withPayment,
                Award(total: 120_000m, years: 3),
                effectiveFrom: new DateTime(2027, 4, 1));

            Assert.Equal(Money.FromDollars(120_000m), amended.Total);
        }

        [Fact]
        public void An_amendment_cancels_rather_than_deletes_superseded_instalments()
        {
            var original = new PaymentScheduleGenerator().Generate(Award(total: 90_000m, years: 3));

            var amended = new PaymentScheduleGenerator().Amend(
                original, Award(total: 60_000m, years: 3), effectiveFrom: new DateTime(2027, 4, 1));

            // Cancelled rather than removed, so the audit trail still shows what was planned
            // before the amendment and what replaced it.
            Assert.Contains(amended.Instalments, i => i.Status == InstalmentStatus.Cancelled);
        }

        [Fact]
        public void An_amendment_below_what_has_already_been_paid_is_refused()
        {
            var original = new PaymentScheduleGenerator().Generate(Award(total: 90_000m, years: 3));

            var mostlyPaid = new PaymentSchedule(
                original.AwardId,
                original.Instalments.Select(i => i.WithStatus(InstalmentStatus.Disbursed)));

            var exception = Assert.Throws<InvalidOperationException>(() =>
                new PaymentScheduleGenerator().Amend(
                    mostlyPaid, Award(total: 10_000m, years: 3), effectiveFrom: new DateTime(2027, 4, 1)));

            // Recovering money already paid is a different process with different authorities.
            // Silently producing a negative instalment would hide that.
            Assert.Contains("recovery", exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Disbursed_and_outstanding_totals_reconcile()
        {
            var original = new PaymentScheduleGenerator().Generate(Award(total: 90_000m, years: 3));

            var partlyPaid = new PaymentSchedule(
                original.AwardId,
                original.Instalments
                    .Select((i, index) => index == 0 ? i.WithStatus(InstalmentStatus.Disbursed) : i));

            Assert.Equal(partlyPaid.Total, partlyPaid.Disbursed + partlyPaid.Outstanding);
        }

        // ── Guards ────────────────────────────────────────────────────────────────────

        [Fact]
        public void An_award_ending_before_it_starts_is_refused()
        {
            Assert.Throws<ArgumentException>(() => new Award(
                AwardId, "AWD-002", Guid.NewGuid(), Guid.NewGuid(),
                Money.FromDollars(1000m), new DateTime(2027, 1, 1), new DateTime(2026, 1, 1)));
        }

        [Fact]
        public void An_award_of_nothing_is_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Award(
                AwardId, "AWD-003", Guid.NewGuid(), Guid.NewGuid(),
                Money.Zero, new DateTime(2026, 4, 1), new DateTime(2027, 3, 31)));
        }

        [Fact]
        public void A_single_day_award_produces_one_instalment()
        {
            var award = new Award(
                AwardId, "AWD-004", Guid.NewGuid(), Guid.NewGuid(),
                Money.FromDollars(500m), new DateTime(2026, 6, 15), new DateTime(2026, 6, 15));

            var schedule = new PaymentScheduleGenerator().Generate(award);

            Assert.Equal(Money.FromDollars(500m), schedule.Total);
            Assert.Single(schedule.Instalments);
        }

        [Fact]
        public void DueBy_returns_only_unpaid_instalments_on_or_before_the_date()
        {
            var schedule = new PaymentScheduleGenerator()
                .Generate(Award(start: new DateTime(2026, 4, 1), years: 3));

            var due = schedule.DueBy(new DateTime(2027, 4, 1));

            Assert.Equal(2, due.Count);
            Assert.All(due, i => Assert.True(i.ScheduledOn <= new DateTime(2027, 4, 1)));
        }
    }
}
