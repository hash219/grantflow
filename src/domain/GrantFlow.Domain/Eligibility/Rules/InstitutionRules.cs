using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>The administering institution must be recognised as eligible.</summary>
    public sealed class InstitutionEligibleRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-020";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The administering institution must be eligible to administer funds.",
            french: "L'établissement gestionnaire doit être admissible à administrer des fonds.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var institution = context.AdministeringInstitution;

            if (institution.IsEligibleOn(context.EvaluatedOn))
            {
                return Pass;
            }

            var message = institution.Status == InstitutionEligibilityStatus.Suspended
                ? LocalizedText.Create(
                    english: "{0} is currently suspended and cannot administer funds. Contact the programme before proceeding.",
                    french: "{0} est actuellement suspendu et ne peut pas administrer de fonds. Communiquez avec le programme avant de poursuivre.")
                    .Format(institution.Name.English)
                : LocalizedText.Create(
                    english: "{0} is not recognised as an eligible administering organisation as of {1:d}.",
                    french: "{0} n'est pas reconnu comme organisme gestionnaire admissible en date du {1:d}.")
                    .Format(institution.Name.English, context.EvaluatedOn);

            return Block(
                message,
                field: nameof(Application.AdministeringInstitutionId),
                evidence: $"status={institution.Status}; expiresOn={institution.EligibilityExpiresOn:yyyy-MM-dd}");
        }
    }

    /// <summary>The institution must endorse the application before it is complete.</summary>
    public sealed class InstitutionEndorsementRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-021";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The administering institution must endorse the application.",
            french: "L'établissement gestionnaire doit approuver la demande.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (!context.Policy.RequiresInstitutionalEndorsement)
            {
                return Pass;
            }

            if (context.Application.IsEndorsedByInstitution)
            {
                return Pass;
            }

            // A draft has not reached the institution yet.
            if (!context.Application.IsSubmitted)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "This application has not been endorsed by {0}. Institutional endorsement is required before the application can be considered.",
                    french: "Cette demande n'a pas été approuvée par {0}. L'approbation de l'établissement est requise avant que la demande puisse être examinée.")
                    .Format(context.AdministeringInstitution.Name.English),
                field: nameof(Application.IsEndorsedByInstitution));
        }
    }

    /// <summary>Payment details must be on file before funds are released.</summary>
    /// <remarks>
    /// Deliberately not a submission blocker. Requiring a Business Number from a researcher
    /// at the point of application asks them for something their institution's finance
    /// office owns, and produces a support ticket rather than a correction.
    /// </remarks>
    public sealed class InstitutionPaymentDetailsRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-022";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "A valid Business Number must be on file before funds are released.",
            french: "Un numéro d'entreprise valide doit figurer au dossier avant le versement des fonds.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (context.AdministeringInstitution.BusinessNumber.HasValue)
            {
                return Pass;
            }

            return BlockAtAward(
                context,
                LocalizedText.Create(
                    english: "No Business Number is on file for {0}. Payment cannot be issued until one is recorded.",
                    french: "Aucun numéro d'entreprise ne figure au dossier pour {0}. Aucun paiement ne peut être émis tant qu'il n'est pas enregistré.")
                    .Format(context.AdministeringInstitution.Name.English),
                field: nameof(Institution.BusinessNumber));
        }
    }
}
