using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>Ways of separating applications that score identically.</summary>
    /// <remarks>
    /// Declared, ordered and recorded. The alternative — an undeclared tie-break falling out
    /// of sort order — means the funding decision between two equally rated applications was
    /// made by whichever one happened to be retrieved first, and nobody can say why.
    /// </remarks>
    public enum TieBreak
    {
        /// <summary>Prefer the application requesting less, funding more research per dollar.</summary>
        LowerAmountRequested = 0,

        /// <summary>Prefer the higher score on a nominated criterion.</summary>
        HigherPriorityCriterion = 1,

        /// <summary>Prefer the application whose reviewers agreed most closely.</summary>
        LowerReviewerDispersion = 2,

        /// <summary>Prefer the earlier submission.</summary>
        EarlierSubmission = 3
    }

    /// <summary>An application entering the ranking, with everything a tie-break may need.</summary>
    public sealed class RankingCandidate
    {
        /// <summary>Creates a candidate.</summary>
        public RankingCandidate(
            Guid applicationId,
            decimal score,
            Money amountRequested,
            decimal? priorityCriterionScore = null,
            decimal reviewerDispersion = 0m,
            DateTime? submittedOn = null,
            int reviewerCount = 0)
        {
            if (applicationId == Guid.Empty)
            {
                throw new ArgumentException("An application identifier is required.", nameof(applicationId));
            }

            ApplicationId = applicationId;
            Score = score;
            AmountRequested = amountRequested;
            PriorityCriterionScore = priorityCriterionScore;
            ReviewerDispersion = reviewerDispersion;
            SubmittedOn = submittedOn;
            ReviewerCount = reviewerCount;
        }

        /// <summary>The application.</summary>
        public Guid ApplicationId { get; }

        /// <summary>The merit score it is ranked on.</summary>
        public decimal Score { get; }

        /// <summary>The amount requested.</summary>
        public Money AmountRequested { get; }

        /// <summary>Score on the criterion nominated for tie-breaking.</summary>
        public decimal? PriorityCriterionScore { get; }

        /// <summary>How far apart the reviewers were.</summary>
        public decimal ReviewerDispersion { get; }

        /// <summary>When the application was submitted.</summary>
        public DateTime? SubmittedOn { get; }

        /// <summary>How many reviewers assessed it.</summary>
        public int ReviewerCount { get; }
    }

    /// <summary>An application in its ranked position.</summary>
    public sealed class RankedApplication
    {
        internal RankedApplication(
            int rank,
            RankingCandidate candidate,
            bool isTied,
            IReadOnlyList<TieBreak> tieBreaksApplied)
        {
            Rank = rank;
            Candidate = candidate;
            IsTied = isTied;
            TieBreaksApplied = tieBreaksApplied;
        }

        /// <summary>Position in the ranking, from one.</summary>
        public int Rank { get; }

        /// <summary>The candidate.</summary>
        public RankingCandidate Candidate { get; }

        /// <summary>The application.</summary>
        public Guid ApplicationId => Candidate.ApplicationId;

        /// <summary>The merit score.</summary>
        public decimal Score => Candidate.Score;

        /// <summary>The amount requested.</summary>
        public Money AmountRequested => Candidate.AmountRequested;

        /// <summary>
        /// True when this application could not be separated from another by score alone.
        /// </summary>
        public bool IsTied { get; }

        /// <summary>Which tie-breaks were needed, in the order they were applied.</summary>
        public IReadOnlyList<TieBreak> TieBreaksApplied { get; }

        /// <inheritdoc />
        public override string ToString() =>
            $"#{Rank} {ApplicationId:D} — {Score:F3}, {AmountRequested}" + (IsTied ? " (tied)" : string.Empty);
    }

    /// <summary>How ranking and the funding cut-line are decided.</summary>
    public sealed class RankingOptions
    {
        /// <summary>Creates options.</summary>
        public RankingOptions(
            IEnumerable<TieBreak>? tieBreaks = null,
            bool continueBelowCutLine = false,
            bool allowPartialFundingAtCutLine = false,
            Money minimumViableAward = default)
        {
            TieBreaks = tieBreaks?.ToList()
                ?? new List<TieBreak> { TieBreak.LowerAmountRequested, TieBreak.HigherPriorityCriterion };
            ContinueBelowCutLine = continueBelowCutLine;
            AllowPartialFundingAtCutLine = allowPartialFundingAtCutLine;
            MinimumViableAward = minimumViableAward;
        }

        /// <summary>The tie-break chain, applied in order.</summary>
        public IReadOnlyList<TieBreak> TieBreaks { get; }

        /// <summary>
        /// Whether to keep going past an application that does not fit, funding smaller
        /// applications ranked below it.
        /// </summary>
        /// <remarks>
        /// Off by default. Funding a lower-ranked application ahead of a higher-ranked one
        /// is a real policy choice some programmes make deliberately — and it is one that has
        /// to be made deliberately, not fall out of an implementation detail.
        /// </remarks>
        public bool ContinueBelowCutLine { get; }

        /// <summary>Whether the application at the cut-line may be funded at a reduced amount.</summary>
        public bool AllowPartialFundingAtCutLine { get; }

        /// <summary>The smallest award worth making, below which partial funding is refused.</summary>
        public Money MinimumViableAward { get; }

        /// <summary>The standard options.</summary>
        public static RankingOptions Default => new RankingOptions();
    }

    /// <summary>An application recommended for funding, and for how much.</summary>
    public sealed class FundingAllocation
    {
        internal FundingAllocation(RankedApplication application, Money amount, bool isPartial)
        {
            Application = application;
            Amount = amount;
            IsPartial = isPartial;
        }

        /// <summary>The ranked application.</summary>
        public RankedApplication Application { get; }

        /// <summary>The amount recommended.</summary>
        public Money Amount { get; }

        /// <summary>True when this is less than the amount requested.</summary>
        public bool IsPartial { get; }

        /// <inheritdoc />
        public override string ToString() =>
            $"#{Application.Rank} {Application.ApplicationId:D} — {Amount}" + (IsPartial ? " (partial)" : string.Empty);
    }

    /// <summary>The outcome of applying an envelope to a ranked list.</summary>
    public sealed class FundingRecommendation
    {
        internal FundingRecommendation(
            IReadOnlyList<RankedApplication> ranked,
            IReadOnlyList<FundingAllocation> recommended,
            IReadOnlyList<RankedApplication> notRecommended,
            IReadOnlyList<RankedApplication> requiringCommitteeDecision,
            Money envelope,
            Money committed)
        {
            Ranked = ranked;
            Recommended = recommended;
            NotRecommended = notRecommended;
            RequiringCommitteeDecision = requiringCommitteeDecision;
            Envelope = envelope;
            Committed = committed;
        }

        /// <summary>Every application, in rank order.</summary>
        public IReadOnlyList<RankedApplication> Ranked { get; }

        /// <summary>Applications recommended for funding.</summary>
        public IReadOnlyList<FundingAllocation> Recommended { get; }

        /// <summary>Applications below the cut-line.</summary>
        public IReadOnlyList<RankedApplication> NotRecommended { get; }

        /// <summary>
        /// Applications the system will not decide between.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Populated when a group of applications the tie-breaks could not separate straddles
        /// the cut-line — some would be funded and some would not, and there is no principled
        /// basis in the data for choosing which.
        /// </para>
        /// <para>
        /// The system stops and says so. Silently funding whichever one sorted first would
        /// make an unjustifiable decision look like an automated one, and it is precisely the
        /// decision a committee exists to make.
        /// </para>
        /// </remarks>
        public IReadOnlyList<RankedApplication> RequiringCommitteeDecision { get; }

        /// <summary>The funds available.</summary>
        public Money Envelope { get; }

        /// <summary>The funds allocated.</summary>
        public Money Committed { get; }

        /// <summary>The funds left over.</summary>
        public Money Remaining => Envelope - Committed;

        /// <summary>True when a committee decision is needed before the recommendation is complete.</summary>
        public bool IsBlockedOnCommitteeDecision => RequiringCommitteeDecision.Count > 0;

        /// <summary>A summary a committee chair can read out.</summary>
        public string ToSummary(Language language)
        {
            if (language == Language.French)
            {
                var french =
                    $"{Recommended.Count} demande(s) recommandée(s) pour un total de {Committed.ToString(Language.French)} " +
                    $"sur une enveloppe de {Envelope.ToString(Language.French)}; " +
                    $"solde de {Remaining.ToString(Language.French)}.";

                return IsBlockedOnCommitteeDecision
                    ? french + $" {RequiringCommitteeDecision.Count} demande(s) à égalité au seuil de financement " +
                               "exigent une décision du comité."
                    : french;
            }

            var english =
                $"{Recommended.Count} application(s) recommended totalling {Committed} " +
                $"against an envelope of {Envelope}; {Remaining} remaining.";

            return IsBlockedOnCommitteeDecision
                ? english + $" {RequiringCommitteeDecision.Count} tied application(s) at the funding line " +
                            "require a committee decision."
                : english;
        }

        /// <inheritdoc />
        public override string ToString() => ToSummary(Language.English);
    }

    /// <summary>
    /// Orders applications by merit and applies the funding envelope.
    /// </summary>
    /// <remarks>
    /// The design commitment: every position in the ranking is explainable, and where the
    /// data cannot justify a decision, the service refuses to make one rather than making an
    /// arbitrary one that looks authoritative.
    /// </remarks>
    public sealed class RankingService
    {
        private readonly RankingOptions _options;

        /// <summary>Creates a service with the supplied options, or the standard ones.</summary>
        public RankingService(RankingOptions? options = null)
        {
            _options = options ?? RankingOptions.Default;
        }

        /// <summary>The options in force.</summary>
        public RankingOptions Options => _options;

        /// <summary>Orders candidates by merit, applying the tie-break chain.</summary>
        public IReadOnlyList<RankedApplication> Rank(IEnumerable<RankingCandidate> candidates)
        {
            if (candidates is null)
            {
                throw new ArgumentNullException(nameof(candidates));
            }

            var list = candidates.Where(c => c != null).ToList();

            if (list.Count == 0)
            {
                return Array.Empty<RankedApplication>();
            }

            var ordered = list
                .OrderByDescending(c => c.Score)
                .ThenBy(c => c, Comparer<RankingCandidate>.Create(CompareByTieBreaks))
                // Final ordering by identifier so the result is stable and reproducible even
                // among candidates no tie-break separated. This decides display order only —
                // it is never allowed to decide funding; see BuildRecommendation.
                .ThenBy(c => c.ApplicationId)
                .ToList();

            var ranked = new List<RankedApplication>(ordered.Count);
            var rank = 1;

            for (var i = 0; i < ordered.Count; i++)
            {
                var candidate = ordered[i];

                if (i > 0 && !AreIndistinguishable(ordered[i - 1], candidate))
                {
                    rank = i + 1;
                }

                var tiedWithNeighbour =
                    (i > 0 && AreIndistinguishable(ordered[i - 1], candidate)) ||
                    (i < ordered.Count - 1 && AreIndistinguishable(candidate, ordered[i + 1]));

                var applied = tiedWithNeighbour
                    ? Array.Empty<TieBreak>()
                    : TieBreaksThatSeparated(i > 0 ? ordered[i - 1] : null, candidate);

                ranked.Add(new RankedApplication(rank, candidate, tiedWithNeighbour, applied));
            }

            return ranked;
        }

        /// <summary>Ranks candidates and applies the funding envelope.</summary>
        public FundingRecommendation Recommend(IEnumerable<RankingCandidate> candidates, Money envelope)
        {
            var ranked = Rank(candidates);
            return BuildRecommendation(ranked, envelope);
        }

        private FundingRecommendation BuildRecommendation(IReadOnlyList<RankedApplication> ranked, Money envelope)
        {
            var recommended = new List<FundingAllocation>();
            var notRecommended = new List<RankedApplication>();
            var committeeDecision = new List<RankedApplication>();

            var remaining = envelope;
            var stopped = false;

            for (var i = 0; i < ranked.Count; i++)
            {
                var application = ranked[i];

                if (stopped)
                {
                    notRecommended.Add(application);
                    continue;
                }

                if (application.AmountRequested <= remaining)
                {
                    recommended.Add(new FundingAllocation(application, application.AmountRequested, isPartial: false));
                    remaining -= application.AmountRequested;
                    continue;
                }

                // This application does not fit. If it is tied with others, the tie now
                // straddles the funding line: some of an indistinguishable group would be
                // funded and some would not. That is a committee decision, and the whole tied
                // group is handed over rather than resolved here.
                var tiedGroup = ranked.Where(r => r.Rank == application.Rank).ToList();

                if (tiedGroup.Count > 1)
                {
                    // Members of the group that already fitted have to be pulled back too,
                    // and their funds released. Leaving them recommended would resolve the tie
                    // by arrival order — the exact arbitrary decision this branch exists to
                    // refuse — and would hand the committee a choice that had already been
                    // half-made for them.
                    var provisional = recommended
                        .Where(a => tiedGroup.Any(t => t.ApplicationId == a.Application.ApplicationId))
                        .ToList();

                    foreach (var allocation in provisional)
                    {
                        remaining += allocation.Amount;
                        recommended.Remove(allocation);
                    }

                    committeeDecision.AddRange(tiedGroup);
                    stopped = true;

                    foreach (var below in ranked.Where(r => r.Rank > application.Rank))
                    {
                        notRecommended.Add(below);
                    }

                    break;
                }

                if (_options.AllowPartialFundingAtCutLine &&
                    remaining.IsPositive &&
                    remaining >= _options.MinimumViableAward)
                {
                    recommended.Add(new FundingAllocation(application, remaining, isPartial: true));
                    remaining = Money.Zero;
                    stopped = !_options.ContinueBelowCutLine;

                    if (stopped)
                    {
                        foreach (var below in ranked.Skip(i + 1))
                        {
                            notRecommended.Add(below);
                        }

                        break;
                    }

                    continue;
                }

                notRecommended.Add(application);

                if (!_options.ContinueBelowCutLine)
                {
                    stopped = true;
                }
            }

            return new FundingRecommendation(
                ranked,
                recommended,
                notRecommended,
                committeeDecision,
                envelope,
                envelope - remaining);
        }

        private int CompareByTieBreaks(RankingCandidate left, RankingCandidate right)
        {
            foreach (var tieBreak in _options.TieBreaks)
            {
                var comparison = Compare(tieBreak, left, right);

                if (comparison != 0)
                {
                    return comparison;
                }
            }

            return 0;
        }

        private static int Compare(TieBreak tieBreak, RankingCandidate left, RankingCandidate right)
        {
            switch (tieBreak)
            {
                case TieBreak.LowerAmountRequested:
                    return left.AmountRequested.CompareTo(right.AmountRequested);

                case TieBreak.HigherPriorityCriterion:
                    // A candidate without a priority criterion score cannot be separated on
                    // it. Treating the absence as a low score would penalise a data gap.
                    if (!left.PriorityCriterionScore.HasValue || !right.PriorityCriterionScore.HasValue)
                    {
                        return 0;
                    }

                    return right.PriorityCriterionScore.Value.CompareTo(left.PriorityCriterionScore.Value);

                case TieBreak.LowerReviewerDispersion:
                    return left.ReviewerDispersion.CompareTo(right.ReviewerDispersion);

                case TieBreak.EarlierSubmission:
                    if (!left.SubmittedOn.HasValue || !right.SubmittedOn.HasValue)
                    {
                        return 0;
                    }

                    return left.SubmittedOn.Value.CompareTo(right.SubmittedOn.Value);

                default:
                    return 0;
            }
        }

        private bool AreIndistinguishable(RankingCandidate left, RankingCandidate right) =>
            left.Score == right.Score && CompareByTieBreaks(left, right) == 0;

        private IReadOnlyList<TieBreak> TieBreaksThatSeparated(RankingCandidate? previous, RankingCandidate current)
        {
            if (previous is null || previous.Score != current.Score)
            {
                return Array.Empty<TieBreak>();
            }

            var applied = new List<TieBreak>();

            foreach (var tieBreak in _options.TieBreaks)
            {
                applied.Add(tieBreak);

                if (Compare(tieBreak, previous, current) != 0)
                {
                    break;
                }
            }

            return applied;
        }
    }
}
