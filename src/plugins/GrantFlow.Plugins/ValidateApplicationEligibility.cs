using System;
using GrantFlow.Domain.Eligibility;
using GrantFlow.Plugins.Infrastructure;
using GrantFlow.Plugins.Mapping;
using Microsoft.Xrm.Sdk;

namespace GrantFlow.Plugins
{
    /// <summary>
    /// Blocks the submission of an application that fails eligibility screening.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Registration:</b> pre-operation, synchronous, on Update of
    /// <c>grf_application</c>, filtered to the status column, with a pre-image.
    /// </para>
    /// <para>
    /// This class is the whole plugin. Every decision it appears to make is made by
    /// <see cref="EligibilityRuleEngine"/>, which has no idea Dataverse exists and is covered
    /// by a test suite that runs in a fraction of a second without an organisation.
    /// </para>
    /// <para>
    /// What is left here is adapter work: read the context, load what the rules need, hand
    /// the answer back in the user's language. That is the shape every plugin in this
    /// solution takes, and the reason the expensive-to-test surface stays this small.
    /// </para>
    /// </remarks>
    public sealed class ValidateApplicationEligibility : PluginBase
    {
        private const int PreOperationStage = 20;
        private const int SubmittedStatus = (int)Domain.Applications.ApplicationStatus.Submitted;

        /// <inheritdoc />
        public ValidateApplicationEligibility()
        {
        }

        /// <inheritdoc />
        public ValidateApplicationEligibility(string unsecureConfiguration, string secureConfiguration)
            : base(unsecureConfiguration, secureConfiguration)
        {
        }

        /// <summary>
        /// Runs only when the application is being moved into the submitted state.
        /// </summary>
        /// <remarks>
        /// A filtering attribute on the step narrows this at the platform level; this second
        /// check makes the plugin correct even if the registration is imported without its
        /// filter, which is exactly what happens when a step is recreated by hand in a hurry.
        /// </remarks>
        protected override bool ShouldExecute(IPluginContext context)
        {
            if (!context.HasChanged(SchemaStatus))
            {
                return false;
            }

            var status = context.GetValue<OptionSetValue>(SchemaStatus);
            return status != null && status.Value == SubmittedStatus;
        }

        /// <inheritdoc />
        protected override void ExecuteCore(IPluginContext context)
        {
            RequireStage(context, PreOperationStage);
            RequireSynchronous(context);

            var repository = new ApplicationRepository(context.UserService, context.OperationCreatedOn);

            var application = repository.GetApplication(context.Target.Id, context.Target, context.PreImage);
            var competition = repository.GetCompetition(application.CompetitionId);
            var institution = repository.GetInstitution(application.AdministeringInstitutionId);

            var duplicate = repository.HasAnotherLiveApplication(
                application.CompetitionId,
                application.PrincipalInvestigator.Id,
                application.Id);

            var outcome = new EligibilityRuleEngine().Evaluate(new EligibilityContext(
                application,
                competition,
                institution,
                // The platform's timestamp, not the server clock. Every plugin in this chain
                // then screens against the same instant, and a retry evaluates identically.
                context.OperationCreatedOn,
                EligibilityStage.Submission,
                duplicate));

            context.Trace(
                "Eligibility screening produced {0} finding(s): {1} blocking, {2} warning(s).",
                outcome.Messages.Count, outcome.BlockingMessages.Count, outcome.Warnings.Count);

            // The full outcome — warnings included — is written to the record before any
            // decision is taken on it, so programme staff can see everything the screen found
            // even when the submission is rejected. Writing only on success would discard the
            // most useful diagnostic exactly when it is most needed.
            context.Target[SchemaOutcome] = outcome.ToAuditString(Domain.Common.Language.English);
            context.Target[SchemaCheckedOn] = context.OperationCreatedOn;

            if (outcome.HasBlockingFailures)
            {
                // Throwing rolls the transaction back, so the status change does not stick and
                // the applicant stays on the form with their work intact. The message lists
                // every blocking finding at once, in their language.
                throw new InvalidPluginExecutionException(outcome.ToUserMessage(context.UserLanguage));
            }
        }

        private const string SchemaStatus = "grf_statuscode";
        private const string SchemaOutcome = "grf_eligibilityoutcome";
        private const string SchemaCheckedOn = "grf_eligibilitycheckedon";
    }
}
