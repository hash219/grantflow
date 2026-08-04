using System;
using System.Collections.Generic;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Identifiers;
using GrantFlow.Domain.Programs;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

// Both namespaces define a Money type: the SDK's attribute wrapper and the domain's value
// object. Aliasing makes every use site say which one it means, rather than depending on
// using-directive order.
using DomainMoney = GrantFlow.Domain.Common.Money;
using SdkMoney = Microsoft.Xrm.Sdk.Money;

namespace GrantFlow.Plugins.Mapping
{
    /// <summary>
    /// Reads Dataverse records and hands back domain objects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// All the querying in one place, and none of the deciding. Everything below is
    /// translation: retrieve, shape, convert, return. No rule in this file, no branch that
    /// changes an outcome.
    /// </para>
    /// <para>
    /// That separation is the whole point of the architecture. It is also what makes this
    /// file the only part of the eligibility path that needs an organisation to exercise —
    /// the rules themselves are covered by three and a half thousand tests that run in a
    /// quarter of a second.
    /// </para>
    /// </remarks>
    internal sealed class ApplicationRepository
    {
        private readonly IOrganizationService _service;
        private readonly DateTime _asOf;

        /// <summary>Creates a repository.</summary>
        /// <param name="service">The organisation service to query through.</param>
        /// <param name="asOf">
        /// The date queries are evaluated against, supplied by the caller from the platform's
        /// operation timestamp. The repository does not read the clock, for the same reason
        /// the rules do not: a value that changes between two reads of the same transaction
        /// cannot be reasoned about or reproduced.
        /// </param>
        internal ApplicationRepository(IOrganizationService service, DateTime asOf)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _asOf = asOf;
        }

        /// <summary>Loads an application and everything the eligibility rules need from it.</summary>
        internal Application GetApplication(Guid applicationId, Entity target, Entity? preImage)
        {
            // Merged view first: on Update the target holds only what changed, so a rule
            // reading an untouched column from the target alone would evaluate against null.
            var record = Merge(target, preImage);

            var principalRef = record.GetAttributeValue<EntityReference>(Schema.Application.PrincipalInvestigator);
            var institutionRef = record.GetAttributeValue<EntityReference>(Schema.Application.AdministeringInstitution);
            var competitionRef = record.GetAttributeValue<EntityReference>(Schema.Application.Competition);

            return new Application(
                applicationId,
                record.GetAttributeValue<string>(Schema.Application.ReferenceNumber) ?? applicationId.ToString("D"),
                competitionRef?.Id ?? Guid.Empty,
                GetResearcher(principalRef?.Id ?? Guid.Empty),
                institutionRef?.Id ?? Guid.Empty,
                ReadLocalized(
                    record, Schema.Application.TitleEnglish, Schema.Application.TitleFrench)
                    ?? LocalizedText.SystemText("(untitled)"),
                GetBudget(applicationId),
                record.GetAttributeValue<DateTime?>(Schema.Application.ProposedStartDate) ?? DateTime.MinValue,
                record.GetAttributeValue<int>(Schema.Application.DurationYears),
                ReadStatus(record),
                GetCoApplicants(applicationId),
                ReadLocalized(
                    record, Schema.Application.PublicSummaryEnglish, Schema.Application.PublicSummaryFrench),
                record.GetAttributeValue<DateTime?>(Schema.Application.SubmittedOn),
                record.GetAttributeValue<bool>(Schema.Application.IsEndorsed),
                (CertificationRequirement)record.GetAttributeValue<int>(Schema.Application.RequiredCertifications),
                (CertificationRequirement)record.GetAttributeValue<int>(Schema.Application.HeldCertifications));
        }

