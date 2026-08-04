import { describe, expect, it } from 'vitest';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';

import { ROUNDING_DECIMALS, roundTo, weightedScore, type Rubric } from './scoring';

/**
 * The cross-language contract.
 *
 * The same fixture is read by GrantFlow.Domain.Tests/CrossLanguageContractTests.cs. Two
 * implementations of one formula — one in C# decimal, one in JavaScript double — is a
 * duplication that has to exist, because the reviewer needs the total to move as they type
 * and the server cannot trust a number a browser sent.
 *
 * Duplications that have to exist are the ones that drift. This is what stops it: a change
 * to either implementation that moves a result fails a build in the other language, on the
 * pull request that made it, rather than surfacing as a reviewer arguing that the score on
 * their screen was not the score in the file.
 */

interface ContractCase {
  readonly name: string;
  readonly weights: readonly number[];
  readonly scores: readonly number[];
  readonly expectedWeighted: number;
}

interface ContractFixture {
  readonly roundingDecimals: number;
  readonly cases: readonly ContractCase[];
}

const here = dirname(fileURLToPath(import.meta.url));
const fixturePath = resolve(here, '../../../../tests/fixtures/merit-scoring-cases.json');
const fixture = JSON.parse(readFileSync(fixturePath, 'utf8')) as ContractFixture;

function rubricFrom(weights: readonly number[]): Rubric {
  return {
    criteria: weights.map((weight, index) => ({
      code: `C${index}`,
      label: { en: `Criterion ${index}`, fr: `Critère ${index}` },
      weight,
    })),
    minimumScore: 0,
    maximumScore: 10,
  };
}

function scoresFrom(values: readonly number[]): Record<string, number> {
  return Object.fromEntries(values.map((value, index) => [`C${index}`, value]));
}

describe('cross-language scoring contract', () => {
  it('reads a fixture with cases in it', () => {
    // A contract test that silently reads an empty file passes forever and proves nothing.
    expect(fixture.cases.length).toBeGreaterThan(10);
  });

  it('agrees with the server on the rounding precision', () => {
    // If the two sides round to different precision they will disagree on exactly the
    // values that repeat — which is most of them.
    expect(fixture.roundingDecimals).toBe(ROUNDING_DECIMALS);
  });

  it.each(fixture.cases.map((testCase) => [testCase.name, testCase] as const))(
    'matches the server for: %s',
    (_name, testCase) => {
      const actual = weightedScore(rubricFrom(testCase.weights), scoresFrom(testCase.scores));

      expect(actual).not.toBeNull();
      expect(actual).toBeCloseTo(testCase.expectedWeighted, ROUNDING_DECIMALS);
    },
  );

  it.each(fixture.cases.map((testCase) => [testCase.name, testCase] as const))(
    'is exact to the stated precision for: %s',
    (_name, testCase) => {
      const actual = weightedScore(rubricFrom(testCase.weights), scoresFrom(testCase.scores));

      // toBeCloseTo tolerates a half-unit at the last place, which would hide a genuine
      // one-unit disagreement in the final digit. Comparing the rounded values exactly does
      // not.
      expect(roundTo(actual as number)).toBe(roundTo(testCase.expectedWeighted));
    },
  );
});
