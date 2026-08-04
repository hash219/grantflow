using System;
using System.Collections.Generic;
using System.Linq;

namespace GrantFlow.Domain.PeerReview
{
    /// <summary>
    /// The kinds of professional or personal connection that can compromise a review.
    /// </summary>
    public enum RelationshipKind
    {
        /// <summary>The two have published together.</summary>
        CoAuthorship = 0,

        /// <summary>One supervised the other's graduate or postdoctoral training.</summary>
        Supervision = 1,

        /// <summary>The two have held a grant together.</summary>
        CoInvestigator = 2,

        /// <summary>A family relationship, or a close personal one.</summary>
        FamilyOrPersonal = 3,

        /// <summary>A shared financial interest — a company, a patent, a licensing agreement.</summary>
        CommercialInterest = 4,

        /// <summary>A formal mentoring relationship outside of supervision.</summary>
        Mentorship = 5,

        /// <summary>
        /// A documented dispute — a scientific controversy, a complaint, an allegation.
        /// </summary>
        /// <remarks>
        /// A negative relationship is as disqualifying as a positive one and is much more
        /// often overlooked. Conflict of interest processes that only look for closeness
        /// miss the reviewer with a reason to be unfair in the other direction.
        /// </remarks>
        Adversarial = 6
    }

    /// <summary>
    /// A recorded connection between two people.
    /// </summary>
    /// <remarks>
    /// Relationships are undirected. Whether A supervised B or B supervised A does not
    /// change whether either may review the other, and storing direction would create two
    /// records to keep in step where one will do.
    /// </remarks>
    public sealed class Relationship
    {
        /// <summary>Creates a relationship.</summary>
        /// <param name="personA">One party.</param>
        /// <param name="personB">The other party.</param>
        /// <param name="kind">The nature of the connection.</param>
        /// <param name="mostRecentOn">
        /// When the relationship was last active. Null means unknown — which is treated as
        /// current, because the safe assumption about an undated connection is that it still
        /// matters.
        /// </param>
        /// <param name="detail">Free-text evidence recorded for the audit trail.</param>
        public Relationship(
            Guid personA,
            Guid personB,
            RelationshipKind kind,
            DateTime? mostRecentOn = null,
            string? detail = null)
        {
            if (personA == Guid.Empty || personB == Guid.Empty)
            {
                throw new ArgumentException("Both parties to a relationship are required.");
            }

            if (personA == personB)
            {
                throw new ArgumentException("A relationship must be between two different people.");
            }

            PersonA = personA;
            PersonB = personB;
            Kind = kind;
            MostRecentOn = mostRecentOn;
            Detail = string.IsNullOrWhiteSpace(detail) ? null : detail!.Trim();
        }

        /// <summary>One party.</summary>
        public Guid PersonA { get; }

        /// <summary>The other party.</summary>
        public Guid PersonB { get; }

        /// <summary>The nature of the connection.</summary>
        public RelationshipKind Kind { get; }

        /// <summary>When the relationship was last active, where that is known.</summary>
        public DateTime? MostRecentOn { get; }

        /// <summary>Evidence recorded for audit.</summary>
        public string? Detail { get; }

        /// <summary>
        /// Whether this relationship falls inside a lookback window ending on the assessment
        /// date.
        /// </summary>
        /// <remarks>
        /// An undated relationship returns true. Treating unknown as expired would let
        /// incomplete data quietly clear a reviewer, which is the wrong direction for an
        /// integrity control to fail in.
        /// </remarks>
        public bool IsWithin(int years, DateTime assessedOn)
        {
            if (!MostRecentOn.HasValue)
            {
                return true;
            }

            return MostRecentOn.Value.Date > assessedOn.Date.AddYears(-years);
        }

        /// <summary>Whether this relationship involves the given person.</summary>
        public bool Involves(Guid personId) => PersonA == personId || PersonB == personId;

        /// <summary>Returns the other party to this relationship.</summary>
        public Guid Other(Guid personId) =>
            PersonA == personId ? PersonB
            : PersonB == personId ? PersonA
            : throw new ArgumentException("That person is not party to this relationship.", nameof(personId));

        /// <inheritdoc />
        public override string ToString() =>
            $"{Kind} ({MostRecentOn?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "undated"})";
    }

    /// <summary>
    /// An indexed set of relationships, queryable by pair.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Assigning reviewers is a many-to-many problem: a committee of twenty reviewers
    /// against three hundred applications, each naming several people, is on the order of
    /// tens of thousands of pair checks per round. A linear scan of the relationship list
    /// for each of those is what turns reviewer assignment into an overnight job.
    /// </para>
    /// <para>
    /// The graph is built once per assignment round and indexed by unordered pair, so each
    /// check is a dictionary lookup.
    /// </para>
    /// </remarks>
    public sealed class RelationshipGraph
    {
        private static readonly IReadOnlyList<Relationship> None = Array.Empty<Relationship>();

        private readonly Dictionary<(Guid, Guid), List<Relationship>> _byPair;

        /// <summary>Builds a graph from a set of relationships.</summary>
        public RelationshipGraph(IEnumerable<Relationship>? relationships = null)
        {
            _byPair = new Dictionary<(Guid, Guid), List<Relationship>>();

            if (relationships is null)
            {
                return;
            }

            foreach (var relationship in relationships)
            {
                if (relationship is null)
                {
                    continue;
                }

                var key = KeyFor(relationship.PersonA, relationship.PersonB);

                if (!_byPair.TryGetValue(key, out var list))
                {
                    list = new List<Relationship>(1);
                    _byPair[key] = list;
                }

                list.Add(relationship);
            }
        }

        /// <summary>An empty graph.</summary>
        public static RelationshipGraph Empty => new RelationshipGraph();

        /// <summary>The number of distinct pairs holding at least one relationship.</summary>
        public int PairCount => _byPair.Count;

        /// <summary>The total number of relationships held.</summary>
        public int RelationshipCount => _byPair.Values.Sum(v => v.Count);

        /// <summary>Every relationship recorded between two people.</summary>
        public IReadOnlyList<Relationship> Between(Guid personA, Guid personB) =>
            _byPair.TryGetValue(KeyFor(personA, personB), out var list) ? list : None;

        /// <summary>Every relationship of a given kind between two people.</summary>
        public IReadOnlyList<Relationship> Between(Guid personA, Guid personB, RelationshipKind kind) =>
            Between(personA, personB).Where(r => r.Kind == kind).ToList();

        /// <summary>Whether any relationship of the given kind exists between two people.</summary>
        public bool HasAny(Guid personA, Guid personB, RelationshipKind kind) =>
            Between(personA, personB).Any(r => r.Kind == kind);

        // Ordering the pair makes the lookup direction-independent, so callers never have to
        // remember which way round to ask.
        private static (Guid, Guid) KeyFor(Guid a, Guid b) =>
            a.CompareTo(b) <= 0 ? (a, b) : (b, a);
    }
}
