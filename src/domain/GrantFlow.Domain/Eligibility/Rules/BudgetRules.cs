using System.Collections.Generic;
using System.Linq;
using GrantFlow.Domain.Applications;
using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>An application must request something.</summary>
    public sealed class BudgetNotEmptyRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-030";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The application must include a budget greater than zero.",
            french: "La demande doit comprendre un budget supérieur à zéro.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var budget = context.Application.Budget;

            if (budget.Lines.Count > 0 && budget.Total.IsPositive)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The application does not request any funds. Add at least one budget line.",
                    french: "La demande ne sollicite aucuns fonds. Ajoutez au moins une ligne budgétaire."),
                field: nameof(Application.Budget));
        }
    }

    /// <summary>The requested total must not exceed the competition's maximum.</summary>
    public sealed class BudgetWithinMaximumRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-031";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The total requested must not exceed the competition's maximum.",
            french: "Le total demandé ne doit pas dépasser le maximum du concours.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var requested = context.Application.Budget.Total;
            var maximum = context.Policy.MaximumRequest;

            if (requested <= maximum)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The total requested, {0}, exceeds the maximum of {1} for this competition.",
                    french: "Le total demandé, soit {0}, dépasse le maximum de {1} pour ce concours.")
                    .Format(requested, maximum),
                field: nameof(Application.Budget),
                evidence: $"requested={requested.Amount}; maximum={maximum.Amount}");
        }
    }

    /// <summary>Substantial equipment purchases must be justified.</summary>
    public sealed class EquipmentJustificationRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-032";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Equipment lines at or above the threshold require a written justification.",
            french: "Les lignes d'équipement égales ou supérieures au seuil exigent une justification écrite.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var threshold = context.Policy.EquipmentJustificationThreshold;

            var unjustified = context.Application.Budget.Lines
                .Where(l => l.Category == BudgetCategory.Equipment)
                .Where(l => l.Amount >= threshold)
                .Where(l => !l.HasJustification)
                .ToList();

            if (unjustified.Count == 0)
            {
                return Pass;
            }

            var findings = new List<ValidationMessage>();

            foreach (var line in unjustified)
            {
                findings.Add(ValidationMessage.Blocking(
                    Code,
                    LocalizedText.Create(
                        english: "The year {0} equipment request of {1} requires a written justification because it is at or above the {2} threshold.",
                        french: "La demande d'équipement de {1} pour l'année {0} exige une justification écrite, car elle atteint ou dépasse le seuil de {2}.")
                        .Format(line.ProjectYear, line.Amount, threshold),
                    field: nameof(Application.Budget),
                    evidence: $"year={line.ProjectYear}; amount={line.Amount.Amount}"));
            }

            return EvaluationOutcome.FromMessages(findings);
        }
    }

    /// <summary>Costs in the catch-all category must always be explained.</summary>
    public sealed class OtherCategoryJustificationRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-033";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Every line in the 'Other' category requires a justification.",
            french: "Chaque ligne de la catégorie « Autre » exige une justification.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var unjustified = context.Application.Budget.Lines
                .Where(l => l.Category == BudgetCategory.Other && l.Amount.IsPositive)
                .Where(l => !l.HasJustification)
                .ToList();

            if (unjustified.Count == 0)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "{0} budget line(s) in the 'Other' category have no justification. Costs that do not fit a named category must be explained.",
                    french: "{0} ligne(s) budgétaire(s) de la catégorie « Autre » n'ont aucune justification. Les coûts qui ne correspondent pas à une catégorie nommée doivent être expliqués.")
                    .Format(unjustified.Count),
                field: nameof(Application.Budget));
        }
    }

    /// <summary>Travel must stay within the share of the budget the programme allows.</summary>
    public sealed class TravelCapRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-034";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "Travel costs must stay within the permitted share of the total budget.",
            french: "Les frais de déplacement doivent respecter la part permise du budget total.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var cap = context.Policy.TravelCapPercentage;

            if (cap <= 0m || cap >= 100m)
            {
                return Pass;
            }

            var share = context.Application.Budget.PercentageInCategory(BudgetCategory.Travel);

            if (share <= cap)
            {
                return Pass;
            }

            // A warning rather than a block. There are legitimate reasons for travel-heavy
            // budgets — field research, community-based work in remote regions — and the
            // right response is committee attention, not automatic rejection.
            return Warn(
                LocalizedText.Create(
                    english: "Travel accounts for {0:N1}% of the requested budget, above the {1:N0}% normally expected for this competition. Reviewers will expect this to be explained.",
                    french: "Les déplacements représentent {0:N1} % du budget demandé, au-dessus du seuil de {1:N0} % normalement attendu pour ce concours. Les évaluateurs s'attendront à une explication.")
                    .Format(share, cap),
                field: nameof(Application.Budget),
                evidence: $"travelShare={share:F2}; cap={cap}");
        }
    }

    /// <summary>A multi-year budget should not skip a year.</summary>
    /// <remarks>
    /// A gap year is nearly always a data entry error — a row entered against the wrong
    /// year. Catching it at submission avoids a payment schedule with a year of zero, which
    /// is much harder to unpick after an award is issued.
    /// </remarks>
    public sealed class BudgetYearGapRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-035";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "A multi-year budget should request funds in every year of the project.",
            french: "Un budget pluriannuel devrait solliciter des fonds pour chaque année du projet.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var budget = context.Application.Budget;

            if (budget.YearCount <= 1)
            {
                return Pass;
            }

            var emptyYears = new List<int>();

            for (var year = 1; year <= budget.YearCount; year++)
            {
                if (!budget.TotalForYear(year).IsPositive)
                {
                    emptyYears.Add(year);
                }
            }

            if (emptyYears.Count == 0)
            {
                return Pass;
            }

            return Warn(
                LocalizedText.Create(
                    english: "No funds are requested in project year(s) {0}. Confirm this is intended.",
                    french: "Aucuns fonds ne sont demandés pour l'année ou les années {0} du projet. Confirmez qu'il s'agit bien de votre intention.")
                    .Format(string.Join(", ", emptyYears)),
                field: nameof(Application.Budget));
        }
    }
}
