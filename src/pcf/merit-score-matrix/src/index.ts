import { evaluate, progressAnnouncement, type Criterion, type Rubric, type ScoringResult } from './scoring';

/**
 * The reviewer scoring grid.
 *
 * A PCF control gets handed a bare `HTMLDivElement` and everything inside it is the
 * author's responsibility — including all of the accessibility the platform provides for
 * free on a standard form control. That is the trade this control is making, and the
 * reason the DOM below is more careful than it first appears: a fieldset with a legend so
 * the criteria are announced as a group, a real label per input, `aria-describedby`
 * pointing at the error text, and a live region so a screen reader user learns the total
 * changed without having to go looking for it.
 *
 * All arithmetic lives in `scoring.ts`, which touches neither the DOM nor the framework
 * and is covered by a suite that runs in milliseconds — including a contract test proving
 * it agrees with the C# implementation.
 */
export class MeritScoreMatrix implements ComponentFramework.StandardControl<IInputs, IOutputs> {
  private container!: HTMLDivElement;
  private notifyOutputChanged!: () => void;

  private rubric: Rubric = { criteria: [], minimumScore: 0, maximumScore: 10 };
  private scores: Record<string, number | undefined> = {};
  private language: 'en' | 'fr' = 'en';

  private liveRegion!: HTMLParagraphElement;
  private totalValue!: HTMLOutputElement;
  private readonly inputs = new Map<string, HTMLInputElement>();
  private readonly errorNodes = new Map<string, HTMLParagraphElement>();

  /** Bound so the same function reference can be removed in destroy. */
  private readonly onInput = (event: Event): void => this.handleInput(event);

  public init(
    context: ComponentFramework.Context<IInputs>,
    notifyOutputChanged: () => void,
    _state: ComponentFramework.Dictionary,
    container: HTMLDivElement,
  ): void {
    this.container = container;
    this.notifyOutputChanged = notifyOutputChanged;

    // 1036 is French. Read from the user's own settings rather than the organisation's
    // base language, which is the difference between a bilingual system and an English one
    // with French strings in it.
    this.language = context.userSettings.languageId === 1036 ? 'fr' : 'en';

    this.readConfiguration(context);
    this.render();
  }

  public updateView(context: ComponentFramework.Context<IInputs>): void {
    const previousCriteria = this.rubric.criteria.map((c) => c.code).join('|');

    this.readConfiguration(context);

    // The DOM is rebuilt only when the rubric itself changes. Rebuilding on every
    // updateView — which fires on any bound-column change anywhere on the form — would
    // destroy the input the reviewer is currently typing in and throw away their focus.
    if (this.rubric.criteria.map((c) => c.code).join('|') !== previousCriteria) {
      this.render();
      return;
    }

    this.refresh();
  }

  public getOutputs(): IOutputs {
    const result = evaluate(this.rubric, this.scores);

    return {
      weightedScore: result.weighted ?? undefined,
      scoresJson: JSON.stringify(this.scores),
    };
  }

  public destroy(): void {
    // Listeners are removed explicitly. A control that leaves them attached leaks a little
    // on every form navigation, and a model-driven app is a single page a user never
    // reloads.
    for (const input of this.inputs.values()) {
      input.removeEventListener('input', this.onInput);
    }

    this.inputs.clear();
    this.errorNodes.clear();
    this.container.replaceChildren();
  }

  private readConfiguration(context: ComponentFramework.Context<IInputs>): void {
    const minimum = context.parameters.minimumScore?.raw ?? 0;
    const maximum = context.parameters.maximumScore?.raw ?? 10;

    this.rubric = {
      criteria: this.parseCriteria(context.parameters.rubricJson?.raw),
      minimumScore: minimum,
      maximumScore: maximum > minimum ? maximum : minimum + 10,
    };

    this.scores = this.parseScores(context.parameters.scoresJson?.raw);
  }

  /**
   * Reads the rubric from its configuration column.
   *
   * Configuration arrives as a string that someone typed. Malformed JSON renders an empty
   * grid with a visible message rather than throwing: an exception inside a PCF control
   * takes out the section of the form it sits in, and the reviewer is left with a blank
   * area and no explanation.
   */
  private parseCriteria(raw: string | null | undefined): Criterion[] {
    if (!raw) {
      return [];
    }

    try {
      const parsed: unknown = JSON.parse(raw);

      if (!Array.isArray(parsed)) {
        return [];
      }

      return parsed.flatMap((entry): Criterion[] => {
        if (typeof entry !== 'object' || entry === null) {
          return [];
        }

        const candidate = entry as Record<string, unknown>;
        const code = candidate['code'];
        const weight = candidate['weight'];
        const label = candidate['label'] as Record<string, unknown> | undefined;

        if (typeof code !== 'string' || typeof weight !== 'number') {
          return [];
        }

        return [
          {
            code,
            weight,
            label: {
              en: typeof label?.['en'] === 'string' ? (label['en'] as string) : code,
              fr: typeof label?.['fr'] === 'string' ? (label['fr'] as string) : code,
            },
          },
        ];
      });
    } catch {
      return [];
    }
  }

