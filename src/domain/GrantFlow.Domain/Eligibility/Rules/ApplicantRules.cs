using System.Linq;
using GrantFlow.Domain.Common;
using GrantFlow.Domain.Identifiers;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>The principal investigator must hold an appointment that permits holding a grant.</summary>
    public sealed class PrincipalMayHoldGrantRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-010";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The principal investigator must hold an appointment that permits holding a grant.",
            french: "Le chercheur principal doit occuper un poste qui permet de détenir une subvention.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var principal = context.Application.PrincipalInvestigator;

            if (principal.CanHoldGrantAsPrincipal)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The appointment held by the principal investigator does not permit holding a grant. Trainees and research personnel may be named on an application but cannot hold the award.",
                    french: "Le poste occupé par le chercheur principal ne permet pas de détenir une subvention. Les stagiaires et le personnel de recherche peuvent être nommés dans une demande, mais ne peuvent pas détenir la subvention."),
                field: nameof(Applications.Person.Position),
                evidence: $"position={principal.Position}");
        }
    }

    /// <summary>The principal investigator's appointment must last as long as the project.</summary>
    public sealed class AppointmentCoversProjectRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-011";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The principal investigator's appointment must cover the full project period.",
            french: "Le poste du chercheur principal doit couvrir toute la durée du projet.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var principal = context.Application.PrincipalInvestigator;
            var projectEnd = context.Application.ProposedEndDate;

            if (principal.AppointmentCovers(projectEnd))
            {
                return Pass;
            }

            // A warning, not a block. Term appointments are routinely renewed, and the
            // institution — which endorses the application — is accountable for confirming
            // the researcher can see the project through. Blocking here would screen out
            // legitimate applicants over an administrative date.
            return Warn(
                LocalizedText.Create(
                    english: "The principal investigator's appointment ends on {0:d}, before the project period ends on {1:d}. Institutional confirmation of continued eligibility is required.",
                    french: "Le poste du chercheur principal prend fin le {0:d}, avant la fin de la période du projet, le {1:d}. Une confirmation de l'établissement quant au maintien de l'admissibilité est requise.")
                    .Format(principal.AppointmentEndsOn!.Value, projectEnd),
                field: nameof(Applications.Person.AppointmentEndsOn));
        }
    }

    /// <summary>A validated ORCID iD is required where the competition demands one.</summary>
    public sealed class OrcidRequiredRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-012";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "A valid ORCID iD is required from the principal investigator.",
            french: "Un identifiant ORCID valide est exigé du chercheur principal.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (!context.Policy.RequiresOrcid)
            {
                return Pass;
            }

            var orcid = context.Application.PrincipalInvestigator.Orcid;

            if (orcid.HasValue && OrcidId.IsValid(orcid.Value))
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "A valid ORCID iD is required for the principal investigator. An ORCID iD has the form 0000-0002-1825-0097.",
                    french: "Un identifiant ORCID valide est requis pour le chercheur principal. Un identifiant ORCID a la forme 0000-0002-1825-0097."),
                field: nameof(Applications.Person.Orcid));
        }
    }

    /// <summary>A researcher may hold only so many awards from a programme at once.</summary>
    public sealed class ConcurrentAwardLimitRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-013";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The principal investigator must be within the limit on concurrently held awards.",
            french: "Le chercheur principal doit respecter la limite de subventions détenues simultanément.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var held = context.Application.PrincipalInvestigator.ActiveAwardIds.Count;
            var limit = context.Policy.MaximumConcurrentAwardsAsPrincipal;

            if (held < limit)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The principal investigator already holds {0} active award(s) as principal investigator; this competition permits {1}.",
                    french: "Le chercheur principal détient déjà {0} subvention(s) active(s) à titre de chercheur principal; ce concours en permet {1}.")
                    .Format(held, limit),
                evidence: $"heldAsPrincipal={held}; limit={limit}");
        }
    }

    /// <summary>A researcher may submit only one application per competition as principal investigator.</summary>
    public sealed class DuplicateApplicationRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-014";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Only one application per competition may be submitted as principal investigator.",
            french: "Une seule demande par concours peut être soumise à titre de chercheur principal.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (!context.PrincipalHasAnotherApplicationInCompetition)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The principal investigator has another live application in competition {0}. Withdraw the other application before submitting this one.",
                    french: "Le chercheur principal a une autre demande active dans le concours {0}. Retirez l'autre demande avant de soumettre celle-ci.")
                    .Format(context.Competition.Code));
        }
    }

    /// <summary>The number of co-applicants must be within the programme's limit.</summary>
    public sealed class CoApplicantCountRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-015";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The number of co-applicants must not exceed the competition's limit.",
            french: "Le nombre de cocandidats ne doit pas dépasser la limite du concours.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var count = context.Application.CoApplicants.Count;
            var limit = context.Policy.MaximumCoApplicants;

            if (count <= limit)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The application names {0} co-applicants; this competition permits at most {1}.",
                    french: "La demande nomme {0} cocandidats; ce concours en permet au plus {1}.")
                    .Format(count, limit),
                field: nameof(Applications.Application.CoApplicants));
        }
    }

    /// <summary>Nobody may appear twice on an application.</summary>
    /// <remarks>
    /// Duplicated participants distort conflict of interest detection and inflate reported
    /// team size. The principal investigator listed again as a co-applicant is the common
    /// case, usually caused by a form that pre-fills the first row.
    /// </remarks>
    public sealed class DistinctParticipantsRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-016";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Each person may be named only once on an application.",
            french: "Chaque personne ne peut être nommée qu'une seule fois dans une demande.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var application = context.Application;

            if (application.CoApplicants.Any(c => c.Id == application.PrincipalInvestigator.Id))
            {
                return Block(
                    LocalizedText.Create(
                        english: "The principal investigator is also listed as a co-applicant. Remove the duplicate entry.",
                        french: "Le chercheur principal figure aussi comme cocandidat. Supprimez l'entrée en double."),
                    field: nameof(Applications.Application.CoApplicants));
            }

            var duplicated = application.CoApplicants
                .GroupBy(c => c.Id)
                .Where(g => g.Count() > 1)
                .Select(g => g.First())
                .ToList();

            if (duplicated.Count == 0)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "{0} co-applicant(s) are listed more than once. Remove the duplicate entries.",
                    french: "{0} cocandidat(s) figurent plus d'une fois. Supprimez les entrées en double.")
                    .Format(duplicated.Count),
                field: nameof(Applications.Application.CoApplicants));
        }
    }
}
