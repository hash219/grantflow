using System;

namespace GrantFlow.Domain.Common
{
    /// <summary>
    /// The two official languages of Canada, as used for all user-facing content.
    /// </summary>
    /// <remarks>
    /// This enum is deliberately closed. A third value would silently create content that
    /// no part of the solution knows how to render, and would defeat the completeness
    /// checks in <see cref="LocalizedText"/>.
    /// </remarks>
    public enum Language
    {
        /// <summary>English (en-CA).</summary>
        English = 0,

        /// <summary>French (fr-CA).</summary>
        French = 1
    }

    /// <summary>
    /// Conversions between <see cref="Language"/> and the identifiers used by
    /// Dataverse, .NET culture names, and HTML <c>lang</c> attributes.
    /// </summary>
    public static class LanguageCodes
    {
        /// <summary>Dataverse / Microsoft locale ID for English (United States base language).</summary>
        public const int EnglishLcid = 1033;

        /// <summary>Dataverse / Microsoft locale ID for French (France base language).</summary>
        public const int FrenchLcid = 1036;

        /// <summary>Returns the Microsoft locale ID (LCID) for a language.</summary>
        public static int ToLcid(Language language) =>
            language == Language.French ? FrenchLcid : EnglishLcid;

        /// <summary>
        /// Maps a Dataverse user's LCID onto a supported language, defaulting to English
        /// for any locale the solution does not publish content in.
        /// </summary>
        /// <remarks>
        /// Defaulting rather than throwing is intentional: a user whose personal locale is
        /// set to something unexpected should still be able to use the application. The
        /// alternative — an exception inside a plugin — would block their work entirely.
        /// </remarks>
        public static Language FromLcid(int lcid) =>
            lcid == FrenchLcid ? Language.French : Language.English;

        /// <summary>Returns the culture name used for formatting, for example <c>fr-CA</c>.</summary>
        public static string ToCultureName(Language language) =>
            language == Language.French ? "fr-CA" : "en-CA";

        /// <summary>
        /// Returns the value for an HTML <c>lang</c> attribute.
        /// </summary>
        /// <remarks>
        /// Required for WCAG conformance. It matters most on pages where both languages
        /// appear — a bilingual page with a single page-level <c>lang</c> causes screen
        /// readers to pronounce the other language with the wrong phoneme set.
        /// </remarks>
        public static string ToHtmlLang(Language language) =>
            language == Language.French ? "fr-CA" : "en-CA";

        /// <summary>Returns the opposite official language.</summary>
        public static Language Other(Language language) =>
            language == Language.French ? Language.English : Language.French;

        /// <summary>Parses a language tag such as <c>fr</c>, <c>fr-CA</c> or <c>en-CA</c>.</summary>
        /// <exception cref="ArgumentException">The tag is null, empty, or not an official language.</exception>
        public static Language Parse(string languageTag)
        {
            if (string.IsNullOrWhiteSpace(languageTag))
            {
                throw new ArgumentException("A language tag is required.", nameof(languageTag));
            }

            var trimmed = languageTag.Trim();

            if (trimmed.StartsWith("fr", StringComparison.OrdinalIgnoreCase))
            {
                return Language.French;
            }

            if (trimmed.StartsWith("en", StringComparison.OrdinalIgnoreCase))
            {
                return Language.English;
            }

            throw new ArgumentException(
                $"'{languageTag}' is not one of Canada's official languages.", nameof(languageTag));
        }
    }
}
