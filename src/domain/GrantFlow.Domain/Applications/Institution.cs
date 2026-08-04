using System;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Identifiers;

namespace GrantFlow.Domain.Applications
{
    /// <summary>
    /// An organisation that may administer grant funds on behalf of a researcher.
    /// </summary>
    /// <remarks>
    /// Funds are paid to the institution, not the researcher. Institutional eligibility is
    /// therefore a payment precondition as well as an application precondition, and it can
    /// lapse or be suspended between submission and award — which is why eligibility is
    /// evaluated against a date rather than read as a static flag.
    /// </remarks>
    public sealed class Institution
    {
        /// <summary>Creates an institution.</summary>
        public Institution(
            Guid id,
            LocalizedText name,
            InstitutionEligibilityStatus status,
            BusinessNumber businessNumber = default,
            DateTime? eligibilityExpiresOn = null,
            string? provinceOrTerritory = null,
            Guid? parentInstitutionId = null)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException("An institution identifier is required.", nameof(id));
            }

            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Status = status;
            BusinessNumber = businessNumber;
            EligibilityExpiresOn = eligibilityExpiresOn;
            ProvinceOrTerritory = provinceOrTerritory;
            ParentInstitutionId = parentInstitutionId;
        }

        /// <summary>Unique identifier.</summary>
        public Guid Id { get; }

        /// <summary>The institution's name in both official languages.</summary>
        public LocalizedText Name { get; }

        /// <summary>Current eligibility to administer funds.</summary>
        public InstitutionEligibilityStatus Status { get; }

        /// <summary>Business Number used for payment. Required before funds are released.</summary>
        public BusinessNumber BusinessNumber { get; }

        /// <summary>Date on which recognition lapses, when time-limited.</summary>
        public DateTime? EligibilityExpiresOn { get; }

        /// <summary>Province or territory, used for reporting on regional distribution.</summary>
        public string? ProvinceOrTerritory { get; }

        /// <summary>
        /// Parent organisation, where this institution is an affiliated hospital, campus or
        /// research institute.
        /// </summary>
        /// <remarks>
        /// This relationship drives conflict of interest detection. A reviewer at an
        /// affiliated research institute and an applicant at the parent university are, for
        /// review purposes, colleagues — even though the institution identifiers differ.
        /// Treating them as unrelated is the single most common conflict of interest miss.
        /// </remarks>
        public Guid? ParentInstitutionId { get; }

        /// <summary>True when this institution sits under a parent organisation.</summary>
        public bool IsAffiliate => ParentInstitutionId.HasValue;

        /// <summary>
        /// Determines whether the institution may administer funds on the supplied date.
        /// </summary>
        public bool IsEligibleOn(DateTime date)
        {
            if (Status == InstitutionEligibilityStatus.Ineligible ||
                Status == InstitutionEligibilityStatus.Suspended)
            {
                return false;
            }

            return !EligibilityExpiresOn.HasValue || EligibilityExpiresOn.Value.Date >= date.Date;
        }

        /// <summary>
        /// Returns the identifier used when comparing two people's institutional affiliation:
        /// the parent organisation where one exists, otherwise the institution itself.
        /// </summary>
        public Guid AffiliationGroupId => ParentInstitutionId ?? Id;

        /// <inheritdoc />
        public override string ToString() => Name.English;
    }
}
