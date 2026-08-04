using System;
using System.Collections.Generic;
using System.Linq;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>A score awarded against one criterion.</summary>
    public sealed class CriterionScore
    {
        /// <summary>Creates a criterion score.</summary>
        public CriterionScore(string criterionCode, decimal score)
        {
            if (string.IsNullOrWhiteSpace(criterionCode))
            {
                throw new ArgumentException("A criterion code is required.", nameof(criterionCode));
            }

            CriterionCode = criterionCode.Trim().ToUpperInvariant();
            Score = score;
        }

        /// <summary>The criterion scored.</summary>
        public string CriterionCode { get; }

        /// <summary>The score awarded, on the rubric's scale.</summary>
        public decimal Score { get; }

        /// <inheritdoc />
        public override string ToString() => $"{CriterionCode}={Score}";
    }

    /// <summary>
    /// One reviewer's complete assessment of one application.
    /// </summary>
    public sealed class ReviewerAssessment
    {
        private readonly IReadOnlyList<CriterionScore> _scores;

        /// <summary>Creates an assessment.</summary>
        public ReviewerAssessment(
            Guid reviewerId,
            Guid applicationId,
            IEnumerable<CriterionScore> scores,
            DateTime? submittedOn = null)
        {
            if (reviewerId == Guid.Empty)
            {
                throw new ArgumentException("A reviewer identifier is required.", nameof(reviewerId));
            }

            if (applicationId == Guid.Empty)
            {
                throw new ArgumentException("An application identifier is required.", nameof(applicationId));
            }

            if (scores is null)
            {
                throw new ArgumentNullException(nameof(scores));
            }

            _scores = scores.Where(s => s != null).ToList();

            var duplicates = _scores
                .GroupBy(s => s.CriterionCode, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Count > 0)
            {
                throw new ArgumentException(
                    "A criterion was scored more than once: " + string.Join(", ", duplicates), nameof(scores));
            }

            ReviewerId = reviewerId;
            ApplicationId = applicationId;
            SubmittedOn = submittedOn;
        }

        /// <summary>The reviewer.</summary>
        public Guid ReviewerId { get; }

        /// <summary>The application assessed.</summary>
        public Guid ApplicationId { get; }

        /// <summary>The scores awarded.</summary>
        public IReadOnlyList<CriterionScore> Scores => _scores;

        /// <summary>When the assessment was submitted.</summary>
        public DateTime? SubmittedOn { get; }

        /// <summary>
        /// The weighted total on the rubric's scale.
        /// </summary>
        /// <remarks>
        /// Every criterion in the rubric must be scored. A partial assessment cannot be
        /// weighted meaningfully: treating a missing criterion as zero penalises the
        /// application for the reviewer's omission, and skipping it silently reweights the
        /// remaining criteria. Both are wrong, so this refuses rather than guessing.
        /// </remarks>
        /// <exception cref="InvalidOperationException">A criterion in the rubric was not scored.</exception>
        public decimal WeightedScore(Rubric rubric)
        {
            if (rubric is null)
            {
                throw new ArgumentNullException(nameof(rubric));
            }

            decimal total = 0m;

            foreach (var criterion in rubric.Criteria)
            {
                var score = _scores.FirstOrDefault(
                    s => string.Equals(s.CriterionCode, criterion.Code, StringComparison.OrdinalIgnoreCase));

                if (score is null)
                {
                    throw new InvalidOperationException(
                        $"Reviewer {ReviewerId:D} did not score criterion '{criterion.Code}' for " +
                        $"application {ApplicationId:D}. Weighted scoring requires a complete assessment.");
                }

                total += score.Score * criterion.Weight;
            }

            return total;
        }

        /// <summary>True when every criterion in the rubric has been scored.</summary>
        public bool IsComplete(Rubric rubric)
        {
            if (rubric is null)
            {
                throw new ArgumentNullException(nameof(rubric));
            }

            return rubric.Criteria.All(criterion => _scores.Any(
                s => string.Equals(s.CriterionCode, criterion.Code, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>Returns the score awarded against one criterion, or null.</summary>
        public decimal? ScoreFor(string criterionCode) =>
            _scores.FirstOrDefault(
                s => string.Equals(s.CriterionCode, criterionCode, StringComparison.OrdinalIgnoreCase))?.Score;

        /// <inheritdoc />
        public override string ToString() =>
            $"Reviewer {ReviewerId:D} on application {ApplicationId:D} ({_scores.Count} criterion score(s))";
    }
}
