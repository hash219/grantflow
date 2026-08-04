using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GrantFlow.Domain.Common
{
    /// <summary>
    /// The complete result of evaluating a set of business rules.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rules return every finding, not the first one. An applicant who fixes one problem,
    /// resubmits, and is told about the next problem — six times — is an applicant the
    /// programme has failed. Fail-fast is correct for programmer errors and wrong for user
    /// input.
    /// </para>
    /// <para>
    /// This type is immutable and cheap to combine, so a composite rule set is just the
    /// union of its parts.
    /// </para>
    /// </remarks>
    public sealed class EvaluationOutcome
    {
        private static readonly EvaluationOutcome EmptyOutcome =
            new EvaluationOutcome(Array.Empty<ValidationMessage>());

        private readonly IReadOnlyList<ValidationMessage> _messages;

        private EvaluationOutcome(IReadOnlyList<ValidationMessage> messages)
        {
            _messages = messages;
        }

        /// <summary>An outcome with no findings.</summary>
        public static EvaluationOutcome Empty => EmptyOutcome;

        /// <summary>All findings, in the order the rules produced them.</summary>
        public IReadOnlyList<ValidationMessage> Messages => _messages;

        /// <summary>Findings that stop the operation.</summary>
        public IReadOnlyList<ValidationMessage> BlockingMessages =>
            _messages.Where(m => m.Severity == Severity.Blocking).ToList();

        /// <summary>Findings that warrant attention but do not stop the operation.</summary>
        public IReadOnlyList<ValidationMessage> Warnings =>
            _messages.Where(m => m.Severity == Severity.Warning).ToList();

        /// <summary>True when at least one finding blocks the operation.</summary>
        public bool HasBlockingFailures => _messages.Any(m => m.Severity == Severity.Blocking);

        /// <summary>True when nothing blocks the operation. Warnings are permitted.</summary>
        public bool IsSatisfied => !HasBlockingFailures;

        /// <summary>True when there are no findings at all.</summary>
        public bool IsClean => _messages.Count == 0;

        /// <summary>The highest severity present, or <see cref="Severity.Information"/> when clean.</summary>
        public Severity HighestSeverity =>
            _messages.Count == 0 ? Severity.Information : _messages.Max(m => m.Severity);

        /// <summary>Creates an outcome from a set of findings.</summary>
        public static EvaluationOutcome FromMessages(IEnumerable<ValidationMessage> messages)
        {
            if (messages is null)
            {
                throw new ArgumentNullException(nameof(messages));
            }

            var list = messages.Where(m => m != null).ToList();
            return list.Count == 0 ? EmptyOutcome : new EvaluationOutcome(list);
        }

        /// <summary>Creates an outcome from a single finding.</summary>
        public static EvaluationOutcome FromMessage(ValidationMessage message) =>
            FromMessages(new[] { message ?? throw new ArgumentNullException(nameof(message)) });

        /// <summary>Merges several outcomes into one, preserving order.</summary>
        public static EvaluationOutcome Combine(params EvaluationOutcome[] outcomes) =>
            Combine((IEnumerable<EvaluationOutcome>)(outcomes ?? Array.Empty<EvaluationOutcome>()));

        /// <summary>Merges several outcomes into one, preserving order.</summary>
        public static EvaluationOutcome Combine(IEnumerable<EvaluationOutcome> outcomes)
        {
            if (outcomes is null)
            {
                throw new ArgumentNullException(nameof(outcomes));
            }

            var combined = new List<ValidationMessage>();
            foreach (var outcome in outcomes)
            {
                if (outcome != null)
                {
                    combined.AddRange(outcome._messages);
                }
            }

            return combined.Count == 0 ? EmptyOutcome : new EvaluationOutcome(combined);
        }

        /// <summary>Returns a new outcome with an additional finding appended.</summary>
        public EvaluationOutcome With(ValidationMessage message)
        {
            if (message is null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var list = new List<ValidationMessage>(_messages.Count + 1);
            list.AddRange(_messages);
            list.Add(message);
            return new EvaluationOutcome(list);
        }

        /// <summary>True when a finding with the given code is present.</summary>
        public bool Contains(string code) =>
            _messages.Any(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Renders the blocking findings as a single message for display to a user.
        /// </summary>
        /// <remarks>
        /// Only blocking findings appear: an error dialog that also lists warnings trains
        /// users to dismiss the whole thing without reading it.
        /// </remarks>
        public string ToUserMessage(Language language)
        {
            var blocking = BlockingMessages;
            if (blocking.Count == 0)
            {
                return string.Empty;
            }

            var header = language == Language.French
                ? "La demande ne peut pas être soumise pour les raisons suivantes :"
                : "This submission cannot proceed for the following reasons:";

            var builder = new StringBuilder(header);
            foreach (var message in blocking)
            {
                builder.AppendLine();
                builder.Append("• ").Append(message.Message.In(language));
            }

            return builder.ToString();
        }

        /// <summary>Renders every finding, grouped by severity, for programme staff.</summary>
        public string ToAuditString(Language language)
        {
            if (_messages.Count == 0)
            {
                return language == Language.French ? "Aucune constatation." : "No findings.";
            }

            var builder = new StringBuilder();
            foreach (var message in _messages.OrderByDescending(m => m.Severity))
            {
                builder
                    .Append(message.Severity.ToString().ToUpperInvariant())
                    .Append(' ')
                    .Append(message.ToDisplayString(language));

                if (message.Evidence != null)
                {
                    builder.Append(" — ").Append(message.Evidence);
                }

                builder.AppendLine();
            }

            return builder.ToString().TrimEnd();
        }

        /// <inheritdoc />
        public override string ToString() =>
            IsClean
                ? "Clean"
                : $"{BlockingMessages.Count} blocking, {Warnings.Count} warning(s), {_messages.Count} total";
    }
}
