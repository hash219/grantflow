using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace GrantFlow.Domain.Common
{
    /// <summary>
    /// A Canadian dollar amount, held to the cent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Using <see cref="decimal"/> directly for money invites two recurring defects: values
    /// carrying more precision than a dollar amount can have, and split calculations whose
    /// parts do not sum back to the whole. Both surface as finance reconciliation tickets
    /// rather than as failing tests, which makes them expensive to find.
    /// </para>
    /// <para>
    /// This type rounds on construction and provides <see cref="Allocate"/>, which
    /// guarantees the parts sum exactly to the original amount.
    /// </para>
    /// </remarks>
    public readonly struct Money : IEquatable<Money>, IComparable<Money>, IFormattable
    {
        /// <summary>ISO 4217 code for the only currency this solution handles.</summary>
        public const string CurrencyCode = "CAD";

        private Money(decimal amount)
        {
            Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        }

        /// <summary>The amount, rounded to two decimal places.</summary>
        public decimal Amount { get; }

        /// <summary>Zero dollars.</summary>
        public static Money Zero => new Money(0m);

        /// <summary>True when the amount is exactly zero.</summary>
        public bool IsZero => Amount == 0m;

        /// <summary>True when the amount is greater than zero.</summary>
        public bool IsPositive => Amount > 0m;

        /// <summary>True when the amount is less than zero.</summary>
        public bool IsNegative => Amount < 0m;

        /// <summary>The amount expressed in whole cents.</summary>
        public long Cents => ToCents(Amount);

        /// <summary>Creates an amount from dollars, rounding half away from zero.</summary>
        public static Money FromDollars(decimal dollars) => new Money(dollars);

        /// <summary>Creates an amount from whole cents.</summary>
        public static Money FromCents(long cents) => new Money(cents / 100m);

        /// <summary>
        /// Creates an amount that must not be negative — budget lines, award values,
        /// instalments.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
        public static Money NonNegative(decimal dollars, string parameterName = "dollars")
        {
            if (dollars < 0m)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName, dollars, "Amount must not be negative.");
            }

            return new Money(dollars);
        }

        /// <summary>
        /// Splits this amount across the supplied weights so that the parts sum exactly to
        /// the whole, with no cent lost or invented.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Uses the largest-remainder method: each share is floored to the cent, then the
        /// leftover cents are handed out one at a time to the shares with the largest
        /// fractional remainder, ties broken by position so the result is deterministic
        /// and therefore reproducible in an audit.
        /// </para>
        /// <para>
        /// The naive alternative — rounding each share independently — can be out by
        /// several cents on a schedule with many instalments. On a payment file, that is a
        /// rejected batch.
        /// </para>
        /// </remarks>
        /// <param name="weights">Relative, non-negative weights. At least one is required.</param>
        /// <exception cref="InvalidOperationException">The amount is negative.</exception>
        /// <exception cref="ArgumentException">The weights are empty, negative, or sum to zero.</exception>
        public IReadOnlyList<Money> Allocate(IReadOnlyList<decimal> weights)
        {
            if (IsNegative)
            {
                throw new InvalidOperationException(
                    "Allocate is defined for non-negative amounts only.");
            }

            if (weights is null)
            {
                throw new ArgumentNullException(nameof(weights));
            }

            if (weights.Count == 0)
            {
                throw new ArgumentException("At least one weight is required.", nameof(weights));
            }

            decimal totalWeight = 0m;
            for (var i = 0; i < weights.Count; i++)
            {
                if (weights[i] < 0m)
                {
                    throw new ArgumentException("Weights must not be negative.", nameof(weights));
                }

                totalWeight += weights[i];
            }

            if (totalWeight <= 0m)
            {
                throw new ArgumentException(
                    "Weights must sum to a value greater than zero.", nameof(weights));
            }

            var totalCents = Cents;
            var shares = new long[weights.Count];
            var remainders = new decimal[weights.Count];
            long distributed = 0;

            for (var i = 0; i < weights.Count; i++)
            {
                var exact = totalCents * weights[i] / totalWeight;
                var floor = decimal.Floor(exact);
                shares[i] = (long)floor;
                remainders[i] = exact - floor;
                distributed += shares[i];
            }

            var leftover = totalCents - distributed;
            var priority = Enumerable.Range(0, weights.Count)
                .OrderByDescending(i => remainders[i])
                .ThenBy(i => i)
                .ToArray();

            for (var i = 0; leftover > 0; i++, leftover--)
            {
                shares[priority[i % priority.Length]]++;
            }

            var result = new Money[weights.Count];
            for (var i = 0; i < weights.Count; i++)
            {
                result[i] = FromCents(shares[i]);
            }

            return result;
        }

        /// <summary>Splits this amount into <paramref name="parts"/> equal shares, exactly.</summary>
        public IReadOnlyList<Money> Split(int parts)
        {
            if (parts <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(parts), parts, "Must split into at least one part.");
            }

            var weights = new decimal[parts];
            for (var i = 0; i < parts; i++)
            {
                weights[i] = 1m;
            }

            return Allocate(weights);
        }

        /// <summary>Returns this amount multiplied by a percentage expressed as 0–100.</summary>
        public Money Percentage(decimal percent) => new Money(Amount * percent / 100m);

        /// <summary>Returns the sum of a sequence of amounts.</summary>
        public static Money Sum(IEnumerable<Money> amounts)
        {
            if (amounts is null)
            {
                throw new ArgumentNullException(nameof(amounts));
            }

            decimal total = 0m;
            foreach (var amount in amounts)
            {
                total += amount.Amount;
            }

            return new Money(total);
        }

        /// <summary>Returns the larger of two amounts.</summary>
        public static Money Max(Money left, Money right) => left.Amount >= right.Amount ? left : right;

        /// <summary>Returns the smaller of two amounts.</summary>
        public static Money Min(Money left, Money right) => left.Amount <= right.Amount ? left : right;

        private static long ToCents(decimal amount) =>
            (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

        /// <summary>Adds two amounts.</summary>
        public static Money operator +(Money left, Money right) => new Money(left.Amount + right.Amount);

        /// <summary>Subtracts one amount from another.</summary>
        public static Money operator -(Money left, Money right) => new Money(left.Amount - right.Amount);

        /// <summary>Negates an amount.</summary>
        public static Money operator -(Money value) => new Money(-value.Amount);

        /// <summary>Multiplies an amount by a scalar.</summary>
        public static Money operator *(Money left, decimal factor) => new Money(left.Amount * factor);

        /// <summary>Multiplies an amount by a scalar.</summary>
        public static Money operator *(decimal factor, Money right) => new Money(right.Amount * factor);

        /// <summary>Divides an amount by a scalar.</summary>
        public static Money operator /(Money left, decimal divisor)
        {
            if (divisor == 0m)
            {
                throw new DivideByZeroException("Cannot divide a monetary amount by zero.");
            }

            return new Money(left.Amount / divisor);
        }

        /// <summary>Equality.</summary>
        public static bool operator ==(Money left, Money right) => left.Amount == right.Amount;

        /// <summary>Inequality.</summary>
        public static bool operator !=(Money left, Money right) => left.Amount != right.Amount;

        /// <summary>Greater than.</summary>
        public static bool operator >(Money left, Money right) => left.Amount > right.Amount;

        /// <summary>Less than.</summary>
        public static bool operator <(Money left, Money right) => left.Amount < right.Amount;

        /// <summary>Greater than or equal.</summary>
        public static bool operator >=(Money left, Money right) => left.Amount >= right.Amount;

        /// <summary>Less than or equal.</summary>
        public static bool operator <=(Money left, Money right) => left.Amount <= right.Amount;

        /// <inheritdoc />
        public bool Equals(Money other) => Amount == other.Amount;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is Money other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => Amount.GetHashCode();

        /// <inheritdoc />
        public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

        /// <summary>
        /// Formats the amount for display in the requested official language.
        /// </summary>
        /// <remarks>
        /// French Canadian convention places the dollar sign after the amount and uses a
        /// comma as the decimal separator: <c>1 234,56 $</c>. Getting this wrong is one of
        /// the most visible bilingual defects in a financial screen, and it is invisible to
        /// an English-only reviewer.
        /// </remarks>
        public string ToString(Language language) =>
            Amount.ToString("C", CultureInfo.GetCultureInfo(LanguageCodes.ToCultureName(language)));

        /// <inheritdoc />
        public string ToString(string? format, IFormatProvider? formatProvider) =>
            Amount.ToString(format ?? "C", formatProvider ?? CultureInfo.GetCultureInfo("en-CA"));

        /// <inheritdoc />
        public override string ToString() => ToString(Language.English);
    }
}