        /// <summary>Loads a competition and its policy.</summary>
        internal Competition GetCompetition(Guid competitionId)
        {
            var record = _service.Retrieve(
                Schema.Competition.EntityName,
                competitionId,
                // Named columns, never AllColumns. Retrieving every column on every record
                // moves data nobody reads across the wire and turns a schema addition into an
                // unnoticed performance regression.
                new ColumnSet(
                    Schema.Competition.Code,
                    Schema.Competition.TitleEnglish,
                    Schema.Competition.TitleFrench,
                    Schema.Competition.OpensOn,
                    Schema.Competition.ClosesOn,
                    Schema.Competition.BudgetEnvelope,
                    Schema.Competition.MaximumRequest,
                    Schema.Competition.MinimumDurationYears,
                    Schema.Competition.MaximumDurationYears,
                    Schema.Competition.MaximumCoApplicants,
                    Schema.Competition.MaximumConcurrentAwards,
                    Schema.Competition.RequiresOrcid,
                    Schema.Competition.RequiresEndorsement,
                    Schema.Competition.RequiresBilingualSummary,
                    Schema.Competition.TravelCapPercentage,
                    Schema.Competition.EquipmentThreshold,
                    Schema.Competition.AllowsPartialFunding,
                    Schema.Competition.EarliestStartDate,
                    Schema.Competition.LatestStartDate));

            var policy = new EligibilityPolicy(
                ReadMoney(record, Schema.Competition.MaximumRequest),
                Math.Max(1, record.GetAttributeValue<int>(Schema.Competition.MinimumDurationYears)),
                Math.Max(1, record.GetAttributeValue<int>(Schema.Competition.MaximumDurationYears)),
                record.GetAttributeValue<int>(Schema.Competition.MaximumCoApplicants),
                Math.Max(1, record.GetAttributeValue<int>(Schema.Competition.MaximumConcurrentAwards)),
                record.GetAttributeValue<bool>(Schema.Competition.RequiresOrcid),
                record.GetAttributeValue<bool>(Schema.Competition.RequiresEndorsement),
                record.GetAttributeValue<bool>(Schema.Competition.RequiresBilingualSummary),
                record.GetAttributeValue<decimal>(Schema.Competition.TravelCapPercentage),
                ReadMoney(record, Schema.Competition.EquipmentThreshold),
                record.GetAttributeValue<bool>(Schema.Competition.AllowsPartialFunding));

            return new Competition(
                competitionId,
                record.GetAttributeValue<string>(Schema.Competition.Code) ?? "UNKNOWN",
                ReadLocalized(record, Schema.Competition.TitleEnglish, Schema.Competition.TitleFrench)
                    ?? LocalizedText.SystemText("(untitled competition)"),
                record.GetAttributeValue<DateTime?>(Schema.Competition.OpensOn) ?? DateTime.MinValue,
                record.GetAttributeValue<DateTime?>(Schema.Competition.ClosesOn) ?? DateTime.MaxValue.Date,
                ReadMoney(record, Schema.Competition.BudgetEnvelope),
                policy,
                record.GetAttributeValue<DateTime?>(Schema.Competition.EarliestStartDate),
                record.GetAttributeValue<DateTime?>(Schema.Competition.LatestStartDate));
        }

        /// <summary>Loads an institution.</summary>
        internal Institution GetInstitution(Guid institutionId)
        {
            var record = _service.Retrieve(
                Schema.Institution.EntityName,
                institutionId,
                new ColumnSet(
                    Schema.Institution.NameEnglish,
                    Schema.Institution.NameFrench,
                    Schema.Institution.EligibilityStatus,
                    Schema.Institution.BusinessNumber,
                    Schema.Institution.EligibilityExpiresOn,
                    Schema.Institution.ProvinceOrTerritory,
                    Schema.Institution.ParentInstitution));

            // A malformed or absent Business Number becomes the default value, which ELIG-022
            // then reports as a finding. Throwing here would turn a data-quality issue into an
            // unhandled plugin failure, which is a worse outcome and a harder one to explain.
            var businessNumberText = record.GetAttributeValue<string>(Schema.Institution.BusinessNumber);
            if (!BusinessNumber.TryParse(businessNumberText, out var businessNumber))
            {
                businessNumber = default;
            }

            var parent = record.GetAttributeValue<EntityReference>(Schema.Institution.ParentInstitution);

            return new Institution(
                institutionId,
                ReadLocalized(record, Schema.Institution.NameEnglish, Schema.Institution.NameFrench)
                    ?? LocalizedText.SystemText("(unnamed institution)"),
                (InstitutionEligibilityStatus)ReadOptionSet(
                    record, Schema.Institution.EligibilityStatus, (int)InstitutionEligibilityStatus.Ineligible),
                businessNumber,
                record.GetAttributeValue<DateTime?>(Schema.Institution.EligibilityExpiresOn),
                record.GetAttributeValue<string>(Schema.Institution.ProvinceOrTerritory),
                parent?.Id);
        }

        /// <summary>
        /// Determines whether the researcher already has another live application in the
        /// competition.
        /// </summary>
        /// <remarks>
        /// Retrieves at most one row and no columns beyond the key. The question is "does one
        /// exist", and materialising every matching application to answer it is how a screen
        /// that runs on every save becomes the reason saves are slow.
        /// </remarks>
        internal bool HasAnotherLiveApplication(Guid competitionId, Guid principalId, Guid excludingApplicationId)
        {
            var query = new QueryExpression(Schema.Application.EntityName)
            {
                ColumnSet = new ColumnSet(false),
                TopCount = 1,
                NoLock = true
            };

            query.Criteria.AddCondition(Schema.Application.Competition, ConditionOperator.Equal, competitionId);
            query.Criteria.AddCondition(
                Schema.Application.PrincipalInvestigator, ConditionOperator.Equal, principalId);
            query.Criteria.AddCondition(
                Schema.Application.Id, ConditionOperator.NotEqual, excludingApplicationId);
            query.Criteria.AddCondition(
                Schema.Application.Status,
                ConditionOperator.NotIn,
                (int)ApplicationStatus.Withdrawn,
                (int)ApplicationStatus.Ineligible,
                (int)ApplicationStatus.NotFunded);

            return _service.RetrieveMultiple(query).Entities.Count > 0;
        }

