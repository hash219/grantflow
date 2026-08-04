using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Applications
{
    /// <summary>
    /// A request for funding submitted to a competition.
    /// </summary>
    /// <remarks>
    /// The aggregate the whole solution turns on. Everything downstream — screening, review
    /// assignment, ranking, award, payment — is derived from this and the decisions recorded
    /// against it.
    /// </remarks>
    public sealed class Application
    {
        private readonly List<Person> _coApplicants;

        /// <summary>Creates an application.</summary>
        public Application(
            Guid id,
            string referenceNumber,
            Guid competitionId,
            Person principalInvestigator,
            Guid administeringInstitutionId,
            LocalizedText title,
            BudgetRequest budget,
            DateTime proposedStartDate,
            int durationYears,
            ApplicationStatus status = ApplicationStatus.Draft,
            IEnumerable<Person>? coApplicants = null,
            LocalizedText? publicSummary = null,
            DateTime? submittedOn = null,
            bool isEndorsedByInstitution = false,
            CertificationRequirement requiredCertifications = CertificationRequirement.None,
            CertificationRequirement heldCertifications = CertificationRequirement.None)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("An application identifier is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(referenceNumber))
            {
                throw new ArgumentException("A reference number is required.", nameof(referenceNumber));
            }

            Id = id;
            ReferenceNumber = referenceNumber.Trim().ToUpperInvariant();
            CompetitionId = competitionId;
            PrincipalInvestigator = principalInvestigator
                ?? throw new ArgumentNullException(nameof(principalInvestigator));
            AdministeringInstitutionId = administeringInstitutionId;
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Budget = budget ?? throw new ArgumentNullException(nameof(budget));
            ProposedStartDate = proposedStartDate;
            DurationYears = durationYears;
            Status = status;
            _coApplicants = coApplicants?.Where(p => p != null).ToList() ?? new List<Person>();
            PublicSummary = publicSummary;
            SubmittedOn = submittedOn;
            IsEndorsedByInstitution = isEndorsedByInstitution;
            RequiredCertifications = requiredCertifications;
            HeldCertifications = heldCertifications;
        }

        /// <summary>Unique identifier.</summary>
        public Guid Id { get; }

        /// <summary>The reference the applicant quotes in correspondence.</summary>
        public string ReferenceNumber { get; }

        /// <summary>The competition this application was submitted to.</summary>
        public Guid CompetitionId { get; }

        /// <summary>The researcher who will hold the grant.</summary>
        public Person PrincipalInvestigator { get; }

        /// <summary>Other named researchers on the application.</summary>
        public IReadOnlyList<Person> CoApplicants => _coApplicants;

        /// <summary>The institution that will administer the funds.</summary>
        public Guid AdministeringInstitutionId { get; }

        /// <summary>The project title in both official languages.</summary>
        public LocalizedText Title { get; }

        /// <summary>The summary published if the application is funded.</summary>
        public LocalizedText? PublicSummary { get; }

        /// <summary>The requested costs.</summary>
        public BudgetRequest Budget { get; }

        /// <summary>The date the applicant proposes to begin work.</summary>
        public DateTime ProposedStartDate { get; }

        /// <summary>The stated project duration, in whole years.</summary>
        public int DurationYears { get; }

        /// <summary>The last day of the proposed project period.</summary>
        public DateTime ProposedEndDate => ProposedStartDate.AddYears(DurationYears).AddDays(-1);

        /// <summary>Where the application sits in its lifecycle.</summary>
        public ApplicationStatus Status { get; }

        /// <summary>When the application was submitted, once it has been.</summary>
        public DateTime? SubmittedOn { get; }

        /// <summary>Whether the administering institution has endorsed the application.</summary>
        public bool IsEndorsedByInstitution { get; }

        /// <summary>Certifications the proposed research triggers.</summary>
        public CertificationRequirement RequiredCertifications { get; }

        /// <summary>Certifications currently on file.</summary>
        public CertificationRequirement HeldCertifications { get; }

        /// <summary>Certifications that are required but not yet held.</summary>
        public CertificationRequirement OutstandingCertifications =>
            RequiredCertifications & ~HeldCertifications;

        /// <summary>True when every triggered certification is on file.</summary>
        public bool AllCertificationsHeld => OutstandingCertifications == CertificationRequirement.None;

        /// <summary>Everyone named on the application, principal investigator first.</summary>
        public IReadOnlyList<Person> AllParticipants
        {
            get
            {
                var everyone = new List<Person>(_coApplicants.Count + 1) { PrincipalInvestigator };
                everyone.AddRange(_coApplicants);
                return everyone;
            }
        }

        /// <summary>Identifiers of everyone named on the application.</summary>
        public IReadOnlyCollection<Guid> AllParticipantIds =>
            AllParticipants.Select(p => p.Id).Distinct().ToList();

        /// <summary>True when the application has left the applicant's hands.</summary>
        public bool IsSubmitted => Status != ApplicationStatus.Draft && SubmittedOn.HasValue;

        /// <summary>True when no further decisions will be recorded against this application.</summary>
        public bool IsTerminal =>
            Status == ApplicationStatus.Awarded ||
            Status == ApplicationStatus.NotFunded ||
            Status == ApplicationStatus.Ineligible ||
            Status == ApplicationStatus.Withdrawn;

        /// <inheritdoc />
        public override string ToString() => $"{ReferenceNumber} — {Title.English}";
    }
}
