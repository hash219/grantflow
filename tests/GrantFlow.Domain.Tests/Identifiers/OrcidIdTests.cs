using System;
using GrantFlow.Domain.Identifiers;
using Xunit;

namespace GrantFlow.Domain.Tests.Identifiers
{
    public class OrcidIdTests
    {
        [Theory]
        [InlineData("0000-0002-1825-0097")]
        [InlineData("0000-0001-5109-3700")]
        [InlineData("0000-0002-1694-233X")]
        public void Accepts_identifiers_whose_check_digit_agrees(string input)
        {
            Assert.True(OrcidId.IsValid(input));
        }

        [Fact]
        public void Accepts_the_X_check_character()
        {
            // The check character is computed modulo 11, so one value in eleven cannot be
            // expressed as a digit. Implementations that validate with a digits-only regular
            // expression reject roughly nine per cent of real identifiers.
            var orcid = OrcidId.Parse("0000-0002-1694-233X");

            Assert.Equal("0000-0002-1694-233X", orcid.Value);
        }

        [Theory]
        [InlineData("0000-0002-1825-0098")]
        [InlineData("0000-0002-1825-0096")]
        [InlineData("0000-0002-1852-0097")]
        [InlineData("0000-0002-1825-009X")]
        [InlineData("1000-0002-1825-0097")]
        public void Rejects_a_single_altered_or_transposed_character(string input)
        {
            // The reason for validating at all: a transposition produces a well-formed
            // identifier belonging to a different researcher, or to nobody.
            Assert.False(OrcidId.IsValid(input));
        }

        [Theory]
        [InlineData("0000000218250097")]
        [InlineData("0000 0002 1825 0097")]
        [InlineData("https://orcid.org/0000-0002-1825-0097")]
        [InlineData("http://orcid.org/0000-0002-1825-0097")]
        [InlineData("orcid.org/0000-0002-1825-0097")]
        [InlineData("  0000-0002-1825-0097  ")]
        public void Accepts_every_form_an_applicant_might_paste(string input)
        {
            Assert.True(OrcidId.IsValid(input));
            Assert.Equal("0000-0002-1825-0097", OrcidId.Parse(input).Value);
        }

        [Fact]
        public void Lower_case_x_is_normalised()
        {
            Assert.Equal("0000-0002-1694-233X", OrcidId.Parse("0000-0002-1694-233x").Value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("not-an-orcid")]
        [InlineData("0000-0002-1825")]
        [InlineData("0000-0002-1825-00971")]
        [InlineData("XXXX-XXXX-XXXX-XXXX")]
        public void Rejects_malformed_input(string? input)
        {
            Assert.False(OrcidId.IsValid(input));
        }

        [Fact]
        public void Parse_explains_the_expected_format_when_it_fails()
        {
            var exception = Assert.Throws<FormatException>(() => OrcidId.Parse("0000-0002-1825-0098"));

            Assert.Contains("0000-0002-1825-0097", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void Exposes_the_resolvable_uri()
        {
            Assert.Equal(
                "https://orcid.org/0000-0002-1825-0097",
                OrcidId.Parse("0000-0002-1825-0097").Uri);
        }

        [Fact]
        public void A_default_instance_holds_no_value()
        {
            var empty = default(OrcidId);

            Assert.False(empty.HasValue);
            Assert.Equal(string.Empty, empty.Value);
            Assert.Equal(string.Empty, empty.Uri);
        }

        [Fact]
        public void Equality_ignores_formatting_differences()
        {
            Assert.Equal(
                OrcidId.Parse("0000-0002-1825-0097"),
                OrcidId.Parse("https://orcid.org/0000000218250097"));
        }

        [Fact]
        public void Every_check_character_the_algorithm_can_produce_is_accepted()
        {
            // Walks a family of identifiers wide enough to exercise all eleven possible check
            // values, including X. A validator that quietly rejects one of them fails for a
            // predictable slice of real users, which is the worst kind of intermittent.
            var accepted = 0;

            for (var i = 0; i < 200; i++)
            {
                var body = "000000021825" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
                var check = OrcidIdTestAccess.CheckDigitFor(body);

                if (OrcidId.IsValid(body + check))
                {
                    accepted++;
                }
            }

            Assert.Equal(200, accepted);
        }
    }

    /// <summary>
    /// Recomputes the published check digit independently of the production implementation.
    /// </summary>
    /// <remarks>
    /// Deliberately a second implementation rather than a call into the first. A test that
    /// verifies a checksum by asking the checksum code for the answer verifies nothing.
    /// </remarks>
    internal static class OrcidIdTestAccess
    {
        public static char CheckDigitFor(string fifteenDigits)
        {
            var total = 0;

            foreach (var character in fifteenDigits)
            {
                total = (total + (character - '0')) * 2;
            }

            var result = (12 - (total % 11)) % 11;

            return result == 10 ? 'X' : (char)('0' + result);
        }
    }
}
