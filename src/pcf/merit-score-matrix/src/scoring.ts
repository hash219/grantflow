/**
 * Client-side scoring arithmetic for the reviewer grid.
 *
 * This is the browser half of a calculation that also exists in C#. That duplication is
 * deliberate and unavoidable: the reviewer needs the total to move as they type, and the
 * server has to recompute it because a number a browser sent is not evidence of anything.
 *
 * What is avoidable is the two halves drifting apart. `scoring.contract.test.ts` and the
 * matching C# test both read `tests/fixtures/merit-scoring-cases.json`, so a change to
 * either implementation that moves a result fails a build in the other language.
 *
 * Nothing in this file touches the DOM or the Power Apps framework, which is what makes it
 * testable in milliseconds without a harness.
 */

/** A dimension a proposal is assessed against. */
export interface Criterion {
  /** Stable code, matching the server-side rubric. */
  readonly code: string;
  /** Label in both official languages. */
  readonly label: { readonly en: string; readonly fr: string };
  /** Relative weight. Normalised against the sum of all weights. */
  readonly weight: number;
}

/** The scoring scheme in force for a competition. */
export interface Rubric {
  readonly criteria: readonly Criterion[];
  readonly minimumScore: number;
  readonly maximumScore: number;
}

/** Scores entered so far, keyed by criterion code. Absent means not yet scored. */
export type ScoreEntry = Readonly<Record<string, number | undefined>>;

/** A problem with what has been entered. */
export interface ScoreProblem {
  readonly criterionCode: string;
  readonly kind: 'missing' | 'out-of-range' | 'not-a-number';
  readonly message: { readonly en: string; readonly fr: string };
}

/** The outcome of evaluating what the reviewer has entered. */
export interface ScoringResult {
  /** The weighted total, or null while the assessment is incomplete. */
  readonly weighted: number | null;
  /** How many criteria have a usable score. */
  readonly scoredCount: number;
  /** How many criteria the rubric defines. */
  readonly totalCount: number;
  /** Everything wrong with what has been entered so far. */
  readonly problems: readonly ScoreProblem[];
  /** True when every criterion has a usable score. */
  readonly isComplete: boolean;
}

/** Decimal places results are rounded to. Matches the server and the shared fixture. */
export const ROUNDING_DECIMALS = 4;

/**
 * Rounds half away from zero, the way money and scores are conventionally rounded.
 *
 * `Math.round` rounds half up, which sends negative halves the wrong way, and floating-point
 * representation makes the naive multiply-round-divide fail on values that look exact:
 * `1.005 * 100` is `100.49999999999999`, so `Math.round` returns `1.00`. Nudging by one
 * unit in the last place before rounding corrects for the shortfall without affecting
 * values that were already representable.
 */
export function roundTo(value: number, decimals: number = ROUNDING_DECIMALS): number {
  if (!Number.isFinite(value)) {
    return value;
  }

  const factor = 10 ** decimals;
  const magnitude = Math.round(Math.abs(value) * factor * (1 + Number.EPSILON)) / factor;

  return value < 0 ? -magnitude : magnitude;
}

/**
 * Computes the weighted total of a complete set of scores.
 *
 * Returns null rather than a partial total when a criterion has not been scored. Treating a
 * missing criterion as zero would penalise the application for the reviewer's omission;
 * skipping it would silently reweight the criteria that remain. Both are wrong, so the grid
 * shows no total until the assessment is complete.
 */
export function weightedScore(rubric: Rubric, scores: ScoreEntry): number | null {
  if (rubric.criteria.length === 0) {
    return null;
  }

  const totalWeight = rubric.criteria.reduce((sum, criterion) => sum + criterion.weight, 0);

  if (totalWeight <= 0) {
    return null;
  }

  let accumulated = 0;

  for (const criterion of rubric.criteria) {
    const score = scores[criterion.code];

    if (score === undefined || !Number.isFinite(score)) {
      return null;
    }

    accumulated += score * criterion.weight;
  }

  return roundTo(accumulated / totalWeight);
}

/** Evaluates what the reviewer has entered and reports everything wrong with it at once. */
export function evaluate(rubric: Rubric, scores: ScoreEntry): ScoringResult {
  const problems: ScoreProblem[] = [];
  let scoredCount = 0;

  for (const criterion of rubric.criteria) {
    const score = scores[criterion.code];

    if (score === undefined) {
      problems.push({
        criterionCode: criterion.code,
        kind: 'missing',
        message: {
          en: `${criterion.label.en} has not been scored.`,
          fr: `${criterion.label.fr} n'a pas été noté.`,
        },
      });
      continue;
    }

    if (!Number.isFinite(score)) {
      problems.push({
        criterionCode: criterion.code,
        kind: 'not-a-number',
        message: {
          en: `${criterion.label.en} must be a number.`,
          fr: `${criterion.label.fr} doit être un nombre.`,
        },
      });
      continue;
    }

    if (score < rubric.minimumScore || score > rubric.maximumScore) {
      problems.push({
        criterionCode: criterion.code,
        kind: 'out-of-range',
        message: {
          en: `${criterion.label.en} must be between ${rubric.minimumScore} and ${rubric.maximumScore}.`,
          fr: `${criterion.label.fr} doit se situer entre ${rubric.minimumScore} et ${rubric.maximumScore}.`,
        },
      });
      continue;
    }

    scoredCount += 1;
  }

  const isComplete = scoredCount === rubric.criteria.length && rubric.criteria.length > 0;

  return {
    weighted: isComplete ? weightedScore(rubric, scores) : null,
    scoredCount,
    totalCount: rubric.criteria.length,
    problems,
    isComplete,
  };
}

/**
 * Formats a score for display in the requested official language.
 *
 * French Canadian convention uses a comma as the decimal separator. Getting this wrong is
 * the sort of defect an English-only reviewer reads straight past.
 */
export function formatScore(value: number | null, language: 'en' | 'fr'): string {
  if (value === null) {
    return language === 'fr' ? '—' : '—';
  }

  return value.toLocaleString(language === 'fr' ? 'fr-CA' : 'en-CA', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
}

/**
 * Builds the accessible progress announcement for the grid.
 *
 * Announced through a live region rather than shown only as a visual counter. A reviewer
 * using a screen reader gets no signal at all from a "3 of 4" caption that updates
 * silently — the information exists on screen and does not reach them.
 */
export function progressAnnouncement(result: ScoringResult, language: 'en' | 'fr'): string {
  if (language === 'fr') {
    return result.isComplete
      ? `Évaluation complète. Note pondérée : ${formatScore(result.weighted, 'fr')}.`
      : `${result.scoredCount} critère(s) sur ${result.totalCount} notés.`;
  }

  return result.isComplete
    ? `Assessment complete. Weighted score ${formatScore(result.weighted, 'en')}.`
    : `${result.scoredCount} of ${result.totalCount} criteria scored.`;
}
