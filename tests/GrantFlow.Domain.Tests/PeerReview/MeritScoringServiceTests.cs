using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.PeerReview;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests.PeerReview
{
    public class MeritScoringServiceTests
    {
        private static Rubric SingleCriterion() =>
            new Rubric(new[] { new RubricCriterion("OVERALL", Build.Text("Overall"), 1m) });

        private static ReviewerAssessment Review(int reviewerId, int applicationId, decimal score) =>
            new ReviewerAssessment(
                Build.Id(reviewerId),
                Build.Id(applicationId),
                new[] { new CriterionScore("OVERALL", score) });

        // ── The motivating case ───────────────────────────────────────────────────────

        [Fact]
        public void Two_reviewers_who_use_the_scale_differently_are_brought_onto_common_ground()
        {
            // A harsh reviewer rates everything 4–6; a generous one rates everything 7–9.
            // Each has rated one application exactly one standard deviation above their own
            // mean — an identical judgement, expressed on two different scales.
            var harsh = new[]
            {
                Review(30, 1, 6m), Review(30, 2, 5m), Review(30, 3, 4m), Review(30, 4, 5m), Review(30, 5, 5m)
            };

            var generous = new[]
            {
                Review(31, 6, 9m), Review(31, 7, 8m), Review(31, 8, 7m), Review(31, 9, 8m), Review(31, 10, 8m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), harsh.Concat(generous));

            var fromHarsh = result.For(Build.Id(1))!;
            var fromGenerous = result.For(Build.Id(6))!;

            // Raw, they are three points apart, and the application that happened to draw the
            // harsher reviewer sinks in the ranking for a reason that has nothing to do with
            // its merit.
            Assert.Equal(6m, fromHarsh.RawMean);
            Assert.Equal(9m, fromGenerous.RawMean);

            // Normalised, they are the same application.
            Assert.Equal(fromHarsh.NormalisedMean, fromGenerous.NormalisedMean);
        }

        [Fact]
        public void A_harsh_reviewers_scores_are_raised_and_a_generous_reviewers_lowered()
        {
            var reviews = new[]
            {
                Review(30, 1, 6m), Review(30, 2, 5m), Review(30, 3, 4m), Review(30, 4, 5m), Review(30, 5, 5m),
                Review(31, 1, 9m), Review(31, 2, 8m), Review(31, 3, 7m), Review(31, 4, 8m), Review(31, 5, 8m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);
            var application = result.For(Build.Id(1))!;

            var harshContribution = application.Contributions.Single(c => c.ReviewerId == Build.Id(30));
            var generousContribution = application.Contributions.Single(c => c.ReviewerId == Build.Id(31));

            Assert.True(harshContribution.Adjustment > 0m);
            Assert.True(generousContribution.Adjustment < 0m);
        }

        [Fact]
        public void Reviewer_severity_is_reported_rather_than_hidden()
        {
            // A chair who can see that one reviewer runs a full point below the panel has
            // information worth having — about the reviewer, about how clear the rubric is,
            // and about whether the panel needs recalibrating before the next round.
            var reviews = new[]
            {
                Review(30, 1, 6m), Review(30, 2, 5m), Review(30, 3, 4m),
                Review(31, 1, 9m), Review(31, 2, 8m), Review(31, 3, 7m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);

            Assert.Equal(-1.5m, result.Reviewers.Single(r => r.ReviewerId == Build.Id(30)).SeverityOffset);
            Assert.Equal(1.5m, result.Reviewers.Single(r => r.ReviewerId == Build.Id(31)).SeverityOffset);
        }

        // ── The guards that keep it honest ────────────────────────────────────────────

        [Fact]
        public void A_reviewer_with_too_few_reviews_is_not_normalised()
        {
            // Two reviews are not a distribution. Normalising against them amplifies the gap
            // between those two into a correction applied with full confidence.
            var reviews = new[]
            {
                Review(30, 1, 6m), Review(30, 2, 4m),
                Review(31, 1, 9m), Review(31, 2, 8m), Review(31, 3, 7m), Review(31, 4, 6m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);
            var profile = result.Reviewers.Single(r => r.ReviewerId == Build.Id(30));

            Assert.False(profile.WasUsedForNormalisation);
            Assert.Contains("review", profile.ReasonNotNormalised!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void A_reviewer_who_scored_everything_identically_is_not_normalised()
        {
            // Zero spread means dividing by zero. A very small non-zero spread is worse: it
            // silently produces enormous corrections instead of failing.
            var reviews = new[]
            {
                Review(30, 1, 7m), Review(30, 2, 7m), Review(30, 3, 7m), Review(30, 4, 7m),
                Review(31, 1, 9m), Review(31, 2, 8m), Review(31, 3, 7m), Review(31, 4, 5m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);
            var profile = result.Reviewers.Single(r => r.ReviewerId == Build.Id(30));

            Assert.False(profile.WasUsedForNormalisation);
            Assert.Contains("variation", profile.ReasonNotNormalised!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void An_unnormalised_contribution_keeps_its_raw_value_exactly()
        {
            var reviews = new[] { Review(30, 1, 6m), Review(30, 2, 4m) };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);
            var contribution = result.For(Build.Id(1))!.Contributions.Single();

            Assert.False(contribution.WasNormalised);
            Assert.Equal(contribution.RawScore, contribution.NormalisedScore);
            Assert.Equal(0m, contribution.Adjustment);
        }

        [Fact]
        public void The_raw_score_is_always_reported_alongside_the_normalised_one()
        {
            // A committee is entitled to see what the reviewer actually wrote down. The
            // correction is shown, never silently substituted.
            var reviews = Enumerable.Range(1, 5).Select(i => Review(30, i, 4m + i)).ToList();

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);

            Assert.All(result.Applications, application =>
                Assert.All(application.Contributions, c => Assert.True(c.RawScore > 0m)));
        }

        [Fact]
        public void Normalisation_is_skipped_entirely_when_the_whole_panel_agreed()
        {
            var reviews = Enumerable.Range(1, 6).Select(i => Review(30 + (i % 2), i, 7m)).ToList();

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);

            Assert.False(result.NormalisationApplied);
            Assert.All(result.Applications, a => Assert.Equal(a.RawMean, a.NormalisedMean));
        }

        [Fact]
        public void Normalisation_can_be_turned_off_altogether()
        {
            var reviews = Enumerable.Range(1, 5).Select(i => Review(30, i, 4m + i)).ToList();

            var result = new MeritScoringService(MeritScoringOptions.RawOnly)
                .Score(SingleCriterion(), reviews);

            Assert.False(result.NormalisationApplied);
        }

        [Fact]
        public void Normalised_scores_stay_within_the_rubrics_scale()
        {
            var reviews = new[]
            {
                Review(30, 1, 10m), Review(30, 2, 0m), Review(30, 3, 5m), Review(30, 4, 5m),
                Review(31, 1, 0m), Review(31, 2, 10m), Review(31, 3, 5m), Review(31, 4, 5m)
            };

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);

            Assert.All(result.Applications, application =>
                Assert.All(application.Contributions, c => Assert.InRange(c.NormalisedScore, 0m, 10m)));
        }

        // ── Divergence ────────────────────────────────────────────────────────────────

        [Fact]
        public void Applications_where_reviewers_genuinely_disagreed_are_flagged()
        {
            // The practical payoff. A committee has a fixed number of hours and several
            // hundred applications; the ones worth spending them on are the contested ones.
            var reviews = new[]
            {
                Review(30, 1, 3m), Review(31, 1, 9m),
                Review(30, 2, 7m), Review(31, 2, 7m)
            };

            var result = new MeritScoringService(MeritScoringOptions.RawOnly)
                .Score(SingleCriterion(), reviews);

            Assert.True(result.For(Build.Id(1))!.IsDivergent);
            Assert.False(result.For(Build.Id(2))!.IsDivergent);
            Assert.Single(result.DivergentApplications);
        }

        [Fact]
        public void A_single_reviewer_can_never_be_divergent()
        {
            var result = new MeritScoringService().Score(SingleCriterion(), new[] { Review(30, 1, 3m) });

            Assert.False(result.For(Build.Id(1))!.IsDivergent);
        }

        [Theory]
        [InlineData(0.5, true)]
        [InlineData(3.0, true)]
        [InlineData(6.0, false)]
        public void The_divergence_threshold_is_configurable(decimal threshold, bool expectedForWideSpread)
        {
            var reviews = new[] { Review(30, 1, 3m), Review(31, 1, 9m) };

            var options = new MeritScoringOptions(
                minimumReviewsForNormalisation: int.MaxValue, divergenceThreshold: threshold);

            var result = new MeritScoringService(options).Score(SingleCriterion(), reviews);

            Assert.Equal(expectedForWideSpread, result.For(Build.Id(1))!.IsDivergent);
        }

        // ── Rubric weighting ──────────────────────────────────────────────────────────

        [Fact]
        public void Weighted_scoring_applies_the_rubrics_weights()
        {
            var rubric = new Rubric(new[]
            {
                new RubricCriterion("A", Build.Text("A"), 0.5m),
                new RubricCriterion("B", Build.Text("B"), 0.3m),
                new RubricCriterion("C", Build.Text("C"), 0.2m)
            });

            var assessment = new ReviewerAssessment(
                Build.Id(30),
                Build.Id(1),
                new[]
                {
                    new CriterionScore("A", 10m),
                    new CriterionScore("B", 5m),
                    new CriterionScore("C", 0m)
                });

            Assert.Equal(6.5m, assessment.WeightedScore(rubric));
        }

        [Fact]
        public void An_assessment_missing_a_criterion_is_refused_rather_than_guessed()
        {
            // Treating a missing criterion as zero penalises the application for the
            // reviewer's omission; skipping it silently reweights the remaining criteria.
            // Both are wrong, so this refuses.
            var assessment = new ReviewerAssessment(
                Build.Id(30), Build.Id(1), new[] { new CriterionScore("EXCELLENCE", 8m) });

            var exception = Assert.Throws<InvalidOperationException>(
                () => assessment.WeightedScore(Rubric.ThreeCriterionDefault()));

            Assert.Contains("MERIT", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Completeness_can_be_checked_without_throwing()
        {
            var partial = new ReviewerAssessment(
                Build.Id(30), Build.Id(1), new[] { new CriterionScore("EXCELLENCE", 8m) });

            Assert.False(partial.IsComplete(Rubric.ThreeCriterionDefault()));
        }

        [Fact]
        public void A_rubric_whose_weights_do_not_sum_to_one_is_refused()
        {
            // A rubric summing to 0.95 makes every score quietly five per cent low. Every
            // application is affected equally, so nothing looks wrong.
            var exception = Assert.Throws<ArgumentException>(() => new Rubric(new[]
            {
                new RubricCriterion("A", Build.Text("A"), 0.5m),
                new RubricCriterion("B", Build.Text("B"), 0.45m)
            }));

            Assert.Contains("1.0", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void The_standard_three_criterion_rubric_is_valid()
        {
            var rubric = Rubric.ThreeCriterionDefault();

            Assert.Equal(3, rubric.Criteria.Count);
            Assert.Equal(10m, rubric.MaximumScore);
        }

        [Fact]
        public void Duplicate_criteria_are_refused()
        {
            Assert.Throws<ArgumentException>(() => new Rubric(new[]
            {
                new RubricCriterion("A", Build.Text("A"), 0.5m),
                new RubricCriterion("A", Build.Text("A again"), 0.5m)
            }));
        }

        [Fact]
        public void Scoring_the_same_criterion_twice_is_refused()
        {
            Assert.Throws<ArgumentException>(() => new ReviewerAssessment(
                Build.Id(30),
                Build.Id(1),
                new[] { new CriterionScore("A", 5m), new CriterionScore("A", 7m) }));
        }

        // ── Edges ─────────────────────────────────────────────────────────────────────

        [Fact]
        public void An_empty_round_produces_an_empty_result()
        {
            var result = new MeritScoringService().Score(SingleCriterion(), Array.Empty<ReviewerAssessment>());

            Assert.Empty(result.Applications);
            Assert.Empty(result.Reviewers);
            Assert.False(result.NormalisationApplied);
        }

        [Fact]
        public void An_unknown_application_returns_nothing_rather_than_failing()
        {
            var result = new MeritScoringService().Score(SingleCriterion(), new[] { Review(30, 1, 5m) });

            Assert.Null(result.For(Build.Id(999)));
        }

        [Fact]
        public void Reviewer_review_counts_are_reported()
        {
            var reviews = new List<ReviewerAssessment>();
            for (var i = 1; i <= 7; i++)
            {
                reviews.Add(Review(30, i, 5m + (i % 3)));
            }

            var result = new MeritScoringService().Score(SingleCriterion(), reviews);

            Assert.Equal(7, result.Reviewers.Single().ReviewCount);
        }

        [Fact]
        public void Scoring_is_deterministic()
        {
            var reviews = Enumerable.Range(1, 6).Select(i => Review(30 + (i % 3), i, 3m + i)).ToList();
            var service = new MeritScoringService();

            var first = service.Score(SingleCriterion(), reviews);
            var second = service.Score(SingleCriterion(), reviews);

            Assert.Equal(
                first.Applications.Select(a => a.NormalisedMean),
                second.Applications.Select(a => a.NormalisedMean));
        }

        [Fact]
        public void Options_requiring_fewer_than_two_reviews_are_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => new MeritScoringOptions(minimumReviewsForNormalisation: 1));
        }
    }
}
