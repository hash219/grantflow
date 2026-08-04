using System;
using System.Collections.Generic;
using System.Linq;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>
    /// The thresholds that govern reviewer severity normalisation.
    /// </summary>
    public sealed class MeritScoringOptions
    {
        /// <summary>Creates options.</summary>
        public MeritScoringOptions(
            int minimumReviewsForNormalisation = 3,
            decimal minimumStandardDeviation = 0.05m,
            decimal divergenceThreshold = 1.5m,
            int roundingDecimals = 4)
        {
            if (minimumReviewsForNormalisation < 2)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(minimumReviewsForNormalisation), minimumReviewsForNormalisation,
                    "At least two reviews are needed before a reviewer's own distribution means anything.");
            }

            MinimumReviewsForNormalisation = minimumReviewsForNormalisation;
            MinimumStandardDeviation = minimumStandardDeviation;
            DivergenceThreshold = divergenceThreshold;
            RoundingDecimals = roundingDecimals;
        }

        /// <summary>
        /// How many reviews a reviewer must have submitted before their scores are
        /// normalised against their own distribution.
        /// </summary>
        /// <remarks>
        /// Below this, the "distribution" is noise. Normalising a reviewer who has submitted
        /// two reviews amplifies the difference between those two reviews into a correction
        /// applied with full confidence, which is worse than not correcting at all.
        /// </remarks>
        public int MinimumReviewsForNormalisation { get; }

        /// <summary>
        /// The smallest spread a distribution must have before it can be divided by.
        /// </summary>
        /// <remarks>
        /// A reviewer who scored everything 7.0 has zero standard deviation. Normalising
        /// against that is a division by zero; a very small non-zero spread is worse, because
        /// it silently produces enormous corrections instead of failing.
        /// </remarks>
        public decimal MinimumStandardDeviation { get; }

        /// <summary>
        /// The spread among reviewers, in scale points, above which an application is flagged
        /// for committee discussion.
        /// </summary>
        public decimal DivergenceThreshold { get; }

        /// <summary>
        /// Decimal places retained on computed scores.
        /// </summary>
        /// <remarks>
        /// Rounding at a declared precision keeps ranking deterministic. Without it, two
        /// applications separated by 1e-15 of arithmetic noise rank in an order nobody can
        /// explain or reproduce.
        /// </remarks>
        public int RoundingDecimals { get; }

        /// <summary>The standard options.</summary>
        public static MeritScoringOptions Default => new MeritScoringOptions();

        /// <summary>Options that disable normalisation, leaving raw scores untouched.</summary>
        public static MeritScoringOptions RawOnly => new MeritScoringOptions(
            minimumReviewsForNormalisation: int.MaxValue);
    }

    /// <summary>What one reviewer contributed to one application's score.</summary>
    public sealed class ReviewContribution
    {
        internal ReviewContribution(Guid reviewerId, decimal rawScore, decimal normalisedScore, bool wasNormalised)
        {
            ReviewerId = reviewerId;
            RawScore = rawScore;
            NormalisedScore = normalisedScore;
            WasNormalised = wasNormalised;
        }

        /// <summary>The reviewer.</summary>
        public Guid ReviewerId { get; }

        /// <summary>The weighted score exactly as the reviewer awarded it.</summary>
        public decimal RawScore { get; }

        /// <summary>The score after correcting for this reviewer's use of the scale.</summary>
        public decimal NormalisedScore { get; }

        /// <summary>How much normalisation moved this score.</summary>
        public decimal Adjustment => NormalisedScore - RawScore;

        /// <summary>Whether normalisation was applied to this contribution.</summary>
        public bool WasNormalised { get; }

        /// <inheritdoc />
        public override string ToString() =>
            WasNormalised ? $"{RawScore:F2} → {NormalisedScore:F2}" : $"{RawScore:F2} (raw)";
    }

    /// <summary>How one reviewer used the scale across everything they assessed.</summary>
    public sealed class ReviewerProfile
    {
        internal ReviewerProfile(
            Guid reviewerId,
            int reviewCount,
            decimal meanScore,
            decimal standardDeviation,
            decimal severityOffset,
            bool wasUsedForNormalisation,
            string? reasonNotNormalised)
        {
            ReviewerId = reviewerId;
            ReviewCount = reviewCount;
            MeanScore = meanScore;
            StandardDeviation = standardDeviation;
            SeverityOffset = severityOffset;
            WasUsedForNormalisation = wasUsedForNormalisation;
            ReasonNotNormalised = reasonNotNormalised;
        }

        /// <summary>The reviewer.</summary>
        public Guid ReviewerId { get; }

        /// <summary>How many applications they assessed.</summary>
        public int ReviewCount { get; }

        /// <summary>Their average weighted score.</summary>
        public decimal MeanScore { get; }

        /// <summary>The spread of their scores.</summary>
        public decimal StandardDeviation { get; }

        /// <summary>
        /// How far their average sits from the panel's, in scale points. Negative means they
        /// score more harshly than the panel; positive, more generously.
        /// </summary>
        /// <remarks>
        /// Reported rather than hidden. A chair who can see that one reviewer runs a full
        /// point below the panel has information worth having — about the reviewer, about
        /// the rubric's clarity, and about whether the panel needs recalibrating before the
        /// next round.
        /// </remarks>
        public decimal SeverityOffset { get; }

        /// <summary>Whether this reviewer's scores were normalised.</summary>
        public bool WasUsedForNormalisation { get; }

        /// <summary>Why normalisation was not applied, where it was not.</summary>
        public string? ReasonNotNormalised { get; }

        /// <inheritdoc />
        public override string ToString() =>
            $"Reviewer {ReviewerId:D}: {ReviewCount} review(s), mean {MeanScore:F2}, offset {SeverityOffset:+0.00;-0.00;0.00}";
    }

    /// <summary>The merit position of one application.</summary>
    public sealed class ApplicationMeritResult
    {
        internal ApplicationMeritResult(
            Guid applicationId,
            decimal rawMean,
            decimal normalisedMean,
            decimal dispersion,
            bool isDivergent,
            IReadOnlyList<ReviewContribution> contributions)
        {
            ApplicationId = applicationId;
            RawMean = rawMean;
            NormalisedMean = normalisedMean;
            Dispersion = dispersion;
            IsDivergent = isDivergent;
            Contributions = contributions;
        }

        /// <summary>The application.</summary>
        public Guid ApplicationId { get; }

        /// <summary>The mean of the reviewers' scores as awarded.</summary>
        public decimal RawMean { get; }

        /// <summary>
        /// The mean after correcting for each reviewer's use of the scale. This is the score
        /// applications are ranked on.
        /// </summary>
        public decimal NormalisedMean { get; }

        /// <summary>The spread among reviewers, in scale points.</summary>
        public decimal Dispersion { get; }

        /// <summary>
        /// True when reviewers disagreed by more than the configured threshold.
        /// </summary>
        /// <remarks>
        /// The practical payoff of computing this. A committee has a fixed number of hours
        /// and several hundred applications; the ones worth spending them on are the ones
        /// where expert opinion genuinely divides, not the ones where three reviewers
        /// independently agreed.
        /// </remarks>
        public bool IsDivergent { get; }

        /// <summary>How many reviewers assessed this application.</summary>
        public int ReviewerCount => Contributions.Count;

        /// <summary>Each reviewer's contribution, before and after normalisation.</summary>
        public IReadOnlyList<ReviewContribution> Contributions { get; }

        /// <summary>How far normalisation moved this application's mean.</summary>
        public decimal NormalisationEffect => NormalisedMean - RawMean;

        /// <inheritdoc />
        public override string ToString() =>
            $"{ApplicationId:D}: {NormalisedMean:F3} (raw {RawMean:F3}, {ReviewerCount} reviewer(s))" +
            (IsDivergent ? " [divergent]" : string.Empty);
    }

    /// <summary>The complete output of scoring a competition's reviews.</summary>
    public sealed class MeritScoringResult
    {
        internal MeritScoringResult(
            IReadOnlyList<ApplicationMeritResult> applications,
            IReadOnlyList<ReviewerProfile> reviewers,
            decimal panelMean,
            decimal panelStandardDeviation,
            bool normalisationApplied)
        {
            Applications = applications;
            Reviewers = reviewers;
            PanelMean = panelMean;
            PanelStandardDeviation = panelStandardDeviation;
            NormalisationApplied = normalisationApplied;
        }

        /// <summary>Results for every application reviewed.</summary>
        public IReadOnlyList<ApplicationMeritResult> Applications { get; }

        /// <summary>How each reviewer used the scale.</summary>
        public IReadOnlyList<ReviewerProfile> Reviewers { get; }

        /// <summary>The mean across every score in the round.</summary>
        public decimal PanelMean { get; }

        /// <summary>The spread across every score in the round.</summary>
        public decimal PanelStandardDeviation { get; }

        /// <summary>Whether normalisation was applied to at least one reviewer.</summary>
        public bool NormalisationApplied { get; }

        /// <summary>Applications where reviewers materially disagreed.</summary>
        public IReadOnlyList<ApplicationMeritResult> DivergentApplications =>
            Applications.Where(a => a.IsDivergent).ToList();

        /// <summary>Returns the result for one application, or null.</summary>
        public ApplicationMeritResult? For(Guid applicationId) =>
            Applications.FirstOrDefault(a => a.ApplicationId == applicationId);

        /// <inheritdoc />
        public override string ToString() =>
            $"{Applications.Count} application(s), {Reviewers.Count} reviewer(s), panel mean {PanelMean:F3}";
    }

    /// <summary>
    /// Turns a set of reviews into comparable scores by correcting for how severely each
    /// reviewer uses the scale.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The problem this solves: two reviewers score the same proposal 6.0 and 8.5. That is
    /// usually not disagreement about the proposal. It is a difference in how each reviewer
    /// uses a ten-point scale — one reserves the top for work they consider field-defining,
    /// the other treats 8 as competent. Take a naive mean and the applications that happened
    /// to draw the harsher reviewer are systematically pushed down the ranking, by an amount
    /// that has nothing to do with their merit.
    /// </para>
    /// <para>
    /// The correction is standardisation: express each score as a distance from that
    /// reviewer's own mean in units of their own spread, then re-express it on the panel's
    /// scale. A score one standard deviation above a harsh reviewer's mean and one above a
    /// generous reviewer's mean become the same number, which is the point.
    /// </para>
    /// <para>
    /// Three guards keep this honest, and they matter more than the formula:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// A reviewer with too few reviews is not normalised — their distribution is noise.
    /// </description></item>
    /// <item><description>
    /// A reviewer whose scores barely vary is not normalised — dividing by a near-zero spread
    /// manufactures enormous corrections from nothing.
    /// </description></item>
    /// <item><description>
    /// The raw score is always reported alongside the normalised one, never replaced by it.
    /// A committee is entitled to see what the reviewer actually wrote down.
    /// </description></item>
    /// </list>
    /// </remarks>
    public sealed class MeritScoringService
    {
        private readonly MeritScoringOptions _options;

        /// <summary>Creates a service with the supplied options, or the standard ones.</summary>
        public MeritScoringService(MeritScoringOptions? options = null)
        {
            _options = options ?? MeritScoringOptions.Default;
        }

        /// <summary>The options in force.</summary>
        public MeritScoringOptions Options => _options;

        /// <summary>
        /// Scores a complete round of reviews.
        /// </summary>
        /// <param name="rubric">The scoring scheme.</param>
        /// <param name="assessments">
        /// Every assessment in the round. Normalisation is only meaningful across the whole
        /// round, because a reviewer's severity can only be measured against everything else
        /// they scored.
        /// </param>
        public MeritScoringResult Score(Rubric rubric, IEnumerable<ReviewerAssessment> assessments)
        {
            if (rubric is null)
            {
                throw new ArgumentNullException(nameof(rubric));
            }

            if (assessments is null)
            {
                throw new ArgumentNullException(nameof(assessments));
            }

            var reviews = assessments.Where(a => a != null).ToList();

            if (reviews.Count == 0)
            {
                return new MeritScoringResult(
                    Array.Empty<ApplicationMeritResult>(),
                    Array.Empty<ReviewerProfile>(),
                    panelMean: 0m,
                    panelStandardDeviation: 0m,
                    normalisationApplied: false);
            }

            var weighted = reviews.ToDictionary(r => r, r => r.WeightedScore(rubric));

            var panelScores = weighted.Values.ToList();
            var panelMean = Mean(panelScores);
            var panelStandardDeviation = StandardDeviation(panelScores, panelMean);

            // When the whole panel scored within a hair of each other there is no severity to
            // correct for, and standardising against a near-zero panel spread would magnify
            // rounding noise into rank changes.
            var panelSupportsNormalisation = panelStandardDeviation >= _options.MinimumStandardDeviation;

            var profiles = BuildReviewerProfiles(weighted, panelMean, panelSupportsNormalisation);
            var profilesById = profiles.ToDictionary(p => p.ReviewerId);

            var applications = weighted
                .GroupBy(pair => pair.Key.ApplicationId)
                .Select(group => BuildApplicationResult(
                    group.Key, group, profilesById, panelMean, panelStandardDeviation, rubric))
                .OrderBy(result => result.ApplicationId)
                .ToList();

            return new MeritScoringResult(
                applications,
                profiles,
                Round(panelMean),
                Round(panelStandardDeviation),
                profiles.Any(p => p.WasUsedForNormalisation));
        }

        private List<ReviewerProfile> BuildReviewerProfiles(
            IReadOnlyDictionary<ReviewerAssessment, decimal> weighted,
            decimal panelMean,
            bool panelSupportsNormalisation)
        {
            return weighted
                .GroupBy(pair => pair.Key.ReviewerId)
                .Select(group =>
                {
                    var scores = group.Select(pair => pair.Value).ToList();
                    var mean = Mean(scores);
                    var standardDeviation = StandardDeviation(scores, mean);

                    string? reason = null;

                    if (!panelSupportsNormalisation)
                    {
                        reason = "The panel's scores show too little spread to standardise against.";
                    }
                    else if (scores.Count < _options.MinimumReviewsForNormalisation)
                    {
                        reason =
                            $"Only {scores.Count} review(s) submitted; " +
                            $"{_options.MinimumReviewsForNormalisation} are required before a reviewer's " +
                            "own distribution is treated as meaningful.";
                    }
                    else if (standardDeviation < _options.MinimumStandardDeviation)
                    {
                        reason =
                            "This reviewer's scores show almost no variation, so there is no distribution " +
                            "to standardise against.";
                    }

                    return new ReviewerProfile(
                        group.Key,
                        scores.Count,
                        Round(mean),
                        Round(standardDeviation),
                        Round(mean - panelMean),
                        wasUsedForNormalisation: reason is null,
                        reasonNotNormalised: reason);
                })
                .OrderBy(profile => profile.ReviewerId)
                .ToList();
        }

        private ApplicationMeritResult BuildApplicationResult(
            Guid applicationId,
            IEnumerable<KeyValuePair<ReviewerAssessment, decimal>> group,
            IReadOnlyDictionary<Guid, ReviewerProfile> profilesById,
            decimal panelMean,
            decimal panelStandardDeviation,
            Rubric rubric)
        {
            var contributions = new List<ReviewContribution>();

            foreach (var pair in group.OrderBy(p => p.Key.ReviewerId))
            {
                var reviewerId = pair.Key.ReviewerId;
                var raw = pair.Value;
                var profile = profilesById[reviewerId];

                if (!profile.WasUsedForNormalisation)
                {
                    contributions.Add(new ReviewContribution(reviewerId, Round(raw), Round(raw), wasNormalised: false));
                    continue;
                }

                // Standardise against the reviewer, then re-express on the panel's scale so
                // the result stays in units a committee already reads fluently. Leaving these
                // as z-scores would be mathematically equivalent for ranking and much harder
                // for a human to sanity-check.
                var z = (raw - profile.MeanScore) / profile.StandardDeviation;
                var normalised = rubric.Clamp(panelMean + (z * panelStandardDeviation));

                contributions.Add(new ReviewContribution(reviewerId, Round(raw), Round(normalised), wasNormalised: true));
            }

            var rawScores = contributions.Select(c => c.RawScore).ToList();
            var normalisedScores = contributions.Select(c => c.NormalisedScore).ToList();

            var rawMean = Mean(rawScores);
            var dispersion = StandardDeviation(rawScores, rawMean);

            return new ApplicationMeritResult(
                applicationId,
                Round(rawMean),
                Round(Mean(normalisedScores)),
                Round(dispersion),
                isDivergent: contributions.Count > 1 && dispersion > _options.DivergenceThreshold,
                contributions);
        }

        private decimal Round(decimal value) =>
            decimal.Round(value, _options.RoundingDecimals, MidpointRounding.AwayFromZero);

        private static decimal Mean(IReadOnlyList<decimal> values)
        {
            if (values.Count == 0)
            {
                return 0m;
            }

            decimal total = 0m;
            for (var i = 0; i < values.Count; i++)
            {
                total += values[i];
            }

            return total / values.Count;
        }

        /// <summary>
        /// Sample standard deviation, using the n-1 denominator.
        /// </summary>
        /// <remarks>
        /// A reviewer's scores are a sample of how they would score, not the population of
        /// every judgement they could make. The n-1 correction matters at the panel sizes
        /// this actually runs at: with five reviews the two denominators differ by more than
        /// ten per cent.
        /// </remarks>
        private static decimal StandardDeviation(IReadOnlyList<decimal> values, decimal mean)
        {
            if (values.Count < 2)
            {
                return 0m;
            }

            decimal sumOfSquares = 0m;
            for (var i = 0; i < values.Count; i++)
            {
                var deviation = values[i] - mean;
                sumOfSquares += deviation * deviation;
            }

            var variance = sumOfSquares / (values.Count - 1);

            // decimal has no square root in the base class library. The conversion through
            // double costs precision far below the fourth decimal place these results are
            // rounded to, and keeps the rest of the calculation in decimal where the
            // arithmetic is exact.
            return (decimal)Math.Sqrt((double)variance);
        }
    }
}
