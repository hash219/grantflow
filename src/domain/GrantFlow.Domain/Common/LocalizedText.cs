using System;

namespace GrantFlow.Domain.Common
{
    /// <summary>
    /// A piece of text held in both official languages.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The design goal is that shipping an English-only string to a user must be a
    /// deliberate, visible act — never an oversight.
    /// </para>
    /// <para>
    /// <see cref="Create"/> refuses to build an instance unless both languages are
    /// supplied. Text that genuinely has no French equivalent (log messages, internal
    /// diagnostic codes, system identifiers) must be created through
    /// <see cref="SystemText"/>, whose name is deliberately conspicuous: it is trivially
    /// greppable, it shows up in a diff, and a reviewer is expected to challenge every new
    /// occurrence on a user-facing path.
    /// </para>
    /// <para>
    /// Translation quality is a human responsibility. What this type enforces is
    /// <em>presence</em> — which is the failure mode that actually reaches production.
    /// </para>
    /// </remarks>
    public sealed class LocalizedText : IEquatable<LocalizedText>
    {
        private LocalizedText(string english, string french, bool isSystemText)
        {
            English = english;
            French = french;
            IsSystemText = isSystemText;
        }

        /// <summary>The English rendering.</summary>
        public string English { get; }

        /// <summary>The French rendering. Equal to <see cref="English"/> for system text.</summary>
        public string French { get; }

        /// <summary>
        /// True when this text was created through <see cref="SystemText"/> and is therefore
        /// exempt from the bilingual completeness gate.
        /// </summary>
        public bool IsSystemText { get; }

        /// <summary>
        /// True when this text is safe to display to a user in either official language.
        /// </summary>
        public bool IsUserFacingComplete => !IsSystemText;

        /// <summary>
        /// Creates bilingual text. Both languages are mandatory.
        /// </summary>
        /// <exception cref="ArgumentException">Either language is null, empty, or whitespace.</exception>
        public static LocalizedText Create(string english, string french)
        {
            if (string.IsNullOrWhiteSpace(english))
            {
                throw new ArgumentException(
                    "English text is required. Use LocalizedText.SystemText for non-user-facing strings.",
                    nameof(english));
            }

            if (string.IsNullOrWhiteSpace(french))
            {
                throw new ArgumentException(
                    "French text is required. Every string shown to a user must exist in both official " +
                    "languages. Use LocalizedText.SystemText only for text that is never displayed.",
                    nameof(french));
            }

            return new LocalizedText(english.Trim(), french.Trim(), isSystemText: false);
        }

        /// <summary>
        /// Creates text that is never shown to a user — diagnostics, log lines, internal codes.
        /// </summary>
        /// <remarks>
        /// Every call site is a claim that this string will not reach a screen. Reviewers
        /// should verify that claim rather than assume it.
        /// </remarks>
        public static LocalizedText SystemText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("Text is required.", nameof(text));
            }

            var trimmed = text.Trim();
            return new LocalizedText(trimmed, trimmed, isSystemText: true);
        }

        /// <summary>Returns the rendering for the requested language.</summary>
        public string In(Language language) =>
            language == Language.French ? French : English;

        /// <summary>
        /// Returns the rendering for the requested language, prefixed with the other
        /// language's rendering when both are wanted on one surface.
        /// </summary>
        public string InBoth(Language primary, string separator = " / ")
        {
            var first = In(primary);
            var second = In(LanguageCodes.Other(primary));
            return string.Equals(first, second, StringComparison.Ordinal)
                ? first
                : first + separator + second;
        }

        /// <summary>Produces new bilingual text by applying a transform to each language.</summary>
        public LocalizedText Map(Func<string, string> transform)
        {
            if (transform is null)
            {
                throw new ArgumentNullException(nameof(transform));
            }

            return IsSystemText
                ? SystemText(transform(English))
                : Create(transform(English), transform(French));
        }

        /// <summary>
        /// Substitutes positional placeholders (<c>{0}</c>, <c>{1}</c>, …) in both languages.
        /// </summary>
        /// <remarks>
        /// Positional rather than interpolated so that French word order can differ from
        /// English. This is the single most common cause of awkward machine-shaped French
        /// in bilingual systems: an English sentence with a value glued onto the end,
        /// translated literally.
        /// </remarks>
        public LocalizedText Format(params object[] arguments)
        {
            if (arguments is null || arguments.Length == 0)
            {
                return this;
            }

            return IsSystemText
                ? SystemText(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture, English, arguments))
                : Create(
                    string.Format(
                        System.Globalization.CultureInfo.GetCultureInfo("en-CA"), English, arguments),
                    string.Format(
                        System.Globalization.CultureInfo.GetCultureInfo("fr-CA"), French, arguments));
        }

        /// <inheritdoc />
        public bool Equals(LocalizedText? other)
        {
            if (other is null)
            {
                return false;
            }

            if (ReferenceEquals(this, other))
            {
                return true;
            }

            return string.Equals(English, other.English, StringComparison.Ordinal)
                && string.Equals(French, other.French, StringComparison.Ordinal)
                && IsSystemText == other.IsSystemText;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj) => Equals(obj as LocalizedText);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                var hash = 17;
                hash = (hash * 31) + English.GetHashCode();
                hash = (hash * 31) + French.GetHashCode();
                hash = (hash * 31) + IsSystemText.GetHashCode();
                return hash;
            }
        }

        /// <inheritdoc />
        public override string ToString() => English;
    }
}