  private parseScores(raw: string | null | undefined): Record<string, number | undefined> {
    if (!raw) {
      return {};
    }

    try {
      const parsed: unknown = JSON.parse(raw);

      if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
        return {};
      }

      const result: Record<string, number | undefined> = {};

      for (const [key, value] of Object.entries(parsed as Record<string, unknown>)) {
        if (typeof value === 'number' && Number.isFinite(value)) {
          result[key] = value;
        }
      }

      return result;
    } catch {
      return {};
    }
  }

  private render(): void {
    this.destroyListeners();
    this.container.replaceChildren();

    const fieldset = document.createElement('fieldset');
    fieldset.className = 'gf-matrix';

    const legend = document.createElement('legend');
    legend.textContent = this.language === 'fr' ? 'Notation par critère' : 'Scores by criterion';
    fieldset.append(legend);

    if (this.rubric.criteria.length === 0) {
      const empty = document.createElement('p');
      empty.className = 'gf-matrix__empty';
      empty.textContent =
        this.language === 'fr'
          ? "Aucun critère n'est configuré pour ce concours."
          : 'No criteria are configured for this competition.';
      fieldset.append(empty);
      this.container.append(fieldset);
      return;
    }

    for (const criterion of this.rubric.criteria) {
      fieldset.append(this.buildRow(criterion));
    }

    this.container.append(fieldset, this.buildTotal(), this.buildLiveRegion());
    this.refresh();
  }

  private buildRow(criterion: Criterion): HTMLDivElement {
    const row = document.createElement('div');
    row.className = 'gf-matrix__row';

    const inputId = `gf-score-${criterion.code}`;
    const errorId = `${inputId}-error`;

    // A real label element, associated by id. Placeholder text is not a label: it vanishes
    // on focus, is not announced reliably, and fails contrast requirements in most themes.
    const label = document.createElement('label');
    label.htmlFor = inputId;
    label.className = 'gf-matrix__label';
    label.textContent = criterion.label[this.language];

    const input = document.createElement('input');
    input.type = 'number';
    input.id = inputId;
    input.className = 'gf-matrix__input';
    input.min = String(this.rubric.minimumScore);
    input.max = String(this.rubric.maximumScore);
    input.step = '0.5';
    input.inputMode = 'decimal';
    input.dataset['criterion'] = criterion.code;
    input.setAttribute('aria-describedby', errorId);

    const score = this.scores[criterion.code];
    input.value = score === undefined ? '' : String(score);

    input.addEventListener('input', this.onInput);
    this.inputs.set(criterion.code, input);

    const error = document.createElement('p');
    error.id = errorId;
    error.className = 'gf-matrix__error';
    // Assertive rather than polite: the reviewer needs to know their entry was rejected
    // before they move to the next field, not after they have filled in three more.
    error.setAttribute('aria-live', 'assertive');
    this.errorNodes.set(criterion.code, error);

    row.append(label, input, error);
    return row;
  }

  private buildTotal(): HTMLDivElement {
    const wrapper = document.createElement('div');
    wrapper.className = 'gf-matrix__total';

    const label = document.createElement('span');
    label.id = 'gf-total-label';
    label.textContent = this.language === 'fr' ? 'Note pondérée' : 'Weighted score';

    this.totalValue = document.createElement('output');
    this.totalValue.className = 'gf-matrix__total-value';
    this.totalValue.setAttribute('aria-labelledby', 'gf-total-label');

    wrapper.append(label, this.totalValue);
    return wrapper;
  }

  private buildLiveRegion(): HTMLParagraphElement {
    this.liveRegion = document.createElement('p');
    // Visually hidden, not display:none — a hidden element is removed from the
    // accessibility tree entirely and announces nothing.
    this.liveRegion.className = 'gf-visually-hidden';
    this.liveRegion.setAttribute('aria-live', 'polite');
    this.liveRegion.setAttribute('role', 'status');
    return this.liveRegion;
  }

  private handleInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const code = input.dataset['criterion'];

    if (code === undefined) {
      return;
    }

    const raw = input.value.trim();
    this.scores[code] = raw === '' ? undefined : Number(raw);

    this.refresh();
    this.notifyOutputChanged();
  }

  private refresh(): void {
    const result = evaluate(this.rubric, this.scores);

    this.showProblems(result);

    if (this.totalValue) {
      this.totalValue.textContent = result.isComplete
        ? formatForDisplay(result.weighted, this.language)
        : '—';
    }

    if (this.liveRegion) {
      this.liveRegion.textContent = progressAnnouncement(result, this.language);
    }
  }

  private showProblems(result: ScoringResult): void {
    for (const [code, node] of this.errorNodes) {
      // 'missing' is not shown as an error. A field the reviewer has not reached yet is not
      // a mistake, and marking it as one turns an empty form into a wall of red.
      const problem = result.problems.find((p) => p.criterionCode === code && p.kind !== 'missing');

      node.textContent = problem ? problem.message[this.language] : '';

      const input = this.inputs.get(code);
      if (input) {
        input.setAttribute('aria-invalid', problem ? 'true' : 'false');
        input.classList.toggle('gf-matrix__input--invalid', Boolean(problem));
      }
    }
  }

  private destroyListeners(): void {
    for (const input of this.inputs.values()) {
      input.removeEventListener('input', this.onInput);
    }

    this.inputs.clear();
    this.errorNodes.clear();
  }
}

function formatForDisplay(value: number | null, language: 'en' | 'fr'): string {
  if (value === null) {
    return '—';
  }

  return value.toLocaleString(language === 'fr' ? 'fr-CA' : 'en-CA', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
}
