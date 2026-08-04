using System;
using System.Text;

namespace GrantFlow.Domain.Identifiers
{
    /// <summary>
    /// A Canada Revenue Agency Business Number, used to identify the institution that
    /// administers an award and receives payment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The nine-digit registration number carries a Luhn (modulus 10) check digit. A full
    /// fifteen-character account number extends it with a two-letter programme identifier
    /// and a four-digit reference — for example <c>123456789RC0001</c>.
    /// </para>
    /// <para>
    /// Validating the check digit locally catches transcription errors before they reach a
    /// payment file. A rejected payment batch costs a manual reconciliation cycle and
    /// delays every grant in the batch, not just the one with the typo.
    /// </para>
    /// </remarks>
    public readonly struct BusinessNumber : IEquatable<BusinessNumber>
    {
        private const int RegistrationLength = 9;
        private const int ReferenceLength = 4;

        private BusinessNumber(string registration, string? programIdentifier, string? reference)
        {
            Registration = registration;
            ProgramIdentifier = programIdentifier;
            Reference = reference;
        }

        /// <summary>The nine-digit registration number.</summary>
        public string Registration { get; }

        /// <summary>The two-letter programme identifier, when an account number was supplied.</summary>
        public string? ProgramIdentifier { get; }

        /// <summary>The four-digit programme account reference, when one was supplied.</summary>
        public string? Reference { get; }

        /// <summary>True when this instance holds a value.</summary>
        public bool HasValue => !string.IsNullOrEmpty(Registration);

        /// <summary>True when a full fifteen-character programme account number was supplied.</summary>
        public bool IsProgramAccount => ProgramIdentifier != null && Reference != null;

        /// <summary>The canonical string form.</summary>
        public string Value =>
            !HasValue ? string.Empty
            : IsProgramAccount ? Registration + ProgramIdentifier + Reference
            : Registration;

        /// <summary>
        /// Attempts to parse a Business Number, accepting spaces and hyphens as separators.
        /// </summary>
        public static bool TryParse(string? input, out BusinessNumber result)
        {
            result = default;

            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            var cleaned = Strip(input!);

            if (cleaned.Length != RegistrationLength &&
                cleaned.Length != RegistrationLength + 2 + ReferenceLength)
            {
                return false;
            }

            for (var i = 0; i < RegistrationLength; i++)
            {
                if (cleaned[i] < '0' || cleaned[i] > '9')
                {
                    return false;
                }
            }

            var registration = cleaned.Substring(0, RegistrationLength);

            if (!PassesLuhn(registration))
            {
                return false;
            }

            if (cleaned.Length == RegistrationLength)
            {
                result = new BusinessNumber(registration, null, null);
                return true;
            }

            var programIdentifier = cleaned.Substring(RegistrationLength, 2);
            if (!IsAsciiLetter(programIdentifier[0]) || !IsAsciiLetter(programIdentifier[1]))
            {
                return false;
            }

            var reference = cleaned.Substring(RegistrationLength + 2, ReferenceLength);
            for (var i = 0; i < ReferenceLength; i++)
            {
                if (reference[i] < '0' || reference[i] > '9')
                {
                    return false;
                }
            }

            result = new BusinessNumber(registration, programIdentifier, reference);
            return true;
        }

        /// <summary>Parses a Business Number, throwing when it is not valid.</summary>
        /// <exception cref="FormatException">The number is malformed or the check digit fails.</exception>
        public static BusinessNumber Parse(string input)
        {
            if (!TryParse(input, out var result))
            {
                throw new FormatException(
                    $"'{input}' is not a valid Business Number. Expected nine digits with a valid " +
                    "check digit, optionally followed by a two-letter programme identifier and a " +
                    "four-digit reference, for example 123456789RC0001.");
            }

            return result;
        }

        /// <summary>True when the supplied text is a valid Business Number.</summary>
        public static bool IsValid(string? input) => TryParse(input, out _);

        private static string Strip(string input)
        {
            var builder = new StringBuilder(input.Length);

            foreach (var character in input)
            {
                if (character == ' ' || character == '-' || character == '\t')
                {
                    continue;
                }

                builder.Append(char.ToUpperInvariant(character));
            }

            return builder.ToString();
        }

        private static bool IsAsciiLetter(char value) => value >= 'A' && value <= 'Z';

        /// <summary>
        /// Applies the Luhn modulus 10 algorithm across the nine digits, where the last
        /// digit is the check digit.
        /// </summary>
        internal static bool PassesLuhn(string digits)
        {
            var sum = 0;
            var doubleNext = false;

            for (var i = digits.Length - 1; i >= 0; i--)
            {
                var digit = digits[i] - '0';

                if (doubleNext)
                {
                    digit *= 2;
                    if (digit > 9)
                    {
                        digit -= 9;
                    }
                }

                sum += digit;
                doubleNext = !doubleNext;
            }

            return sum % 10 == 0;
        }

        /// <inheritdoc />
        public bool Equals(BusinessNumber other) =>
            string.Equals(Value, other.Value, StringComparison.Ordinal);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is BusinessNumber other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode() => Value?.GetHashCode() ?? 0;

        /// <summary>Equality.</summary>
        public static bool operator ==(BusinessNumber left, BusinessNumber right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(BusinessNumber left, BusinessNumber right) => !left.Equals(right);

        /// <inheritdoc />
        public override string ToString() => Value;
    }
}
