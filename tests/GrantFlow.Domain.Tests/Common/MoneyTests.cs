using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using Xunit;

namespace GrantFlow.Domain.Tests.Common
{
    public class MoneyTests
    {
        [Theory]
        [InlineData(1.005, 1.01)]
        [InlineData(1.004, 1.00)]
        [InlineData(2.675, 2.68)]
        [InlineData(-1.005, -1.01)]
        [InlineData(0.125, 0.13)]
        [InlineData(0.115, 0.12)]
        public void Rounds_half_away_from_zero_on_construction(decimal input, decimal expected)
        {
            // Banker's rounding is the .NET default and is wrong for money: it rounds 0.125
            // and 0.135 in opposite directions, which is defensible statistically and
            // indefensible when a grant holder asks why two identical lines differ by a cent.
            Assert.Equal(expected, Money.FromDollars(input).Amount);
        }

        [Fact]
        public void Cents_conversion_round_trips()
        {
            for (long cents = -1000; cents <= 1000; cents++)
            {
                Assert.Equal(cents, Money.FromCents(cents).Cents);
            }
        }

        [Theory]
        [MemberData(nameof(AllocationScenarios))]
        public void Allocation_always_sums_exactly_to_the_original(decimal amount, decimal[] weights)
        {
            var money = Money.FromDollars(amount);

            var parts = money.Allocate(weights);

            Assert.Equal(money, Money.Sum(parts));
        }

        [Theory]
        [MemberData(nameof(AllocationScenarios))]
        public void Allocation_never_produces_a_negative_part(decimal amount, decimal[] weights)
        {
            var parts = Money.FromDollars(amount).Allocate(weights);

            Assert.All(parts, part => Assert.False(part.IsNegative));
        }

        [Theory]
        [MemberData(nameof(AllocationScenarios))]
        public void Allocation_is_deterministic(decimal amount, decimal[] weights)
        {
            var money = Money.FromDollars(amount);

            // Reproducibility is an audit requirement, not a nicety. The same award split the
            // same way must produce the same schedule every time it is recomputed.
            Assert.Equal(money.Allocate(weights), money.Allocate(weights));
        }

        public static IEnumerable<object[]> AllocationScenarios()
        {
            var amounts = new[] { 0.01m, 0.05m, 1m, 10m, 100m, 100.01m, 999.99m, 150_000m, 1_000_000m, 33_333.33m };
            var weightSets = new[]
            {
                new[] { 1m },
                new[] { 1m, 1m },
                new[] { 1m, 1m, 1m },
                new[] { 1m, 1m, 1m, 1m, 1m, 1m, 1m },
                new[] { 2m, 1m },
                new[] { 1m, 2m, 3m },
                new[] { 0m, 1m, 1m },
                new[] { 212m, 153m },
                new[] { 0.5m, 0.25m, 0.25m }
            };

            foreach (var amount in amounts)
            {
                foreach (var weights in weightSets)
                {
                    yield return new object[] { amount, weights };
                }
            }
        }

        [Fact]
        public void Allocation_distributes_leftover_cents_to_the_largest_remainders()
        {
            // One cent split three ways: exactly one part can receive it, and the largest
            // remainder wins. All three remainders are equal here, so position decides —
            // deterministically, which is the property that matters.
            var parts = Money.FromCents(1).Allocate(new[] { 1m, 1m, 1m });

            Assert.Equal(Money.FromCents(1), Money.Sum(parts));
            Assert.Equal(1, parts.Count(p => p.Cents == 1));
            Assert.Equal(2, parts.Count(p => p.IsZero));
        }

        [Fact]
        public void Allocation_respects_weight_proportions()
        {
            var parts = Money.FromDollars(100m).Allocate(new[] { 3m, 1m });

            Assert.Equal(Money.FromDollars(75m), parts[0]);
            Assert.Equal(Money.FromDollars(25m), parts[1]);
        }

        [Fact]
        public void Allocation_gives_nothing_to_a_zero_weight()
        {
            var parts = Money.FromDollars(90m).Allocate(new[] { 0m, 1m, 2m });

            Assert.True(parts[0].IsZero);
            Assert.Equal(Money.FromDollars(30m), parts[1]);
            Assert.Equal(Money.FromDollars(60m), parts[2]);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(7)]
        [InlineData(12)]
        [InlineData(60)]
        public void Split_produces_the_requested_number_of_parts_summing_exactly(int parts)
        {
            var money = Money.FromDollars(100m);

            var split = money.Split(parts);

            Assert.Equal(parts, split.Count);
            Assert.Equal(money, Money.Sum(split));
        }

