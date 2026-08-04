using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.PeerReview;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests.PeerReview
{
    public class RankingServiceTests
    {
        private static RankingCandidate Candidate(
            int id,
            decimal score,
            decimal amount = 100_000m,
            decimal? priority = null,
            decimal dispersion = 0m,
            DateTime? submittedOn = null) =>
            new RankingCandidate(
                Build.Id(id), score, Money.FromDollars(amount), priority, dispersion, submittedOn);

        // ── Ordering ──────────────────────────────────────────────────────────────────

        [Fact]
        public void Applications_are_ordered_by_merit()
        {
            var ranked = new RankingService().Rank(new[]
            {
                Candidate(1, 7.0m), Candidate(2, 9.0m), Candidate(3, 8.0m)
            });

            Assert.Equal(new[] { Build.Id(2), Build.Id(3), Build.Id(1) }, ranked.Select(r => r.ApplicationId));
            Assert.Equal(new[] { 1, 2, 3 }, ranked.Select(r => r.Rank));
        }

        [Fact]
        public void Indistinguishable_applications_share_a_rank_and_the_next_rank_skips()
        {
            var ranked = new RankingService().Rank(new[]
            {
                Candidate(1, 9.0m), Candidate(2, 8.0m), Candidate(3, 8.0m), Candidate(4, 7.0m)
            });

            Assert.Equal(new[] { 1, 2, 2, 4 }, ranked.Select(r => r.Rank));
        }

        [Fact]
        public void A_tie_is_flagged_as_one()
        {
            var ranked = new RankingService().Rank(new[] { Candidate(1, 8.0m), Candidate(2, 8.0m) });

            Assert.All(ranked, r => Assert.True(r.IsTied));
        }

        // ── Tie-breaks ────────────────────────────────────────────────────────────────

        [Fact]
        public void The_smaller_request_wins_a_tie_by_default()
        {
            var ranked = new RankingService().Rank(new[]
            {
                Candidate(1, 8.0m, amount: 200_000m),
                Candidate(2, 8.0m, amount: 100_000m)
            });

            Assert.Equal(Build.Id(2), ranked[0].ApplicationId);
            Assert.False(ranked[0].IsTied);
        }

        [Fact]
        public void A_nominated_criterion_breaks_a_tie_the_amount_could_not()
        {
            var ranked = new RankingService().Rank(new[]
            {
                Candidate(1, 8.0m, priority: 6m),
                Candidate(2, 8.0m, priority: 9m)
            });

            Assert.Equal(Build.Id(2), ranked[0].ApplicationId);
        }

        [Fact]
        public void The_tie_break_chain_is_applied_in_the_declared_order()
        {
            var service = new RankingService(new RankingOptions(new[]
            {
                TieBreak.HigherPriorityCriterion,
                TieBreak.LowerAmountRequested
            }));

            var ranked = service.Rank(new[]
            {
                Candidate(1, 8.0m, amount: 50_000m, priority: 6m),
                Candidate(2, 8.0m, amount: 200_000m, priority: 9m)
            });

            // With the criterion first, the larger request wins on its stronger criterion
            // score. Reversing the chain reverses the outcome — which is precisely why the
            // chain is declared rather than implicit.
            Assert.Equal(Build.Id(2), ranked[0].ApplicationId);
        }

        [Fact]
        public void The_tie_breaks_that_were_needed_are_recorded()
        {
            var ranked = new RankingService().Rank(new[]
            {
                Candidate(1, 8.0m, amount: 200_000m),
                Candidate(2, 8.0m, amount: 100_000m)
            });

            Assert.Contains(TieBreak.LowerAmountRequested, ranked[1].TieBreaksApplied);
        }

        [Fact]
        public void A_missing_tie_break_value_does_not_decide_the_tie()
        {
            // Treating an absent priority score as a low one would penalise a data gap.
            var ranked = new RankingService(new RankingOptions(new[] { TieBreak.HigherPriorityCriterion }))
                .Rank(new[] { Candidate(1, 8.0m, priority: null), Candidate(2, 8.0m, priority: 9m) });

            Assert.All(ranked, r => Assert.True(r.IsTied));
        }

        [Theory]
        [InlineData(TieBreak.LowerReviewerDispersion)]
        [InlineData(TieBreak.EarlierSubmission)]
        public void Every_declared_tie_break_can_separate_a_tie(TieBreak tieBreak)
        {
            var service = new RankingService(new RankingOptions(new[] { tieBreak }));

            var ranked = service.Rank(new[]
            {
                Candidate(1, 8.0m, dispersion: 3.0m, submittedOn: new DateTime(2026, 6, 30)),
                Candidate(2, 8.0m, dispersion: 0.5m, submittedOn: new DateTime(2026, 6, 1))
            });

            Assert.Equal(Build.Id(2), ranked[0].ApplicationId);
        }

        // ── The cut-line ──────────────────────────────────────────────────────────────

        [Fact]
        public void Funding_stops_when_the_envelope_runs_out()
        {
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 7m) },
                Money.FromDollars(250_000m));

            Assert.Equal(2, recommendation.Recommended.Count);
            Assert.Single(recommendation.NotRecommended);
            Assert.Equal(Money.FromDollars(200_000m), recommendation.Committed);
            Assert.Equal(Money.FromDollars(50_000m), recommendation.Remaining);
        }

        [Fact]
        public void Committed_and_remaining_always_reconcile_to_the_envelope()
        {
            var recommendation = new RankingService().Recommend(
                Enumerable.Range(1, 10).Select(i => Candidate(i, 10m - i)),
                Money.FromDollars(350_000m));

            Assert.Equal(Money.FromDollars(350_000m), recommendation.Committed + recommendation.Remaining);
        }

        [Fact]
        public void An_envelope_that_funds_nobody_recommends_nobody()
        {
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m) }, Money.FromDollars(1_000m));

            Assert.Empty(recommendation.Recommended);
            Assert.Single(recommendation.NotRecommended);
        }

        [Fact]
        public void By_default_the_service_does_not_skip_past_an_application_that_does_not_fit()
        {
            // Funding a lower-ranked application ahead of a higher-ranked one is a real policy
            // choice some programmes make deliberately. It must not fall out of an
            // implementation detail.
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m, 300_000m), Candidate(2, 8m, 10_000m) },
                Money.FromDollars(100_000m));

            Assert.Empty(recommendation.Recommended);
        }

        [Fact]
        public void Skipping_past_the_cut_line_can_be_switched_on()
        {
            var service = new RankingService(new RankingOptions(continueBelowCutLine: true));

            var recommendation = service.Recommend(
                new[] { Candidate(1, 9m, 300_000m), Candidate(2, 8m, 10_000m) },
                Money.FromDollars(100_000m));

            Assert.Single(recommendation.Recommended);
            Assert.Equal(Build.Id(2), recommendation.Recommended[0].Application.ApplicationId);
        }

        [Fact]
        public void Partial_funding_at_the_cut_line_can_be_allowed()
        {
            var service = new RankingService(new RankingOptions(
                allowPartialFundingAtCutLine: true,
                minimumViableAward: Money.FromDollars(25_000m)));

            var recommendation = service.Recommend(
                new[] { Candidate(1, 9m, 100_000m), Candidate(2, 8m, 100_000m) },
                Money.FromDollars(150_000m));

            Assert.Equal(2, recommendation.Recommended.Count);
            Assert.True(recommendation.Recommended[1].IsPartial);
            Assert.Equal(Money.FromDollars(50_000m), recommendation.Recommended[1].Amount);
            Assert.True(recommendation.Remaining.IsZero);
        }

        [Fact]
        public void Partial_funding_is_refused_below_the_minimum_viable_award()
        {
            var service = new RankingService(new RankingOptions(
                allowPartialFundingAtCutLine: true,
                minimumViableAward: Money.FromDollars(75_000m)));

            var recommendation = service.Recommend(
                new[] { Candidate(1, 9m, 100_000m), Candidate(2, 8m, 100_000m) },
                Money.FromDollars(150_000m));

            // Half-funding a project below the point where it can succeed spends money on a
            // failure. Better to leave the balance unspent and say so.
            Assert.Single(recommendation.Recommended);
            Assert.Equal(Money.FromDollars(50_000m), recommendation.Remaining);
        }

        // ── The governance case ───────────────────────────────────────────────────────

        [Fact]
        public void A_tie_straddling_the_funding_line_is_referred_to_the_committee()
        {
            // Two applications the tie-breaks could not separate, and room for only one. The
            // system stops. Silently funding whichever sorted first would make an
            // unjustifiable decision look like an automated one.
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 8m) },
                Money.FromDollars(250_000m));

            Assert.True(recommendation.IsBlockedOnCommitteeDecision);
            Assert.Equal(2, recommendation.RequiringCommitteeDecision.Count);
            Assert.Single(recommendation.Recommended);
            Assert.Equal(Build.Id(1), recommendation.Recommended[0].Application.ApplicationId);
        }

        [Fact]
        public void A_provisionally_funded_member_of_a_straddling_tie_is_pulled_back()
        {
            // The subtle case: the first of the two tied applications fits, the second does
            // not. Leaving the first recommended would resolve the tie by arrival order —
            // exactly the arbitrary decision being refused — and would hand the committee a
            // choice that had already been half-made.
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 8m) },
                Money.FromDollars(250_000m));

            var recommendedIds = recommendation.Recommended
                .Select(a => a.Application.ApplicationId)
                .ToList();

            Assert.DoesNotContain(Build.Id(2), recommendedIds);
            Assert.DoesNotContain(Build.Id(3), recommendedIds);
        }

        [Fact]
        public void Funds_released_by_pulling_back_a_tie_are_returned_to_the_envelope()
        {
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 8m) },
                Money.FromDollars(250_000m));

            Assert.Equal(Money.FromDollars(100_000m), recommendation.Committed);
            Assert.Equal(Money.FromDollars(150_000m), recommendation.Remaining);
        }

        [Fact]
        public void A_tie_that_fits_entirely_inside_the_envelope_is_not_referred()
        {
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 8m) },
                Money.FromDollars(500_000m));

            Assert.False(recommendation.IsBlockedOnCommitteeDecision);
            Assert.Equal(3, recommendation.Recommended.Count);
        }

        [Fact]
        public void The_summary_names_the_committee_decision_in_both_languages()
        {
            var recommendation = new RankingService().Recommend(
                new[] { Candidate(1, 9m), Candidate(2, 8m), Candidate(3, 8m) },
                Money.FromDollars(250_000m));

            Assert.Contains("committee decision", recommendation.ToSummary(Language.English), StringComparison.Ordinal);
            Assert.Contains("décision du comité", recommendation.ToSummary(Language.French), StringComparison.Ordinal);
        }

        // ── Edges ─────────────────────────────────────────────────────────────────────

        [Fact]
        public void An_empty_competition_ranks_to_nothing()
        {
            var recommendation = new RankingService().Recommend(
                Array.Empty<RankingCandidate>(), Money.FromDollars(100_000m));

            Assert.Empty(recommendation.Ranked);
            Assert.Empty(recommendation.Recommended);
            Assert.Equal(Money.FromDollars(100_000m), recommendation.Remaining);
        }

        [Fact]
        public void Ranking_is_reproducible()
        {
            var candidates = Enumerable.Range(1, 20)
                .Select(i => Candidate(i, 10m - (i % 5), 50_000m + (i * 1_000m)))
                .ToList();

            var service = new RankingService();

            Assert.Equal(
                service.Rank(candidates).Select(r => r.ApplicationId),
                service.Rank(candidates.AsEnumerable().Reverse()).Select(r => r.ApplicationId));
        }

        [Fact]
        public void Every_application_appears_exactly_once_in_the_outcome()
        {
            var recommendation = new RankingService().Recommend(
                Enumerable.Range(1, 12).Select(i => Candidate(i, 10m - (i * 0.5m))),
                Money.FromDollars(450_000m));

            var accounted = recommendation.Recommended.Select(a => a.Application.ApplicationId)
                .Concat(recommendation.NotRecommended.Select(a => a.ApplicationId))
                .Concat(recommendation.RequiringCommitteeDecision.Select(a => a.ApplicationId))
                .ToList();

            Assert.Equal(12, accounted.Count);
            Assert.Equal(12, accounted.Distinct().Count());
        }
    }
}
