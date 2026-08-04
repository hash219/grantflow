namespace GrantFlow.Plugins.Mapping
{
    /// <summary>
    /// Every Dataverse logical name this assembly uses, in one place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Logical names are strings the compiler cannot check. Scattered through thirty files
    /// they become undiscoverable: renaming a column means a text search and a prayer, and a
    /// typo compiles cleanly and fails at runtime on a record that happens to exercise that
    /// path.
    /// </para>
    /// <para>
    /// Centralising them makes the solution's data contract greppable, makes a schema change
    /// a single reviewable diff, and gives the mapping layer one obvious place to look.
    /// Early-bound generated classes solve this too, at the cost of a large generated file
    /// that has to be regenerated in step with the solution; this is the lighter option and
    /// the one that stays readable.
    /// </para>
    /// </remarks>
    internal static class Schema
    {
        internal static class Application
        {
            internal const string EntityName = "grf_application";

            internal const string Id = "grf_applicationid";
            internal const string ReferenceNumber = "grf_referencenumber";
            internal const string Competition = "grf_competitionid";
            internal const string PrincipalInvestigator = "grf_principalinvestigatorid";
            internal const string AdministeringInstitution = "grf_administeringinstitutionid";
            internal const string TitleEnglish = "grf_titleen";
            internal const string TitleFrench = "grf_titlefr";
            internal const string PublicSummaryEnglish = "grf_publicsummaryen";
            internal const string PublicSummaryFrench = "grf_publicsummaryfr";
            internal const string ProposedStartDate = "grf_proposedstartdate";
            internal const string DurationYears = "grf_durationyears";
            internal const string Status = "grf_statuscode";
            internal const string SubmittedOn = "grf_submittedon";
            internal const string IsEndorsed = "grf_isendorsedbyinstitution";
            internal const string RequiredCertifications = "grf_requiredcertifications";
            internal const string HeldCertifications = "grf_heldcertifications";
            internal const string EligibilityOutcome = "grf_eligibilityoutcome";
            internal const string EligibilityCheckedOn = "grf_eligibilitycheckedon";
        }

        internal static class BudgetLine
        {
            internal const string EntityName = "grf_budgetline";

            internal const string Id = "grf_budgetlineid";
            internal const string Application = "grf_applicationid";
            internal const string Category = "grf_category";
            internal const string ProjectYear = "grf_projectyear";
            internal const string Amount = "grf_amount";
            internal const string Justification = "grf_justification";
        }

        internal static class CoApplicant
        {
            internal const string EntityName = "grf_coapplicant";

            internal const string Id = "grf_coapplicantid";
            internal const string Application = "grf_applicationid";
            internal const string Researcher = "grf_researcherid";
        }

        internal static class Competition
        {
            internal const string EntityName = "grf_competition";

            internal const string Id = "grf_competitionid";
            internal const string Code = "grf_code";
            internal const string TitleEnglish = "grf_titleen";
            internal const string TitleFrench = "grf_titlefr";
            internal const string OpensOn = "grf_opanson";
            internal const string ClosesOn = "grf_closeson";
            internal const string BudgetEnvelope = "grf_budgetenvelope";
            internal const string MaximumRequest = "grf_maximumrequest";
            internal const string MinimumDurationYears = "grf_minimumdurationyears";
            internal const string MaximumDurationYears = "grf_maximumdurationyears";
            internal const string MaximumCoApplicants = "grf_maximumcoapplicants";
            internal const string MaximumConcurrentAwards = "grf_maximumconcurrentawards";
            internal const string RequiresOrcid = "grf_requiresorcid";
            internal const string RequiresEndorsement = "grf_requiresendorsement";
            internal const string RequiresBilingualSummary = "grf_requiresbilingualsummary";
            internal const string TravelCapPercentage = "grf_travelcappercentage";
            internal const string EquipmentThreshold = "grf_equipmentthreshold";
            internal const string AllowsPartialFunding = "grf_allowspartialfunding";
            internal const string EarliestStartDate = "grf_earlieststartdate";
            internal const string LatestStartDate = "grf_lateststartdate";
        }

        internal static class Researcher
        {
            internal const string EntityName = "contact";

            internal const string Id = "contactid";
            internal const string FamilyName = "lastname";
            internal const string GivenName = "firstname";
            internal const string Institution = "grf_institutionid";
            internal const string Position = "grf_academicposition";
            internal const string Orcid = "grf_orcid";
            internal const string AppointmentEndsOn = "grf_appointmentendson";
        }

        internal static class Institution
        {
            internal const string EntityName = "account";

            internal const string Id = "accountid";
            internal const string NameEnglish = "grf_nameen";
            internal const string NameFrench = "grf_namefr";
            internal const string EligibilityStatus = "grf_eligibilitystatus";
            internal const string BusinessNumber = "grf_businessnumber";
            internal const string EligibilityExpiresOn = "grf_eligibilityexpireson";
            internal const string ProvinceOrTerritory = "grf_provinceorterritory";
            internal const string ParentInstitution = "parentaccountid";
        }

        internal static class Award
        {
            internal const string EntityName = "grf_award";

            internal const string Id = "grf_awardid";
            internal const string ReferenceNumber = "grf_referencenumber";
            internal const string Application = "grf_applicationid";
            internal const string Institution = "grf_institutionid";
            internal const string TotalAmount = "grf_totalamount";
            internal const string StartDate = "grf_startdate";
            internal const string EndDate = "grf_enddate";
            internal const string HoldbackPercentage = "grf_holdbackpercentage";
            internal const string InstalmentFrequency = "grf_instalmentfrequency";
        }

        internal static class Instalment
        {
            internal const string EntityName = "grf_instalment";

            internal const string Id = "grf_instalmentid";
            internal const string Award = "grf_awardid";
            internal const string Sequence = "grf_sequence";
            internal const string FiscalYear = "grf_fiscalyear";
            internal const string ScheduledOn = "grf_scheduledon";
            internal const string Amount = "grf_amount";
            internal const string IsHoldback = "grf_isholdback";
            internal const string Status = "grf_statuscode";
        }
    }
}
