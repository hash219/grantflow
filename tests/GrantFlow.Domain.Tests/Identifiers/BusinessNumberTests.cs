using System;
using GrantFlow.Domain.Identifiers;
using Xunit;

namespace GrantFlow.Domain.Tests.Identifiers
{
    public class BusinessNumberTests
    {
        [Theory]
        [InlineData("123456782")]
        [InlineData("987654324")]
        [InlineData("000000000")]
        public void Accepts_numbers_whose_check_digit_agrees(string input)
        {
            Assert.True(BusinessNumber.IsValid(input));
        }

        [Theory]
        [InlineData("123456789")]
        [InlineData("100000000")]
        [InlineData("987654321")]
        public void Rejects_numbers_whose_check_digit_does_not(string input)
        {
            Assert.False(BusinessNumber.IsValid(input));
        }

        [Theory]
        [InlineData("123456782RC0001")]
        [InlineData("123456782RT0001")]
        [InlineData("123456782RP0002")]
        [InlineData("987654324RC0001")]
        public void Accepts_a_full_programme_account_number(string input)
        {
            var number = BusinessNumber.Parse(input);

            Assert.True(number.IsProgramAccount);
            Assert.Equal(input, number.Value);
        }

        [Fact]
        public void Splits_a_programme_account_into_its_parts()
        {
            var number = BusinessNumber.Parse("123456782RC0001");

            Assert.Equal("123456782", number.Registration);
            Assert.Equal("RC", number.ProgramIdentifier);
            Assert.Equal("0001", number.Reference);
        }

        [Theory]
        [InlineData("123 456 782")]
        [InlineData("123-456-782")]
        [InlineData("  123456782  ")]
        [InlineData("123456782 rc 0001")]
        public void Tolerates_the_separators_people_actually_type(string input)
        {
            Assert.True(BusinessNumber.IsValid(input));
        }

        [Fact]
        public void Normalises_a_lower_case_programme_identifier()
        {
            Assert.Equal("123456782RC0001", BusinessNumber.Parse("123456782rc0001").Value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("12345678")]
        [InlineData("1234567823")]
        [InlineData("12345678A")]
        [InlineData("123456782R0001")]
        [InlineData("123456782RC001")]
        [InlineData("123456782RCXXXX")]
        [InlineData("123456782110001")]
        public void Rejects_malformed_input(string? input)
        {
            Assert.False(BusinessNumber.IsValid(input));
        }

        [Fact]
        public void Parse_explains_the_expected_format_when_it_fails()
        {
            var exception = Assert.Throws<FormatException>(() => BusinessNumber.Parse("123456789"));

            Assert.Contains("123456789RC0001", exception.Message, StringComparison.Ordinal);
        }

        [Fact]
        public void A_default_instance_holds_no_value()
        {
            var empty = default(BusinessNumber);

            Assert.False(empty.HasValue);
            Assert.False(empty.IsProgramAccount);
            Assert.Equal(string.Empty, empty.Value);
        }

        [Fact]
        public void A_registration_number_is_not_a_programme_account()
        {
            var number = BusinessNumber.Parse("123456782");

            Assert.True(number.HasValue);
            Assert.False(number.IsProgramAccount);
            Assert.Null(number.ProgramIdentifier);
        }

        [Fact]
        public void Equality_ignores_separators()
        {
            Assert.Equal(BusinessNumber.Parse("123456782"), BusinessNumber.Parse("123 456 782"));
        }

        [Fact]
        public void Catches_every_single_digit_error_in_a_valid_number()
        {
            // The property that justifies the check digit: any one wrong digit is detected.
            // This is the failure the validation exists to prevent — a payment file that is
            // structurally fine and addressed to nobody.
            const string valid = "123456782";

            for (var position = 0; position < valid.Length; position++)
            {
                for (var replacement = '0'; replacement <= '9'; replacement++)
                {
                    if (valid[position] == replacement)
                    {
                        continue;
                    }

                    var corrupted = valid.Substring(0, position) + replacement + valid.Substring(position + 1);

                    Assert.False(
                        BusinessNumber.IsValid(corrupted),
                        $"A single-digit error at position {position} went undetected: {corrupted}");
                }
            }
        }

        [Fact]
        public void Catches_adjacent_transpositions_where_the_digits_differ()
        {
            // Luhn detects all transpositions of adjacent digits except 0↔9, which is a known
            // and accepted limitation of the algorithm rather than a defect in this code.
            const string valid = "123456782";

            for (var position = 0; position < valid.Length - 1; position++)
            {
                var first = valid[position];
                var second = valid[position + 1];

                if (first == second)
                {
                    continue;
                }

                var pair = new[] { first, second };
                Array.Sort(pair);

                if (pair[0] == '0' && pair[1] == '9')
                {
                    continue;
                }

                var transposed =
                    valid.Substring(0, position) + second + first + valid.Substring(position + 2);

                Assert.False(
                    BusinessNumber.IsValid(transposed),
                    $"A transposition at position {position} went undetected: {transposed}");
            }
        }
    }
}
