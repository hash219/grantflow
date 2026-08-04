using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Fiscal;

namespace GrantFlow.Domain.Applications
{
    /// <summary>
    /// A single requested cost, in one budget category, for one year of the project.
    /// </summary>
    public sealed class BudgetLine
    {
        /// <summary>Creates a budget line.</summary>
        public BudgetLine(BudgetCategory category, int projectYear, Money amount, string? justification = null)
        {
            if (projectYear < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(projectYear), projectYear, "Project years are numbered from one.");
            }

            if (amount.IsNegative)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(amount), amount.Amount, "A budget line must not be negative.");
            }

            Category = category;
            ProjectYear = projectYear;
            Amount = amount;
            Justification = string.IsNullOrWhiteSpace(justification) ? null : justification!.Trim();
        }

        /// <summary>The category this cost falls under.</summary>
        public BudgetCategory Category { get; }

        /// <summary>Which year of the project the cost falls in, numbered from one.</summary>
        public int ProjectYear { get; }

        /// <summary>The amount requested.</summary>
        public Money Amount { get; }

        /// <summary>The applicant's written justification, where one was provided.</summary>
        public string? Justification { get; }

        /// <summary>True when a justification has been supplied.</summary>
        public bool HasJustification => Justification != null;

        /// <inheritdoc />
        public override string ToString() => $"Y{ProjectYear} {Category}: {Amount}";
    }

    /// <summary>
    /// The complete set of costs an application requests.
    /// </summary>
    public sealed class BudgetRequest
    {
        private readonly List<BudgetLine> _lines;

        /// <summary>Creates a budget request.</summary>
        public BudgetRequest(IEnumerable<BudgetLine> lines)
        {
            if (lines is null)
            {
                throw new ArgumentNullException(nameof(lines));
            }

            _lines = lines.Where(l => l != null).ToList();
        }

        /// <summary>An empty budget request.</summary>
        public static BudgetRequest Empty => new BudgetRequest(Array.Empty<BudgetLine>());

        /// <summary>All budget lines.</summary>
        public IReadOnlyList<BudgetLine> Lines => _lines;

        /// <summary>The total requested across all years and categories.</summary>
        public Money Total => Money.Sum(_lines.Select(l => l.Amount));

        /// <summary>The highest project year appearing in the budget.</summary>
        public int YearCount => _lines.Count == 0 ? 0 : _lines.Max(l => l.ProjectYear);

        /// <summary>The total requested for a given project year.</summary>
        public Money TotalForYear(int projectYear) =>
            Money.Sum(_lines.Where(l => l.ProjectYear == projectYear).Select(l => l.Amount));

        /// <summary>The total requested in a given category, across all years.</summary>
        public Money TotalForCategory(BudgetCategory category) =>
            Money.Sum(_lines.Where(l => l.Category == category).Select(l => l.Amount));

        /// <summary>The proportion of the total falling in a given category, as a percentage.</summary>
        public decimal PercentageInCategory(BudgetCategory category)
        {
            var total = Total;
            return total.IsZero ? 0m : TotalForCategory(category).Amount / total.Amount * 100m;
        }

        /// <summary>Project years that carry at least one budget line, in order.</summary>
        public IReadOnlyList<int> PopulatedYears =>
            _lines.Select(l => l.ProjectYear).Distinct().OrderBy(y => y).ToList();

        /// <summary>
        /// The relative weight of each project year, used to spread an award across the
        /// fiscal years it spans in proportion to what was requested.
        /// </summary>
        /// <remarks>
        /// A project that front-loads equipment in year one should not receive equal annual
        /// instalments. Returning the requested shape here lets the payment schedule follow
        /// the research plan rather than a flat division.
        /// </remarks>
        public IReadOnlyList<decimal> AnnualWeights()
        {
            var years = YearCount;
            if (years == 0)
            {
                return Array.Empty<decimal>();
            }

            var weights = new decimal[years];
            for (var year = 1; year <= years; year++)
            {
                weights[year - 1] = TotalForYear(year).Amount;
            }

            // A budget with every line at zero would produce weights that sum to zero, which
            // no allocation can divide. Fall back to an even spread rather than throwing:
            // the amount is still correct, and a zero budget is caught by an eligibility rule.
            return weights.Sum() > 0m ? weights : Enumerable.Repeat(1m, years).ToArray();
        }

        /// <inheritdoc />
        public override string ToString() => $"{Total} over {YearCount} year(s), {_lines.Count} line(s)";
    }
}
