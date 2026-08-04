using System;
using System.Linq;
using GrantFlow.Domain.Fiscal;
using Xunit;

namespace GrantFlow.Domain.Tests.Fiscal
{
    public class FiscalYearTests
    {
        [Theory]
        [InlineData(2026, 4, 1, 2026)]
        [InlineData(2026, 3, 31, 2025)]
        [InlineData(2026, 12, 31, 2026)]
        [InlineData(2027, 1, 1, 2026)]
        [InlineData(2026, 3, 30, 2025)]
        [InlineData(2026, 4, 2, 2026)]
        public void Containing_places_a_date_in_the_right_fiscal_year(int year, int month, int day, int expected)
        {
            // The 31 March / 1 April boundary is where calendar-year logic silently reports a
            // payment against the wrong appropriation.
            Assert.Equal(expected, FiscalYear.Containing(new DateTime(year, month, day)).StartYear);
        }

        [Fact]
        public void A_fiscal_year_runs_from_first_april_to_thirty_first_march()
        {
            var fy = new FiscalYear(2026);

            Assert.Equal(new DateTime(2026, 4, 1), fy.Start);
            Assert.Equal(new DateTime(2027, 3, 31), fy.End);
        }

        [Theory]
        [InlineData(2026, "2026-27")]
        [InlineData(2029, "2029-30")]
        [InlineData(2099, "2099-00")]
        [InlineData(1999, "1999-00")]
        public void Label_uses_the_conventional_two_digit_form(int startYear, string expected)
        {
            Assert.Equal(expected, new FiscalYear(startYear).Label);
        }

        [Theory]
        [InlineData(2026, 365)]
        [InlineData(2027, 366)]
        [InlineData(2023, 366)]
        public void Day_count_accounts_for_the_leap_day(int startYear, int expected)
        {
            // A fiscal year contains 29 February when the year it *ends* in is a leap year,
            // which is the opposite of the intuition people bring to it.
            Assert.Equal(expected, new FiscalYear(startYear).DayCount);
        }

        [Fact]
        public void Contains_is_inclusive_of_both_bounds()
        {
            var fy = new FiscalYear(2026);

            Assert.True(fy.Contains(new DateTime(2026, 4, 1)));
            Assert.True(fy.Contains(new DateTime(2027, 3, 31)));
            Assert.False(fy.Contains(new DateTime(2026, 3, 31)));
            Assert.False(fy.Contains(new DateTime(2027, 4, 1)));
        }

        [Fact]
        public void Overlapping_days_counts_a_full_year()
        {
            var fy = new FiscalYear(2026);

            Assert.Equal(365, fy.OverlappingDays(new DateTime(2026, 4, 1), new DateTime(2027, 3, 31)));
        }

        [Fact]
        public void Overlapping_days_counts_a_partial_year_inclusively()
        {
            var fy = new FiscalYear(2026);

            // 1 September to 31 March is 212 days inclusive. A grant period stated in an
            // award letter includes both endpoints.
            Assert.Equal(212, fy.OverlappingDays(new DateTime(2026, 9, 1), new DateTime(2027, 3, 31)));
        }

        [Fact]
        public void Overlapping_days_is_zero_when_the_period_falls_outside()
        {
            var fy = new FiscalYear(2026);

            Assert.Equal(0, fy.OverlappingDays(new DateTime(2028, 1, 1), new DateTime(2028, 6, 1)));
            Assert.Equal(0, fy.OverlappingDays(new DateTime(2024, 1, 1), new DateTime(2024, 6, 1)));
        }

        [Fact]
        public void Overlapping_days_clips_a_period_that_extends_past_both_ends()
        {
            var fy = new FiscalYear(2026);

            Assert.Equal(
                fy.DayCount,
                fy.OverlappingDays(new DateTime(2020, 1, 1), new DateTime(2030, 1, 1)));
        }

        [Fact]
        public void Overlapping_days_of_a_single_day_period_is_one()
        {
            var fy = new FiscalYear(2026);

            Assert.Equal(1, fy.OverlappingDays(new DateTime(2026, 7, 15), new DateTime(2026, 7, 15)));
        }

        [Fact]
        public void A_three_year_award_starting_in_september_spans_four_fiscal_years()
        {
            // The headline case: a project the applicant thinks of as three years commits
            // against four appropriations.
            var spanned = FiscalYear.Spanning(new DateTime(2026, 9, 1), new DateTime(2029, 8, 31));

            Assert.Equal(4, spanned.Count);
            Assert.Equal(new[] { 2026, 2027, 2028, 2029 }, spanned.Select(fy => fy.StartYear));
        }

        [Fact]
        public void A_three_year_award_starting_on_first_april_spans_exactly_three()
        {
            var spanned = FiscalYear.Spanning(new DateTime(2026, 4, 1), new DateTime(2029, 3, 31));

            Assert.Equal(3, spanned.Count);
        }

        [Fact]
        public void The_days_of_a_period_are_fully_accounted_for_across_the_years_it_spans()
        {
            var start = new DateTime(2026, 9, 1);
            var end = new DateTime(2029, 8, 31);

            var counted = FiscalYear.Spanning(start, end).Sum(fy => fy.OverlappingDays(start, end));

            Assert.Equal((int)(end - start).TotalDays + 1, counted);
        }

        [Fact]
        public void Spanning_rejects_an_inverted_period()
        {
            Assert.Throws<ArgumentException>(() =>
                FiscalYear.Spanning(new DateTime(2027, 1, 1), new DateTime(2026, 1, 1)));
        }

        [Fact]
        public void Ordering_and_equality_follow_the_start_year()
        {
            var earlier = new FiscalYear(2025);
            var later = new FiscalYear(2026);

            Assert.True(earlier < later);
            Assert.True(later > earlier);
            Assert.True(earlier <= new FiscalYear(2025));
            Assert.True(earlier != later);
            Assert.Equal(later, earlier.Next);
            Assert.Equal(earlier, later.Previous);
        }

        [Fact]
        public void Consecutive_fiscal_years_do_not_overlap_or_leave_a_gap()
        {
            var first = new FiscalYear(2026);

            Assert.Equal(first.End.AddDays(1), first.Next.Start);
        }

        [Theory]
        [InlineData(1866)]
        [InlineData(9999)]
        public void Implausible_years_are_refused(int startYear)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FiscalYear(startYear));
        }
    }
}
