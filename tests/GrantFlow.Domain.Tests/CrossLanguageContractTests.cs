using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using GrantFlow.Domain.PeerReview;
using GrantFlow.Domain.Tests.TestData;
using Xunit;

namespace GrantFlow.Domain.Tests
{
    /// <summary>
    /// The C# half of a contract shared with the TypeScript scoring grid.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reviewer's weighted total is computed twice: once in the browser, so the number
    /// moves as they type, and once here, because a value a browser sent is not evidence of
    /// anything. That duplication cannot be removed — it is the price of a responsive form
    /// over an authoritative record.
    /// </para>
    /// <para>
    /// What can be removed is the drift. This test and
    /// <c>src/pcf/merit-score-matrix/src/scoring.contract.test.ts</c> read the same fixture,
    /// so a change to either implementation that moves a result fails a build in the other
    /// language, on the pull request that made it.
    /// </para>
    /// <para>
    /// Without this, the two agree until someone changes a rounding mode, and the symptom
    /// surfaces months later as a reviewer insisting the score on their screen was not the
    /// score in the file. That is a conversation about trust in the system, and it is not
    /// won by explaining floating-point arithmetic.
    /// </para>
    /// </remarks>
    public class CrossLanguageContractTests
    {
        private static readonly JsonSerializerOptions JsonOptions =
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        private static readonly ContractFixture Fixture = LoadFixture();

        [Fact]
        public void The_fixture_is_present_and_populated()
        {
            // A contract test that silently reads an empty file passes forever and proves
            // nothing. This is the assertion that keeps the rest of the class honest.
            Assert.True(
                Fixture.Cases.Count > 10,
                $"Expected a substantial fixture; found {Fixture.Cases.Count} case(s).");
        }

        [Fact]
        public void Both_implementations_round_to_the_same_precision()
        {
            Assert.Equal(MeritScoringOptions.Default.RoundingDecimals, Fixture.RoundingDecimals);
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void The_domain_matches_the_agreed_result(string name, int index)
        {
            var testCase = Fixture.Cases[index];

            var rubric = BuildRubric(testCase.Weights);
            var assessment = BuildAssessment(testCase.Scores);

            var actual = decimal.Round(
                assessment.WeightedScore(rubric),
                Fixture.RoundingDecimals,
                MidpointRounding.AwayFromZero);

            Assert.Equal(testCase.ExpectedWeighted, actual);
            Assert.NotEmpty(name);
        }

        public static IEnumerable<object[]> Cases() =>
            Fixture.Cases.Select((testCase, index) => new object[] { testCase.Name, index });

        /// <summary>
        /// Builds a rubric from relative weights.
        /// </summary>
        /// <remarks>
        /// The fixture states weights as whole numbers and both sides normalise them. Stating
        /// them as decimal fractions instead would import a disagreement that has nothing to
        /// do with the formula: 0.3333333333 is a different number in C# decimal and
        /// JavaScript double, and the test would fail for a reason no reader could act on.
        /// </remarks>
        private static Rubric BuildRubric(IReadOnlyList<decimal> weights)
        {
            var total = weights.Sum();

            return new Rubric(weights.Select((weight, index) => new RubricCriterion(
                $"C{index}",
                Build.Text($"Criterion {index}"),
                weight / total)));
        }

        private static ReviewerAssessment BuildAssessment(IReadOnlyList<decimal> scores) =>
            new ReviewerAssessment(
                Build.Id(1),
                Build.Id(2),
                scores.Select((score, index) => new CriterionScore($"C{index}", score)));

        private static ContractFixture LoadFixture()
        {
            var path = Path.Combine(AppContext.BaseDirectory, "fixtures", "merit-scoring-cases.json");

            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    "The shared scoring fixture was not copied to the test output. Check the " +
                    "None/CopyToOutputDirectory item in GrantFlow.Domain.Tests.csproj.",
                    path);
            }

            var fixture = JsonSerializer.Deserialize<ContractFixture>(File.ReadAllText(path), JsonOptions);

            return fixture ?? throw new InvalidOperationException("The shared scoring fixture is empty.");
        }

        private sealed class ContractFixture
        {
            [JsonPropertyName("roundingDecimals")]
            public int RoundingDecimals { get; set; }

            [JsonPropertyName("cases")]
            public List<ContractCase> Cases { get; set; } = new List<ContractCase>();
        }

        private sealed class ContractCase
        {
            [JsonPropertyName("name")]
            public string Name { get; set; } = string.Empty;

            [JsonPropertyName("weights")]
            public List<decimal> Weights { get; set; } = new List<decimal>();

            [JsonPropertyName("scores")]
            public List<decimal> Scores { get; set; } = new List<decimal>();

            [JsonPropertyName("expectedWeighted")]
            public decimal ExpectedWeighted { get; set; }
        }
    }
}
