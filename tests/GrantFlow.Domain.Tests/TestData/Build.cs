using System;
using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Identifiers;
using GrantFlow.Domain.Programs;

namespace GrantFlow.Domain.Tests.TestData
{
    /// <summary>
    /// Builders for domain objects, so that a test states only what it is about.
    /// </summary>
    /// <remarks>
    /// A test that constructs a fully specified <c>Application</c> inline buries the one
    /// field it actually cares about in twelve lines of scaffolding, and every future change
    /// to a constructor touches every test. Named optional parameters keep the signal
    /// visible: <c>Build.Application(durationYears: 7)</c> says what the test is about.
    /// </remarks>
    internal static class Build
    {
        /// <summary>A known-valid ORCID iD, check digit included.</summary>
        public const string ValidOrcid = "0000-0002-1825-0097";

        /// <summary>A Business Number whose Luhn check digit is correct.</summary>
        public const string ValidBusinessNumber = "123456782";

        /// <summary>Produces a readable, deterministic identifier from a small integer.</summary>
        public static Guid Id(int seed) =>
            new Guid($"00000000-0000-0000-0000-{seed:D12}");

        /// <summary>Bilingual text, with the French marked so a mix-up is visible in a failure.</summary>
        public static LocalizedText Text(string english) =>
            LocalizedText.Create(english, "fr:" + english);

        public static Institution Institution(
            int id = 1,
            string name = "University of Testing",
            InstitutionEligibilityStatus status = InstitutionEligibilityStatus.Eligible,
            string? businessNumber = ValidBusinessNumber,
            DateTime? eligibilityExpiresOn = null,
            int? parentId = null) =>
            new Institution(
                Id(id),
                Text(name),
                status,
                businessNumber is null ? default : BusinessNumber.Parse(businessNumber),
                eligibilityExpiresOn,
                "ON",
                parentId.HasValue ? Id(parentId.Value) : null);

        public static Person Person(
            int id = 10,
            int institutionId = 1,
            AcademicPosition position = AcademicPosition.AssociateProfessor,
            string familyName = "Tremblay",
            string givenName = "Alex",
            string? orcid = ValidOrcid,
            DateTime? appointmentEndsOn = null,
            IEnumerable<int>? activeAwards = null) =>
            new Person(
                Id(id),
                familyName,
                givenName,
                Id(institutionId),
                position,
                orcid is null ? default : OrcidId.Parse(orcid),
                appointmentEndsOn,
                activeAwards?.Select(Id));

        public static EligibilityPolicy Policy(
            decimal maximumRequest = 500_000m,
            int minimumDurationYears = 1,
            int maximumDurationYears = 5,
            int maximumCoApplicants = 10,
            int maximumConcurrentAwards = 1,
            bool requiresOrcid = true,
            bool requiresEndorsement = true,
            bool requiresBilingualSummary = true,
            decimal travelCapPercentage = 20m,
            decimal equipmentThreshold = 5_000m,
            bool allowsPartialFunding = false) =>
            new EligibilityPolicy(
                Money.FromDollars(maximumRequest),
                minimumDurationYears,
                maximumDurationYears,
                maximumCoApplicants,
                maximumConcurrentAwards,
                requiresOrcid,
                requiresEndorsement,
                requiresBilingualSummary,
                travelCapPercentage,
                Money.FromDollars(equipmentThreshold),
                allowsPartialFunding);

        public static Competition Competition(
            int id = 100,
            string code = "TEST-2026",
            DateTime? opensOn = null,
            DateTime? closesOn = null,
            decimal envelope = 5_000_000m,
            EligibilityPolicy? policy = null,
            DateTime? earliestStart = null,
            DateTime? latestStart = null) =>
            new Competition(
                Id(id),
                code,
                Text("Test Competition"),
                opensOn ?? new DateTime(2026, 1, 1),
                closesOn ?? new DateTime(2026, 6, 30),
                Money.FromDollars(envelope),
                policy ?? Policy(),
                earliestStart,
                latestStart);

        /// <summary>Builds a budget from tuples of (category, project year, amount).</summary>
        public static BudgetRequest Budget(params (BudgetCategory Category, int Year, decimal Amount)[] lines) =>
            new BudgetRequest(lines.Select(l =>
                new BudgetLine(l.Category, l.Year, Money.FromDollars(l.Amount))));

        /// <summary>Builds an even budget of <paramref name="perYear"/> across <paramref name="years"/>.</summary>
        public static BudgetRequest EvenBudget(int years = 3, decimal perYear = 50_000m) =>
            new BudgetRequest(Enumerable.Range(1, years).Select(year =>
                new BudgetLine(BudgetCategory.Personnel, year, Money.FromDollars(perYear))));

        public static Application Application(
            int id = 1_000,
            int competitionId = 100,
            Person? principal = null,
            int institutionId = 1,
            BudgetRequest? budget = null,
            DateTime? startDate = null,
            int durationYears = 3,
            ApplicationStatus status = ApplicationStatus.Submitted,
            IEnumerable<Person>? coApplicants = null,
            bool withPublicSummary = true,
            DateTime? submittedOn = null,
            bool endorsed = true,
            CertificationRequirement required = CertificationRequirement.None,
            CertificationRequirement held = CertificationRequirement.None) =>
            new Application(
                Id(id),
                $"APP-{id}",
                Id(competitionId),
                principal ?? Person(),
                Id(institutionId),
                Text("A Study of Testing"),
                budget ?? EvenBudget(durationYears),
                startDate ?? new DateTime(2026, 9, 1),
                durationYears,
                status,
                coApplicants,
                withPublicSummary ? Text("A plain-language summary.") : null,
                submittedOn ?? new DateTime(2026, 6, 1),
                endorsed,
                required,
                held);
    }
}
