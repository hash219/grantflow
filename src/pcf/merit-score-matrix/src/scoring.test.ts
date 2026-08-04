import { describe, expect, it } from 'vitest';

import {
  evaluate,
  formatScore,
  progressAnnouncement,
  roundTo,
  weightedScore,
  type Rubric,
} from './scoring';

const rubric: Rubric = {
  criteria: [
    { code: 'EXCELLENCE', label: { en: 'Excellence', fr: 'Excellence' }, weight: 1 },
    { code: 'MERIT', label: { en: 'Merit', fr: 'Mérite' }, weight: 1 },
    { code: 'TRAINING', label: { en: 'Training', fr: 'Formation' }, weight: 1 },
  ],
  minimumScore: 0,
  maximumScore: 10,
};

describe('roundTo', () => {
  it.each([
    [1.005, 2, 1.01],
    [2.675, 2, 2.68],
    [1.004, 2, 1.0],
    [-1.005, 2, -1.01],
    [8.33335, 4, 8.3334],
    [0, 2, 0],
  ])('rounds %s to %s places as %s, half away from zero', (value, places, expected) => {
    // Math.round alone fails the first two cases: 1.005 * 100 is 100.49999999999999 in
    // binary floating point, so the naive implementation returns 1.00 and nobody notices
    // until a total is a cent out.
    expect(roundTo(value, places)).toBe(expected);
  });

  it('leaves non-finite values alone rather than producing NaN arithmetic', () => {
    expect(roundTo(Number.NaN)).toBeNaN();
    expect(roundTo(Number.POSITIVE_INFINITY)).toBe(Number.POSITIVE_INFINITY);
  });
});

describe('weightedScore', () => {
  it('computes the weighted mean of a complete assessment', () => {
    expect(weightedScore(rubric, { EXCELLENCE: 9, MERIT: 6, TRAINING: 3 })).toBe(6);
  });

  it('honours unequal weights', () => {
    const weighted: Rubric = {
      ...rubric,
      criteria: [
        { code: 'A', label: { en: 'A', fr: 'A' }, weight: 5 },
        { code: 'B', label: { en: 'B', fr: 'B' }, weight: 3 },
        { code: 'C', label: { en: 'C', fr: 'C' }, weight: 2 },
      ],
    };

    expect(weightedScore(weighted, { A: 10, B: 5, C: 0 })).toBe(6.5);
  });

  it('returns null while a criterion is unscored', () => {
    // Treating the missing criterion as zero would penalise the application for the
    // reviewer's omission; skipping it would silently reweight the rest. The grid shows no
    // total instead, which is the only honest option.
    expect(weightedScore(rubric, { EXCELLENCE: 9, MERIT: 6 })).toBeNull();
  });

  it('returns null for an empty rubric rather than dividing by zero', () => {
    expect(weightedScore({ ...rubric, criteria: [] }, {})).toBeNull();
  });

  it('returns null when the weights sum to zero', () => {
    const zeroed: Rubric = {
      ...rubric,
      criteria: rubric.criteria.map((c) => ({ ...c, weight: 0 })),
    };

    expect(weightedScore(zeroed, { EXCELLENCE: 5, MERIT: 5, TRAINING: 5 })).toBeNull();
  });

  it('rejects a non-finite entry instead of propagating NaN into the total', () => {
    expect(weightedScore(rubric, { EXCELLENCE: Number.NaN, MERIT: 6, TRAINING: 3 })).toBeNull();
  });
});

describe('evaluate', () => {
  it('reports a complete assessment as complete', () => {
    const result = evaluate(rubric, { EXCELLENCE: 8, MERIT: 8, TRAINING: 8 });

    expect(result.isComplete).toBe(true);
    expect(result.problems).toHaveLength(0);
    expect(result.weighted).toBe(8);
    expect(result.scoredCount).toBe(3);
  });

  it('reports every problem at once rather than the first', () => {
    const result = evaluate(rubric, { EXCELLENCE: 99, MERIT: undefined, TRAINING: -1 });

    expect(result.problems).toHaveLength(3);
    expect(result.problems.map((p) => p.kind).sort()).toEqual([
      'missing',
      'out-of-range',
      'out-of-range',
    ]);
  });

  it('names the criterion in both official languages', () => {
    const result = evaluate(rubric, { EXCELLENCE: 8, MERIT: 8 });
    const problem = result.problems[0];

    expect(problem?.message.en).toContain('Training');
    expect(problem?.message.fr).toContain('Formation');
    expect(problem?.message.en).not.toBe(problem?.message.fr);
  });

  it('accepts the exact bounds of the scale', () => {
    const result = evaluate(rubric, { EXCELLENCE: 0, MERIT: 10, TRAINING: 5 });

    expect(result.problems).toHaveLength(0);
  });

  it('withholds a total while any entry is invalid', () => {
    expect(evaluate(rubric, { EXCELLENCE: 11, MERIT: 8, TRAINING: 8 }).weighted).toBeNull();
  });
});

describe('formatScore', () => {
  it('uses a comma as the decimal separator in French', () => {
    // French Canadian convention. An English-only reviewer reads straight past this.
    expect(formatScore(7.25, 'fr')).toContain(',');
  });

  it('uses a point as the decimal separator in English', () => {
    expect(formatScore(7.25, 'en')).toContain('.');
  });

  it('shows a dash rather than a zero when there is no score', () => {
    // Rendering an absent total as 0.00 tells the reviewer their unfinished assessment
    // scored nothing, which is both wrong and alarming.
    expect(formatScore(null, 'en')).toBe('—');
    expect(formatScore(null, 'fr')).toBe('—');
  });
});

describe('progressAnnouncement', () => {
  it('announces progress while the assessment is incomplete', () => {
    const result = evaluate(rubric, { EXCELLENCE: 8 });

    expect(progressAnnouncement(result, 'en')).toBe('1 of 3 criteria scored.');
    expect(progressAnnouncement(result, 'fr')).toContain('1 critère(s) sur 3');
  });

  it('announces the total once the assessment is complete', () => {
    const result = evaluate(rubric, { EXCELLENCE: 8, MERIT: 8, TRAINING: 8 });

    // Announced through a live region, because a visual "3 of 4" counter that updates
    // silently conveys nothing to a reviewer using a screen reader.
    expect(progressAnnouncement(result, 'en')).toContain('Assessment complete');
    expect(progressAnnouncement(result, 'fr')).toContain('Évaluation complète');
  });
});