        private Person GetResearcher(Guid researcherId)
        {
            if (researcherId == Guid.Empty)
            {
                throw new InvalidPluginExecutionException(
                    "The application does not name a principal investigator.");
            }

            var record = _service.Retrieve(
                Schema.Researcher.EntityName,
                researcherId,
                new ColumnSet(
                    Schema.Researcher.FamilyName,
                    Schema.Researcher.GivenName,
                    Schema.Researcher.Institution,
                    Schema.Researcher.Position,
                    Schema.Researcher.Orcid,
                    Schema.Researcher.AppointmentEndsOn));

            // Same reasoning as the Business Number: an invalid ORCID is data for ELIG-012 to
            // report, not a reason to fail the operation.
            var orcidText = record.GetAttributeValue<string>(Schema.Researcher.Orcid);
            if (!OrcidId.TryParse(orcidText, out var orcid))
            {
                orcid = default;
            }

            var institution = record.GetAttributeValue<EntityReference>(Schema.Researcher.Institution);

            return new Person(
                researcherId,
                record.GetAttributeValue<string>(Schema.Researcher.FamilyName) ?? "(unknown)",
                record.GetAttributeValue<string>(Schema.Researcher.GivenName),
                institution?.Id ?? Guid.Empty,
                (AcademicPosition)ReadOptionSet(
                    record, Schema.Researcher.Position, (int)AcademicPosition.Unspecified),
                orcid,
                record.GetAttributeValue<DateTime?>(Schema.Researcher.AppointmentEndsOn),
                GetActiveAwardIds(researcherId));
        }

        private List<Guid> GetActiveAwardIds(Guid researcherId)
        {
            var query = new QueryExpression(Schema.Award.EntityName)
            {
                ColumnSet = new ColumnSet(false),
                NoLock = true
            };

            query.Criteria.AddCondition(Schema.Award.EndDate, ConditionOperator.OnOrAfter, _asOf.Date);

            var link = query.AddLink(
                Schema.Application.EntityName, Schema.Award.Application, Schema.Application.Id);
            link.LinkCriteria.AddCondition(
                Schema.Application.PrincipalInvestigator, ConditionOperator.Equal, researcherId);

            var results = _service.RetrieveMultiple(query);
            var ids = new List<Guid>(results.Entities.Count);

            foreach (var entity in results.Entities)
            {
                ids.Add(entity.Id);
            }

            return ids;
        }

        /// <summary>
        /// Loads the co-applicants named on an application.
        /// </summary>
        /// <remarks>
        /// Two queries regardless of team size: one for the links, one for the researchers.
        /// Retrieving each researcher inside a loop over the links would be the obvious
        /// implementation and would turn a fifteen-person team into sixteen round trips —
        /// which is how a synchronous plugin runs into the sandbox's execution ceiling on
        /// exactly the largest, most important applications.
        /// </remarks>
        private List<Person> GetCoApplicants(Guid applicationId)
        {
            var linkQuery = new QueryExpression(Schema.CoApplicant.EntityName)
            {
                ColumnSet = new ColumnSet(Schema.CoApplicant.Researcher),
                NoLock = true
            };

            linkQuery.Criteria.AddCondition(
                Schema.CoApplicant.Application, ConditionOperator.Equal, applicationId);

            var links = _service.RetrieveMultiple(linkQuery);
            var researcherIds = new List<object>(links.Entities.Count);

            foreach (var link in links.Entities)
            {
                var reference = link.GetAttributeValue<EntityReference>(Schema.CoApplicant.Researcher);

                if (reference != null)
                {
                    researcherIds.Add(reference.Id);
                }
            }

            if (researcherIds.Count == 0)
            {
                return new List<Person>();
            }

            var researcherQuery = new QueryExpression(Schema.Researcher.EntityName)
            {
                ColumnSet = new ColumnSet(
                    Schema.Researcher.FamilyName,
                    Schema.Researcher.GivenName,
                    Schema.Researcher.Institution,
                    Schema.Researcher.Position,
                    Schema.Researcher.Orcid,
                    Schema.Researcher.AppointmentEndsOn),
                NoLock = true
            };

            researcherQuery.Criteria.AddCondition(
                Schema.Researcher.Id, ConditionOperator.In, researcherIds.ToArray());

            var researchers = _service.RetrieveMultiple(researcherQuery);
            var people = new List<Person>(researchers.Entities.Count);

            foreach (var entity in researchers.Entities)
            {
                if (!OrcidId.TryParse(entity.GetAttributeValue<string>(Schema.Researcher.Orcid), out var orcid))
                {
                    orcid = default;
                }

                var institution = entity.GetAttributeValue<EntityReference>(Schema.Researcher.Institution);

                people.Add(new Person(
                    entity.Id,
                    entity.GetAttributeValue<string>(Schema.Researcher.FamilyName) ?? "(unknown)",
                    entity.GetAttributeValue<string>(Schema.Researcher.GivenName),
                    institution?.Id ?? Guid.Empty,
                    (AcademicPosition)ReadOptionSet(
                        entity, Schema.Researcher.Position, (int)AcademicPosition.Unspecified),
                    orcid,
                    entity.GetAttributeValue<DateTime?>(Schema.Researcher.AppointmentEndsOn)));
            }

            return people;
        }

