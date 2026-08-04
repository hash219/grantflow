using System;

namespace GrantFlow.Domain.Common
{
    /// <summary>
    /// How seriously the solution treats a rule finding.
    /// </summary>
    public enum Severity
    {
        /// <summary>Context for the user. Never blocks anything.</summary>
        Information = 0,

        /// <summary>
        /// Something a human should look at, but which does not stop the transaction.
        /// Used where policy allows an override with a recorded justification.
        /// </summary>
        Warning = 1,

        /// <summary>
        /// The operation must not proceed. In a plugin this becomes a user-visible error;
        /// in a batch job it diverts the record to an exception queue.
        /// </summary>
        Blocking = 2
    }

    /// <summary>
    /// A single finding produced by a business rule.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every finding carries a stable <see cref="Code"/>. Codes — not message text — are
    /// what dashboards aggregate, what support desks search, and what programme staff cite
    /// when an applicant challenges a decision. Message wording is expected to change;
    /// codes are not, and changing one is a breaking change.
    /// </para>
    /// <para>
    /// The message is bilingual at the point of creation. A rule never asks which language
    /// the user reads — that decision belongs to the presentation layer, which is the only
    /// layer that knows.
    /// </para>
    /// </remarks>
    public sealed class ValidationMessage
    {
        private ValidationMessage(
            string code, Severity severity, LocalizedText message, string? field, string? evidence)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new ArgumentException("A rule code is required.", nameof(code));
            }

            Code = code.Trim();
            Severity = severity;
            Message = message ?? throw new ArgumentNullException(nameof(message));
            Field = string.IsNullOrWhiteSpace(field) ? null : field!.Trim();
            Evidence = string.IsNullOrWhiteSpace(evidence) ? null : evidence!.Trim();
        }

        /// <summary>Stable identifier for this finding, for example <c>ELIG-004</c>.</summary>
        public string Code { get; }

        /// <summary>Whether this finding blocks the operation.</summary>
        public Severity Severity { get; }

        /// <summary>The bilingual explanation shown to the user.</summary>
        public LocalizedText Message { get; }

        /// <summary>Logical field the finding attaches to, when it attaches to one.</summary>
        public string? Field { get; }

        /// <summary>
        /// The specific data that triggered the finding, recorded so a decision can be
        /// explained later without re-running the rule against changed data.
        /// </summary>
        public string? Evidence { get; }

        /// <summary>True when this finding stops the operation.</summary>
        public bool IsBlocking => Severity == Severity.Blocking;

        /// <summary>Creates a blocking finding.</summary>
        public static ValidationMessage Blocking(
            string code, LocalizedText message, string? field = null, string? evidence = null) =>
            new ValidationMessage(code, Severity.Blocking, message, field, evidence);

        /// <summary>Creates a warning.</summary>
        public static ValidationMessage Warning(
            string code, LocalizedText message, string? field = null, string? evidence = null) =>
            new ValidationMessage(code, Severity.Warning, message, field, evidence);

        /// <summary>Creates an informational finding.</summary>
        public static ValidationMessage Information(
            string code, LocalizedText message, string? field = null, string? evidence = null) =>
            new ValidationMessage(code, Severity.Information, message, field, evidence);

        /// <summary>Renders the finding for a user in the requested language.</summary>
        public string ToDisplayString(Language language) => $"[{Code}] {Message.In(language)}";

        /// <inheritdoc />
        public override string ToString() => ToDisplayString(Language.English);
    }
}
