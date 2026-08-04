using System;
using System.Collections.Generic;
using System.Globalization;

namespace GrantFlow.Domain.Fiscal
{
    /// <summary>
    /// A Government of Canada fiscal year: 1 April through 31 March.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Nearly every date question in grants administration is really a fiscal year
    /// question — which appropriation an instalment lands against, which year a commitment
    /// is reported in, whether a carry-forward is required. Encoding the boundary once, in
    /// a type, removes an entire family of off-by-one defects that otherwise appear
    /// individually in every calculation that touches a calendar.
    /// </para>
    /// <para>
    /// The failure this prevents in practice: a payment dated 15 March being reported
    /// against the following fiscal year because someone used the calendar year.
    /// </para>
    /// </remarks>
    public readonly struct FiscalYear : IEquatable<FiscalYear>, IComparable<FiscalYear>
    {
        /// <summary>The month a fiscal year begins.</summary>
        public const int StartMonth = 4;

        /// <summary>The day of <see cref="StartMonth"/> a fiscal year begins.</summary>
        public const int StartDay = 1;

        /// <summary>Creates a fiscal year from the calendar year in which it begins.</summary>
        /// <param name="startYear">Calendar year of 1 April. Fiscal year 2026-27 has a start year of 2026.</param>
        public FiscalYear(int startYear)
        {
            if (startYear < 1867 || startYear > 9998)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(startYear), startYear, "Start year is outside the supported range.");
            }

            StartYear = startYear;
        }

        /// <summary>The calendar year in which this fiscal year begins.</summary>
        public int StartYear { get; }

        /// <summary>The calendar year in which this fiscal year ends.</summary>
        public int EndYear => StartYear + 1;

        /// <summary>1 April of <see cref="StartYear"/>.</summary>
        public DateTime Start => new DateTime(StartYear, StartMonth, StartDay);

        /// <summary>31 March of <see cref="EndYear"/>.</summary>
        public DateTime End => new DateTime(EndYear, 3, 31);

        /// <summary>Number of days in this fiscal year, accounting for leap years.</summary>
        public int DayCount => (int)(End - Start).TotalDays + 1;

        /// <summary>The next fiscal year.</summary>
        public FiscalYear Next => new FiscalYear(StartYear + 1);

        /// <summary>The previous fiscal year.</summary>
        public FiscalYear Previous => new FiscalYear(StartYear - 1);

        /// <summary>The short label, for example <c>2026-27</c>.</summary>
        public string Label =>
            string.Format(CultureInfo.InvariantCulture, "{0}-{1:D2}", StartYear, EndYear % 100);

        /// <summary>The fiscal year containing the supplied date.</summary>
        public static FiscalYear Containing(DateTime date) =>
            new FiscalYear(date.Month >= StartMonth ? date.Year : date.Year - 1);

        /// <summary>True when the supplied date falls within this fiscal year.</summary>
        public bool Contains(DateTime date) => date.Date >= Start && date.Date <= End;

        /// <summary>
        /// The number of days of this fiscal year covered by the supplied period.
        /// </summary>
        /// <remarks>
        /// This is the basis for pro-rating an award across the fiscal years it spans. Both
        /// bounds are inclusive, matching how a grant period is expressed in an award
        /// letter: a grant running 1 April to 31 March covers the whole year, not one day
        /// short of it.
        /// </remarks>
        public int OverlappingDays(DateTime periodStart, DateTime periodEnd)
        {
            if (periodEnd.Date < periodStart.Date)
            {
                throw new ArgumentException(
                    "The period end must not precede the period start.", nameof(periodEnd));
            }

            var overlapStart = periodStart.Date > Start ? periodStart.Date : Start;
            var overlapEnd = periodEnd.Date < End ? periodEnd.Date : End;

            if (overlapEnd < overlapStart)
            {
                return 0;
            }

            return (int)(overlapEnd - overlapStart).TotalDays + 1;
        }

        /// <summary>
        /// Every fiscal year touched by the supplied period, in order.
        /// </summary>
        public static IReadOnlyList<FiscalYear> Spanning(DateTime periodStart, DateTime periodEnd)
        {
            if (periodEnd.Date < periodStart.Date)
            {
                throw new ArgumentException(
                    "The period end must not precede the period start.", nameof(periodEnd));
            }

            var first = Containing(periodStart);
            var last = Containing(periodEnd);

            var years = new List<FiscalYear>(last.StartYear - first.StartYear + 1);
            for (var year = first.StartYear; year <= last.StartYear; year++)
            {
                years.Add(new FiscalYear(year));
            }

            return years;
        }

        /// <summary>Returns the bilingual label, for example <c>FY 2026-27 / EF 2026-27</c>.</summary>
        public string ToDisplayString(Common.Language language) =>
            language == Common.Language.French ? $"EF {Label}" : $"FY {Label}";

        /// <summary>Equality.</summary>
        public static bool operator ==(FiscalYear left, FiscalYear right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(FiscalYear left, FiscalYear right) => !left.Equals(right);

        /// <summary>Earlier than.</summary>
        public static bool operator <(FiscalYear left, FiscalYear right) => left.StartYear < right.StartYear;

        /// <summary>Later than.</summary>
        public static bool operator >(FiscalYear left, FiscalYear right) => left.StartYear > right.StartYear;

        /// <summary>Earlier than or equal.</summary>
        public static bool operator <=(FiscalYear left, FiscalYear right) => left.StartYear <= right.StartYear;

        /// <summary>Later than or equal.</summary>
        public static bool operator >=(FiscalYear left, FiscalYear right) => left.StartYear >= right.StartYear;

        /// <inheritdoc />
        public bool Equals(FiscalYear other) => StartYear == other.StartYear;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is FiscalYear other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => StartYear;

        /// <inheritdoc />
        public int CompareTo(FiscalYear other) => StartYear.CompareTo(other.StartYear);

        /// <inheritdoc />
        public override string ToString() => Label;
    }
}
