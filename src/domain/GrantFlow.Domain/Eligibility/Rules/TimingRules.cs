using GrantFlow.Domain.Common;

namespace GrantFlow.Domain.Eligibility.Rules
{
    /// <summary>The application must be received within the competition's submission window.</summary>
    public sealed class CompetitionOpenRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-001";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The application must be received while the competition is open.",
            french: "La demande doit être reçue pendant la période d'ouverture du concours.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            // A draft has not been received yet, so there is nothing to judge. Screening a
            // draft against the deadline would show the applicant an error for a deadline
            // they have not yet missed.
            if (!context.Application.IsSubmitted)
            {
                return Pass;
            }

            var receivedOn = context.Application.SubmittedOn!.Value;

            if (context.Competition.IsOpenOn(receivedOn))
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "This application was received on {0:d}, outside the submission window for competition {1}, which was open from {2:d} to {3:d}.",
                    french: "Cette demande a été reçue le {0:d}, en dehors de la période de réception du concours {1}, qui était ouvert du {2:d} au {3:d}.")
                    .Format(receivedOn, context.Competition.Code, context.Competition.OpensOn, context.Competition.ClosesOn),
                field: nameof(Applications.Application.SubmittedOn),
                evidence: $"received={receivedOn:yyyy-MM-dd}; window={context.Competition.OpensOn:yyyy-MM-dd}..{context.Competition.ClosesOn:yyyy-MM-dd}");
        }
    }

    /// <summary>The proposed start date must fall inside any window the programme sets.</summary>
    public sealed class ProjectStartWindowRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-002";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The proposed start date must fall within the window set by the programme.",
            french: "La date de début proposée doit se situer dans la période fixée par le programme.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var start = context.Application.ProposedStartDate.Date;
            var earliest = context.Competition.EarliestStartDate?.Date;
            var latest = context.Competition.LatestStartDate?.Date;

            if (earliest.HasValue && start < earliest.Value)
            {
                return Block(
                    LocalizedText.Create(
                        english: "The proposed start date of {0:d} is earlier than the earliest permitted start date of {1:d}.",
                        french: "La date de début proposée du {0:d} précède la date de début la plus hâtive permise, soit le {1:d}.")
                        .Format(start, earliest.Value),
                    field: nameof(Applications.Application.ProposedStartDate));
            }

            if (latest.HasValue && start > latest.Value)
            {
                return Block(
                    LocalizedText.Create(
                        english: "The proposed start date of {0:d} is later than the latest permitted start date of {1:d}.",
                        french: "La date de début proposée du {0:d} dépasse la date de début la plus tardive permise, soit le {1:d}.")
                        .Format(start, latest.Value),
                    field: nameof(Applications.Application.ProposedStartDate));
            }

            return Pass;
        }
    }

    /// <summary>The stated duration must sit within the programme's permitted range.</summary>
    public sealed class DurationWithinPolicyRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-003";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The project duration must fall within the range permitted by the competition.",
            french: "La durée du projet doit se situer dans l'intervalle permis par le concours.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var years = context.Application.DurationYears;
            var policy = context.Policy;

            if (years < policy.MinimumDurationYears)
            {
                return Block(
                    LocalizedText.Create(
                        english: "The project duration of {0} year(s) is shorter than the minimum of {1} year(s) for this competition.",
                        french: "La durée du projet de {0} an(s) est inférieure au minimum de {1} an(s) pour ce concours.")
                        .Format(years, policy.MinimumDurationYears),
                    field: nameof(Applications.Application.DurationYears));
            }

            if (years > policy.MaximumDurationYears)
            {
                return Block(
                    LocalizedText.Create(
                        english: "The project duration of {0} year(s) exceeds the maximum of {1} year(s) for this competition.",
                        french: "La durée du projet de {0} an(s) dépasse le maximum de {1} an(s) pour ce concours.")
                        .Format(years, policy.MaximumDurationYears),
                    field: nameof(Applications.Application.DurationYears));
            }

            return Pass;
        }
    }

    /// <summary>The stated duration and the budget must describe the same project.</summary>
    /// <remarks>
    /// A three-year project with four years of budget lines is either a data entry error or
    /// an attempt to exceed the duration cap. Either way it must not proceed silently — and
    /// it is invisible unless something explicitly compares the two.
    /// </remarks>
    public sealed class DurationMatchesBudgetRule : EligibilityRuleBase
    {
        /// <inheritdoc />
        public override string Code => "ELIG-004";

        /// <inheritdoc />
        public override LocalizedText Description => LocalizedText.Create(
            english: "The budget must cover exactly the years of the stated project duration.",
            french: "Le budget doit couvrir exactement les années de la durée déclarée du projet.");

        /// <inheritdoc />
        public override EvaluationOutcome Evaluate(EligibilityContext context)
        {
            var budgetYears = context.Application.Budget.YearCount;

            // An empty budget is reported by ELIG-030. Reporting it here as well would show
            // the applicant two findings for one omission.
            if (budgetYears == 0)
            {
                return Pass;
            }

            if (budgetYears == context.Application.DurationYears)
            {
                return Pass;
            }

            return Block(
                LocalizedText.Create(
                    english: "The budget covers {0} year(s) but the project is stated as {1} year(s) long.",
                    french: "Le budget couvre {0} an(s), alors que la durée déclarée du projet est de {1} an(s).")
                    .Format(budgetYears, context.Application.DurationYears),
                field: nameof(Applications.Application.Budget),
                evidence: $"budgetYears={budgetYears}; statedYears={context.Application.DurationYears}");
        }
    }
}
