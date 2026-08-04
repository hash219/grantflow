using System.Collections.Generic;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>A public summary must exist in both official languages.</summary>
    /// <remarks>
    /// <para>
    /// Most of this requirement is enforced by the type system rather than by this rule:
    /// <see cref="LocalizedText.Create"/> refuses to build text with a language missing, so
    /// a populated summary is bilingual by construction.
    /// </para>
    /// <para>
    /// What remains for a rule to catch is the summary being absent altogether, or having
    /// been built through the <see cref="LocalizedText.SystemText"/> escape hatch — which
    /// is exactly why that escape hatch has a conspicuous name and is checkable at runtime.
    /// A constraint worth enforcing is worth enforcing at both levels.
    /// </para>
    /// </remarks>
    public sealed class BilingualPublicSummaryRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-040";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "A public summary must be supplied in English and in French.",
            french: "Un résumé public doit être fourni en anglais et en français.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            if (!context.Policy.RequiresBilingualPublicSummary)
            {
                return Pass;
            }

            var summary = context.Application.PublicSummary;

            if (summary is null)
            {
                return Block(
                    LocalizedText.Create(
                        english: "A public summary is required. If this application is funded, the summary is published, and published content must be available in both official languages.",
                        french: "Un résumé public est requis. Si cette demande est financée, le résumé est publié, et le contenu publié doit être disponible dans les deux langues officielles."),
                    field: nameof(Application.PublicSummary));
            }

            if (!summary.IsUserFacingComplete)
            {
                return Block(
                    LocalizedText.Create(
                        english: "The public summary is not available in both official languages.",
                        french: "Le résumé public n'est pas disponible dans les deux langues officielles."),
                    field: nameof(Application.PublicSummary),
                    evidence: "summary constructed as system text");
            }

            return Pass;
        }
    }

    /// <summary>Compliance certifications must be in place before funds are released.</summary>
    public sealed class CertificationsRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-041";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Certifications triggered by the proposed research must be on file before funds are released.",
            french: "Les certifications requises par la recherche proposée doivent figurer au dossier avant le versement des fonds.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var outstanding = context.Application.OutstandingCertifications;

            if (outstanding == CertificationRequirement.None)
            {
                return Pass;
            }

            var descriptions = new List<LocalizedText>();

            if (outstanding.HasFlag(CertificationRequirement.HumanParticipants))
            {
                descriptions.Add(LocalizedText.Create(
                    english: "research ethics approval for human participants",
                    french: "approbation en éthique de la recherche avec des participants humains"));
            }

            if (outstanding.HasFlag(CertificationRequirement.Animals))
            {
                descriptions.Add(LocalizedText.Create(
                    english: "animal care certification",
                    french: "certification en matière de soins aux animaux"));
            }

            if (outstanding.HasFlag(CertificationRequirement.Biohazards))
            {
                descriptions.Add(LocalizedText.Create(
                    english: "biohazard certification",
                    french: "certification en matière de risques biologiques"));
            }

            if (outstanding.HasFlag(CertificationRequirement.EnvironmentalAssessment))
            {
                descriptions.Add(LocalizedText.Create(
                    english: "environmental assessment",
                    french: "évaluation environnementale"));
            }

            // Each language's list is joined in its own language before substitution.
            // Formatting one list and reusing it across both messages is the subtle bug
            // that produces French sentences containing English clauses.
            var englishList = string.Join(", ", descriptions.ConvertAll(d => d.English));
            var frenchList = string.Join(", ", descriptions.ConvertAll(d => d.French));

            // Escalating: a warning at submission, because certificates are routinely
            // obtained while an application is under review, and blocking before payment,
            // because releasing funds for uncertified research is not recoverable.
            return BlockAtAward(
                context,
                LocalizedText.Create(
                    english: "The following certification(s) are outstanding: " + englishList +
                             ". These must be on file before funds are released.",
                    french: "Les certifications suivantes sont manquantes : " + frenchList +
                            ". Elles doivent figurer au dossier avant le versement des fonds."),
                field: nameof(Application.HeldCertifications),
                evidence: $"outstanding={outstanding}");
        }
    }
}