        private BudgetRequest GetBudget(Guid applicationId)
        {
            var query = new QueryExpression(Schema.BudgetLine.EntityName)
            {
                ColumnSet = new ColumnSet(
                    Schema.BudgetLine.Category,
                    Schema.BudgetLine.ProjectYear,
                    Schema.BudgetLine.Amount,
                    Schema.BudgetLine.Justification),
                NoLock = true
            };

            query.Criteria.AddCondition(Schema.BudgetLine.Application, ConditionOperator.Equal, applicationId);
            query.AddOrder(Schema.BudgetLine.ProjectYear, OrderType.Ascending);

            // One query for every line, not one query per line. Retrieving inside a loop is
            // the difference between a plugin that runs in milliseconds and one that times
            // out against a budget with forty rows.
            var results = _service.RetrieveMultiple(query);
            var lines = new List<BudgetLine>(results.Entities.Count);

            foreach (var entity in results.Entities)
            {
                lines.Add(new BudgetLine(
                    (BudgetCategory)ReadOptionSet(
                        entity, Schema.BudgetLine.Category, (int)BudgetCategory.Other),
                    Math.Max(1, entity.GetAttributeValue<int>(Schema.BudgetLine.ProjectYear)),
                    ReadMoney(entity, Schema.BudgetLine.Amount),
                    entity.GetAttributeValue<string>(Schema.BudgetLine.Justification)));
            }

            return new BudgetRequest(lines);
        }

        private static ApplicationStatus ReadStatus(Entity record) =>
            (ApplicationStatus)ReadOptionSet(
                record, Schema.Application.Status, (int)ApplicationStatus.Draft);

        private static int ReadOptionSet(Entity record, string attribute, int fallback)
        {
            var value = record.GetAttributeValue<OptionSetValue>(attribute);
            return value?.Value ?? fallback;
        }

        private static DomainMoney ReadMoney(Entity record, string attribute)
        {
            var value = record.GetAttributeValue<SdkMoney>(attribute);
            return value == null ? DomainMoney.Zero : DomainMoney.FromDollars(value.Value);
        }

        private static LocalizedText? ReadLocalized(Entity record, string englishAttribute, string frenchAttribute)
        {
            var english = record.GetAttributeValue<string>(englishAttribute);
            var french = record.GetAttributeValue<string>(frenchAttribute);

            if (string.IsNullOrWhiteSpace(english) && string.IsNullOrWhiteSpace(french))
            {
                return null;
            }

            // A value present in one language only is deliberately *not* silently completed
            // from the other. It is returned as system text, which the bilingual rule then
            // reports as a finding — visibly, to the applicant, rather than being papered
            // over here where nobody would ever see it.
            if (string.IsNullOrWhiteSpace(english) || string.IsNullOrWhiteSpace(french))
            {
                return LocalizedText.SystemText(
                    string.IsNullOrWhiteSpace(english) ? french : english);
            }

            return LocalizedText.Create(english, french);
        }

        private static Entity Merge(Entity target, Entity? preImage)
        {
            if (preImage == null)
            {
                return target;
            }

            var merged = new Entity(preImage.LogicalName, preImage.Id);

            foreach (var attribute in preImage.Attributes)
            {
                merged[attribute.Key] = attribute.Value;
            }

            if (target != null)
            {
                foreach (var attribute in target.Attributes)
                {
                    merged[attribute.Key] = attribute.Value;
                }
            }

            return merged;
        }
    }
}