        [Fact]
        public void Split_parts_differ_by_at_most_one_cent()
        {
            var split = Money.FromDollars(100m).Split(7);

            Assert.True(split.Max(m => m.Cents) - split.Min(m => m.Cents) <= 1);
        }

        [Fact]
        public void Allocation_rejects_a_negative_amount()
        {
            var negative = Money.FromDollars(-10m);

            Assert.Throws<InvalidOperationException>(() => negative.Allocate(new[] { 1m, 1m }));
        }

        [Fact]
        public void Allocation_rejects_weights_that_sum_to_zero()
        {
            Assert.Throws<ArgumentException>(() => Money.FromDollars(10m).Allocate(new[] { 0m, 0m }));
        }

        [Fact]
        public void Allocation_rejects_an_empty_weight_set()
        {
            Assert.Throws<ArgumentException>(() => Money.FromDollars(10m).Allocate(Array.Empty<decimal>()));
        }

        [Fact]
        public void Allocation_rejects_a_negative_weight()
        {
            Assert.Throws<ArgumentException>(() => Money.FromDollars(10m).Allocate(new[] { 1m, -1m }));
        }

        [Theory]
        [InlineData(10, 20, 30)]
        [InlineData(0.01, 0.02, 0.03)]
        [InlineData(-5, 5, 0)]
        public void Addition_and_subtraction_behave(decimal left, decimal right, decimal sum)
        {
            var a = Money.FromDollars(left);
            var b = Money.FromDollars(right);

            Assert.Equal(Money.FromDollars(sum), a + b);
            Assert.Equal(a, Money.FromDollars(sum) - b);
        }

        [Fact]
        public void Comparison_operators_order_amounts()
        {
            var small = Money.FromDollars(1m);
            var large = Money.FromDollars(2m);

            Assert.True(small < large);
            Assert.True(large > small);
            Assert.True(small <= Money.FromDollars(1m));
            Assert.True(small >= Money.FromDollars(1m));
            Assert.True(small != large);
            Assert.True(small == Money.FromDollars(1m));
        }

        [Theory]
        [InlineData(100, 10, 10)]
        [InlineData(100, 0, 0)]
        [InlineData(150_000, 5, 7_500)]
        [InlineData(33_333.33, 15, 5_000)]
        public void Percentage_computes_and_rounds(decimal amount, decimal percent, decimal expected)
        {
            Assert.Equal(Money.FromDollars(expected), Money.FromDollars(amount).Percentage(percent));
        }

        [Fact]
        public void Division_by_zero_is_refused()
        {
            Assert.Throws<DivideByZeroException>(() => Money.FromDollars(10m) / 0m);
        }

        [Fact]
        public void NonNegative_rejects_a_negative_value()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Money.NonNegative(-0.01m));
        }

        [Fact]
        public void Sum_of_an_empty_sequence_is_zero()
        {
            Assert.Equal(Money.Zero, Money.Sum(Array.Empty<Money>()));
        }

        [Fact]
        public void French_formatting_puts_the_sign_after_the_amount()
        {
            var formatted = Money.FromDollars(1234.56m).ToString(Language.French);

            // A currency symbol in the wrong place is the most visible bilingual defect on a
            // financial screen, and it is invisible to a reviewer reading only English.
            Assert.EndsWith("$", formatted, StringComparison.Ordinal);
            Assert.Contains(",", formatted, StringComparison.Ordinal);
        }

        [Fact]
        public void English_formatting_puts_the_sign_before_the_amount()
        {
            var formatted = Money.FromDollars(1234.56m).ToString(Language.English);

            Assert.StartsWith("$", formatted, StringComparison.Ordinal);
            Assert.Contains(".", formatted, StringComparison.Ordinal);
        }

        [Fact]
        public void Max_and_min_select_correctly()
        {
            var small = Money.FromDollars(5m);
            var large = Money.FromDollars(50m);

            Assert.Equal(large, Money.Max(small, large));
            Assert.Equal(small, Money.Min(small, large));
        }
    }
}
