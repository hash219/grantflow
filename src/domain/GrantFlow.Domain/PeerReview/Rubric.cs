using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>
    /// One dimension a proposal is assessed against.
    /// </summary>
    public sealed class RubricCriterion
    {
        /// <summary>Creates a criterion.</summary>
        public RubricCriterion(string code, LocalizedText name, decimal weight)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("A criterion code is required.", nameof(code));
            }

            if (weight <= 0m || weight > 1m)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(weight), weight, "A criterion weight must be greater than zero and at most one.");
            }

            Code = code.Trim().ToUpperInvariant();
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Weight = weight;
        }

        /// <summary>Stable code, for example <c>EXCELLENCE</c>.</summary>
        public string Code { get; }

        /// <summary>The criterion's name in both official languages.</summary>
        public LocalizedText Name { get; }

        /// <summary>The share of the overall score this criterion carries, from zero to one.</summary>
        public decimal Weight { get; }

        /// <inheritdoc />
        public override string ToString() => $"{Code} ({Weight:P0})";
    }

    /// <summary>
    /// The scoring scheme a competition assesses against.
    /// </summary>
    /// <remarks>
    /// Weights are validated to sum to one at construction. A rubric whose weights sum to
    /// 0.95 produces scores that are quietly 5% low — every application affected equally, so
    /// nothing looks wrong, and the error is invisible until someone recomputes a ranking by
    /// hand.
    /// </remarks>
    public sealed class Rubric
    {
        private const decimal WeightTolerance = 0.0001m;

        private readonly IReadOnlyList<RubricCriterion> _criteria;

        /// <summary>Creates a rubric.</summary>
        /// <param name="criteria">The dimensions assessed. Weights must sum to one.</param>
        /// <param name="minimumScore">The bottom of the scoring scale.</param>
        /// <param name="maximumScore">The top of the scoring scale.</param>
        public Rubric(IEnumerable<RubricCriterion> criteria, decimal minimumScore = 0m, decimal maximumScore = 10m)
        {
            if (criteria is null)
            {
                throw new ArgumentNullException(nameof(criteria));
            }

            _criteria = criteria.Where(c => c != null).ToList();

            if (_criteria.Count == 0)
            {
                throw new ArgumentException("A rubric must have at least one criterion.", nameof(criteria));
            }

            var duplicates = _criteria
                .GroupBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Count > 0)
            {
                throw new ArgumentException(
                    "Duplicate criterion codes: " + string.Join(", ", duplicates), nameof(criteria));
            }

            if (maximumScore <= minimumScore)
            {
                throw new ArgumentException(
                    "The top of the scale must be above the bottom.", nameof(maximumScore));
            }

            var totalWeight = _criteria.Sum(c => c.Weight);

            if (Math.Abs(totalWeight - 1m) > WeightTolerance)
            {
                throw new ArgumentException(
                    $"Criterion weights must sum to 1.0; they sum to {totalWeight}.", nameof(criteria));
            }

            MinimumScore = minimumScore;
            MaximumScore = maximumScore;
        }

        /// <summary>The dimensions assessed.</summary>
        public IReadOnlyList<RubricCriterion> Criteria => _criteria;

        /// <summary>The bottom of the scoring scale.</summary>
        public decimal MinimumScore { get; }

        /// <summary>The top of the scoring scale.</summary>
        public decimal MaximumScore { get; }

        /// <summary>The width of the scoring scale.</summary>
        public decimal Range => MaximumScore - MinimumScore;

        /// <summary>Returns the criterion with the given code, or null.</summary>
        public RubricCriterion? Find(string code) =>
            _criteria.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));

        /// <summary>Constrains a value to the scoring scale.</summary>
        public decimal Clamp(decimal score) =>
            score < MinimumScore ? MinimumScore
            : score > MaximumScore ? MaximumScore
            : score;

        /// <summary>
        /// An equally weighted three-criterion rubric of the shape most research programmes
        /// use. Provided as a convenience for tests and as a documented starting point.
        /// </summary>
        public static Rubric ThreeCriterionDefault() => new Rubric(new[]
        {
            new RubricCriterion(
                "EXCELLENCE",
                LocalizedText.Create("Excellence of the researcher", "Excellence du chercheur"),
                1m / 3m),
            new RubricCriterion(
                "MERIT",
                LocalizedText.Create("Merit of the proposal", "Mérite de la proposition"),
                1m / 3m),
            new RubricCriterion(
                "TRAINING",
                LocalizedText.Create("Contribution to the training of highly qualified personnel",
                                     "Contribution à la formation de personnel hautement qualifié"),
                1m / 3m)
        });
    }
}
