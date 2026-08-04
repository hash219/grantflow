using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Identifiers;

namespace GrantFlow.Domain.Applications
{
    /// <summary>
    /// A researcher: an applicant, a co-applicant, or a peer reviewer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One type rather than three. The same individual routinely applies to one competition
    /// while reviewing for another, and modelling them as separate entities creates two
    /// problems that are painful to fix later: the conflict of interest engine cannot tell
    /// that the reviewer and the applicant are the same person, and the individual has to
    /// maintain their profile twice.
    /// </para>
    /// <para>
    /// This type carries personal information. It never appears in telemetry, log messages
    /// or exception text — see the logging rules in the coding standards.
    /// </para>
    /// </remarks>
    public sealed class Person
    {
        private readonly List<Guid> _activeAwardIds;

        /// <summary>Creates a person.</summary>
        public Person(
            Guid id,
            string familyName,
            string givenName,
            Guid institutionId,
            AcademicPosition position,
            OrcidId orcid = default,
            DateTime? appointmentEndsOn = null,
            IEnumerable<Guid>? activeAwardIds = null)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("A person identifier is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(familyName))
            {
                throw new ArgumentException("A family name is required.", nameof(familyName));
            }

            Id = id;
            FamilyName = familyName.Trim();
            GivenName = (givenName ?? string.Empty).Trim();
            InstitutionId = institutionId;
            Position = position;
            Orcid = orcid;
            AppointmentEndsOn = appointmentEndsOn;
            _activeAwardIds = activeAwardIds?.ToList() ?? new List<Guid>();
        }

        /// <summary>Unique identifier.</summary>
        public Guid Id { get; }

        /// <summary>Family name.</summary>
        public string FamilyName { get; }

        /// <summary>Given name.</summary>
        public string GivenName { get; }

        /// <summary>Display name in the conventional order.</summary>
        public string DisplayName =>
            string.IsNullOrEmpty(GivenName) ? FamilyName : GivenName + " " + FamilyName;

        /// <summary>The institution at which this person holds their appointment.</summary>
        public Guid InstitutionId { get; }

        /// <summary>The academic appointment held.</summary>
        public AcademicPosition Position { get; }

        /// <summary>The person's ORCID iD, where they have supplied one.</summary>
        public OrcidId Orcid { get; }

        /// <summary>Date the appointment ends, where it is term-limited.</summary>
        public DateTime? AppointmentEndsOn { get; }

        /// <summary>Awards on which this person is currently a principal investigator.</summary>
        public IReadOnlyList<Guid> ActiveAwardIds => _activeAwardIds;

        /// <summary>
        /// True when the appointment held permits holding a grant as principal investigator.
        /// </summary>
        /// <remarks>
        /// Trainee appointments — graduate students, postdoctoral fellows, research
        /// associates without an independent appointment — may participate as personnel but
        /// cannot hold the grant. This is the most common eligibility screen-out.
        /// </remarks>
        public bool CanHoldGrantAsPrincipal =>
            Position == AcademicPosition.FullProfessor ||
            Position == AcademicPosition.AssociateProfessor ||
            Position == AcademicPosition.AssistantProfessor ||
            Position == AcademicPosition.Emeritus;

        /// <summary>
        /// True when the appointment covers the whole of the supplied period.
        /// </summary>
        public bool AppointmentCovers(DateTime periodEnd) =>
            !AppointmentEndsOn.HasValue || AppointmentEndsOn.Value.Date >= periodEnd.Date;

        /// <inheritdoc />
        public override string ToString() => DisplayName;
    }
}
