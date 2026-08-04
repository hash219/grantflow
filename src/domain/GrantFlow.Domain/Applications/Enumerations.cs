using System;

namespace GrantFlow.Domain.Applications
{
    /// <summary>Where an application sits in its lifecycle.</summary>
    /// <remarks>
    /// Values are explicit and stable because they are persisted as Dataverse choice values
    /// and appear in saved views, business rules and reports. Renumbering a choice after
    /// release silently reinterprets historical records.
    /// </remarks>
    public enum ApplicationStatus
    {
        /// <summary>Being prepared by the applicant. Not visible to programme staff.</summary>
        Draft = 100_000_000,

        /// <summary>Submitted by the applicant, awaiting institutional endorsement.</summary>
        AwaitingEndorsement = 100_000_001,

        /// <summary>Endorsed by the institution and formally received.</summary>
        Submitted = 100_000_002,

        /// <summary>Under administrative eligibility screening by programme staff.</summary>
        UnderScreening = 100_000_003,

        /// <summary>Screened out before peer review. Terminal.</summary>
        Ineligible = 100_000_004,

        /// <summary>Assigned to reviewers and under merit assessment.</summary>
        UnderReview = 100_000_005,

        /// <summary>Reviewed and ranked, awaiting a funding decision.</summary>
        Ranked = 100_000_006,

        /// <summary>Approved for funding. Terminal.</summary>
        Awarded = 100_000_007,

        /// <summary>Meritorious but below the funding cut-line. Terminal.</summary>
        NotFunded = 100_000_008,

        /// <summary>Withdrawn by the applicant. Terminal.</summary>
        Withdrawn = 100_000_009
    }

    /// <summary>The academic appointment held by an applicant.</summary>
    public enum AcademicPosition
    {
        /// <summary>Not stated.</summary>
        Unspecified = 100_000_000,

        /// <summary>Full professor.</summary>
        FullProfessor = 100_000_001,

        /// <summary>Associate professor.</summary>
        AssociateProfessor = 100_000_002,

        /// <summary>Assistant professor.</summary>
        AssistantProfessor = 100_000_003,

        /// <summary>Adjunct or clinical appointment.</summary>
        Adjunct = 100_000_004,

        /// <summary>Emeritus appointment.</summary>
        Emeritus = 100_000_005,

        /// <summary>Postdoctoral fellow.</summary>
        PostdoctoralFellow = 100_000_006,

        /// <summary>Research associate or scientist without an independent appointment.</summary>
        ResearchAssociate = 100_000_007,

        /// <summary>Graduate student.</summary>
        GraduateStudent = 100_000_008
    }

    /// <summary>Whether an institution may administer funds.</summary>
    public enum InstitutionEligibilityStatus
    {
        /// <summary>Eligible to administer funds.</summary>
        Eligible = 100_000_000,

        /// <summary>Eligible subject to conditions recorded against the institution.</summary>
        ConditionallyEligible = 100_000_001,

        /// <summary>Not recognised as an eligible administering organisation.</summary>
        Ineligible = 100_000_002,

        /// <summary>Eligibility suspended pending resolution of a compliance matter.</summary>
        Suspended = 100_000_003
    }

    /// <summary>Budget categories an application may request against.</summary>
    public enum BudgetCategory
    {
        /// <summary>Salaries and stipends for personnel and trainees.</summary>
        Personnel = 100_000_000,

        /// <summary>Equipment purchases.</summary>
        Equipment = 100_000_001,

        /// <summary>Materials, supplies and consumables.</summary>
        MaterialsAndSupplies = 100_000_002,

        /// <summary>Travel directly related to the research.</summary>
        Travel = 100_000_003,

        /// <summary>Publication, open access and knowledge mobilisation costs.</summary>
        Dissemination = 100_000_004,

        /// <summary>Services purchased from third parties.</summary>
        ContractedServices = 100_000_005,

        /// <summary>Anything not covered above. Always requires a justification.</summary>
        Other = 100_000_006
    }

    /// <summary>Compliance certifications a project may require before funds are released.</summary>
    [Flags]
    public enum CertificationRequirement
    {
        /// <summary>No certification required.</summary>
        None = 0,

        /// <summary>Research involving human participants.</summary>
        HumanParticipants = 1,

        /// <summary>Research involving animals.</summary>
        Animals = 2,

        /// <summary>Research involving biohazardous materials.</summary>
        Biohazards = 4,

        /// <summary>Research subject to environmental assessment.</summary>
        EnvironmentalAssessment = 8
    }
}
