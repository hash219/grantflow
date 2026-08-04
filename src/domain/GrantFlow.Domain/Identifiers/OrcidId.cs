using System;
using System.Text;

namespace GrantFlow.Domain.Identifiers
{
    /// <summary>
    /// An ORCID iD — the persistent digital identifier used to disambiguate researchers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// ORCID iDs carry an ISO 7064 MOD 11-2 check digit. Validating it locally means a
    /// mistyped identifier is caught at the point of entry, in the applicant's browser,
    /// instead of becoming a failed lookup against an external registry — or worse, a
    /// silent mismatch that attaches one researcher's publication record to another
    /// researcher's application.
    /// </para>
    /// <para>
    /// This is the pattern for every external identifier in the solution: validate
    /// structure and checksum locally and synchronously; resolve against the authoritative
    /// registry asynchronously. Never make a user wait on someone else's uptime to find
    /// out they transposed two digits.
    /// </para>
    /// </remarks>
    public readonly struct OrcidId : IEquatable<OrcidId>
    {
        private const int DigitCount = 16;

        private OrcidId(string digits)
        {
            Digits = digits;
        }

        /// <summary>The sixteen characters, without separators. The last may be <c>X</c>.</summary>
        public string Digits { get; }

        /// <summary>True when this instance holds a value.</summary>
        public bool HasValue => !string.IsNullOrEmpty(Digits);

        /// <summary>The canonical hyphenated form, for example <c>0000-0002-1825-0097</c>.</summary>
        public string Value
        {
            get
            {
                if (!HasValue)
                {
                    return string.Empty;
                }

                var builder = new StringBuilder(19);
                for (var i = 0; i < DigitCount; i++)
                {
                    if (i > 0 && i % 4 == 0)
                    {
                        builder.Append('-');
                    }

                    builder.Append(Digits[i]);
                }

                return builder.ToString();
            }
        }

        /// <summary>The resolvable URI form.</summary>
        public string Uri => HasValue ? "https://orcid.org/" + Value : string.Empty;

        /// <summary>
        /// Attempts to parse an ORCID iD in any accepted form: hyphenated, unhyphenated, or
        /// as a full <c>https://orcid.org/…</c> URI.
        /// </summary>
        /// <returns>True when the input is structurally valid and the check digit agrees.</returns>
        public static bool TryParse(string? input, out OrcidId result)
        {
            result = default;

            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            var normalized = Normalize(input!);

            if (normalized.Length != DigitCount)
            {
                return false;
            }

            for (var i = 0; i < DigitCount - 1; i++)
            {
                if (normalized[i] < '0' || normalized[i] > '9')
                {
                    return false;
                }
            }

            var last = normalized[DigitCount - 1];
            if ((last < '0' || last > '9') && last != 'X')
            {
                return false;
            }

            if (ComputeCheckDigit(normalized) != last)
            {
                return false;
            }

            result = new OrcidId(normalized);
            return true;
        }

        /// <summary>Parses an ORCID iD, throwing when it is not valid.</summary>
        /// <exception cref="FormatException">The identifier is malformed or the check digit fails.</exception>
        public static OrcidId Parse(string input)
        {
            if (!TryParse(input, out var result))
            {
                throw new FormatException(
                    $"'{input}' is not a valid ORCID iD. Expected sixteen characters with a valid " +
                    "ISO 7064 MOD 11-2 check digit, for example 0000-0002-1825-0097.");
            }

            return result;
        }

        /// <summary>True when the supplied text is a valid ORCID iD.</summary>
        public static bool IsValid(string? input) => TryParse(input, out _);

        private static string Normalize(string input)
        {
            var builder = new StringBuilder(DigitCount);

            foreach (var character in input)
            {
                if (character >= '0' && character <= '9')
                {
                    builder.Append(character);
                }
                else if (character == 'X' || character == 'x')
                {
                    builder.Append('X');
                }

                // Hyphens, spaces, and the https://orcid.org/ prefix are discarded. The
                // prefix contains no digits or 'x', so stripping non-significant characters
                // is sufficient and avoids brittle prefix matching.
            }

            return builder.ToString();
        }

        /// <summary>
        /// Computes the ISO 7064 MOD 11-2 check character over the first fifteen digits.
        /// </summary>
        /// <remarks>
        /// The published algorithm: running total starts at zero; for each digit, add it to
        /// the total and double the result; the check value is <c>(12 - total mod 11) mod 11</c>,
        /// rendered as <c>X</c> when it equals ten.
        /// </remarks>
        internal static char ComputeCheckDigit(string sixteenCharacters)
        {
            var total = 0;

            for (var i = 0; i < DigitCount - 1; i++)
            {
                var digit = sixteenCharacters[i] - '0';
                total = (total + digit) * 2;
            }

            var remainder = total % 11;
            var check = (12 - remainder) % 11;

            return check == 10 ? 'X' : (char)('0' + check);
        }

        /// <inheritdoc />
        public bool Equals(OrcidId other) =>
            string.Equals(Digits, other.Digits, StringComparison.Ordinal);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is OrcidId other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => Digits?.GetHashCode() ?? 0;

        /// <summary>Equality.</summary>
        public static bool operator ==(OrcidId left, OrcidId right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(OrcidId left, OrcidId right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => Value;
    }
}
