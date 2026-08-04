# Accessibility as a build gate

**Verdict: accessibility is enforced by the pipeline, not by a reviewer's goodwill. A pull request that introduces a new axe-core violation on the applicant portal does not merge. Everything automation cannot see is covered by a named manual script that runs before a release candidate is promoted, and every user story carries accessibility acceptance criteria written before the work starts.**

Target: **WCAG 2.1 Level AA** across the model-driven app (internal staff), the Power Pages applicant portal (external researchers and institutions), and the custom `merit-score-matrix` PCF control. The Government of Canada Digital Standards phrasing for this is "build in accessibility from the start"; the operational translation is *a gate that can fail the build*.

This is a reference implementation. Nothing here is a conformance claim, an audit result, or a certification. It is the mechanism a team would use to earn one.

---

## Where the platform helps you and where it stops

The single most expensive misconception in a Power Platform delivery is that "the platform is accessible, so our app is accessible". The platform ships accessible *primitives*. Every place your team writes markup, the platform's guarantee ends at the container boundary.

| Layer | What the platform gives you | Where the guarantee ends |
|---|---|---|
| Model-driven forms & grids | Keyboard model, roles, labels from column display names, high-contrast support on out-of-box controls | Any HTML web resource, any custom dialog, any icon-only column, any PCF control |
| Power Pages | Base templates, form rendering from Dataverse metadata | Every custom web template you author; landmarks, heading order, `lang`, link text, and error summaries are yours |
| Canvas apps (used here only for the reviewer mobile view) | Focus order follows the control tree | `AccessibleLabel`, `Live`, `TabIndex` and reading order are explicit properties that default to unhelpful |
| PCF control | An empty `HTMLDivElement` | Everything. Roles, names, keyboard, focus, contrast, announcements |

### The five that actually bite in Power Platform

| # | Problem | Why it happens here specifically | GrantFlow's answer |
|---|---|---|---|
| 1 | **PCF bypasses platform accessibility** | `init(context, notifyOutputChanged, state, container)` hands you a bare div. The host adds no role, no accessible name, no keyboard model, no focus management | The merit matrix renders a real `role="grid"` with roving `tabindex`, arrow-key navigation, `aria-rowindex`/`aria-colindex`, and a visually hidden caption naming the application under review. Score changes announce through an `aria-live="polite"` region |
| 2 | **Canvas needs explicit accessible labels** | Icon and image controls have no text; the runtime has nothing to announce | `AccessibleLabel` is mandatory on every non-text control and is checked in review; unlabelled controls are treated as a build defect, not a nit |
| 3 | **Liquid templates own the document semantics** | Power Pages will happily render a page with no `<main>`, three `<h1>`s, and `lang` inherited from the tenant default | One `base.liquid` layout owns `<html lang>`, skip link, `<header>/<nav>/<main>/<footer>`, and a single `<h1>` slot. Child templates cannot emit their own landmarks |
| 4 | **Colour-only status in views** | Status is the most natural thing to colour and the easiest thing to leave colour-only. Classic icon columns are configured with a JavaScript function returning an image *and a tooltip string*; the tooltip is the only non-visual carrier, and it is optional | Status columns render text plus icon. The icon function always returns a bilingual tooltip. Modern grid cell renderers follow the same rule via the grid customiser control |
| 5 | **Focus management in dialogs** | `Xrm.Navigation.openForm` and platform dialogs manage their own focus. An HTML web resource opened as a custom dialog does not — nothing traps focus, nothing restores it on close | Custom dialogs use one shared `dialog.ts` helper: `aria-modal`, focus moved to the dialog heading on open, focus trapped, `Escape` closes, focus restored to the invoking element |

---

## The automated gate

Playwright drives the deployed review-environment portal; `@axe-core/playwright` scans each route in both official languages. The build fails on any violation not present in a committed baseline. The baseline is a debt register with an owner, not an amnesty — entries require a linked work item and are reviewed each sprint.

```typescript
// tests/a11y/portal.a11y.spec.ts
import { test, expect } from '@playwright/test';
import AxeBuilder from '@axe-core/playwright';
import { readFileSync } from 'node:fs';
import type { Result } from 'axe-core';

const WCAG_21_AA = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'];

/** Known, ticketed violations. Fingerprint = rule id + CSS target. */
type BaselineEntry = { rule: string; target: string; workItem: string };
const baseline: BaselineEntry[] = JSON.parse(
  readFileSync(new URL('./axe-baseline.json', import.meta.url), 'utf8'),
);
const known = new Set(baseline.map((b) => `${b.rule}::${b.target}`));

function newViolations(results: Result[]) {
  return results.flatMap((v) =>
    v.nodes
      .map((n) => ({ rule: v.id, impact: v.impact, help: v.help, target: n.target.join(' ') }))
      .filter((n) => !known.has(`${n.rule}::${n.target}`)),
  );
}

const routes = [
  { name: 'competition-list', path: 'competitions/' },
  { name: 'application-create', path: 'application/new/' },
  { name: 'application-budget', path: 'application/budget/' },
  { name: 'application-review-summary', path: 'application/submit/' },
  { name: 'institution-dashboard', path: 'institution/' },
];
const languages = ['en-CA', 'fr-CA'] as const;

for (const lang of languages) {
  for (const route of routes) {
    test(`${route.name} [${lang}] has no new WCAG 2.1 AA violations`, async ({ page }) => {
      await page.goto(`/${lang}/${route.path}`);
      await page.waitForLoadState('networkidle');

      const results = await new AxeBuilder({ page })
        .withTags([...WCAG_21_AA])
        // Portal chrome we do not own is excluded explicitly and reviewed, never silently.
        .exclude('#pp-diagnostics')
        .analyze();

      const found = newViolations(results.violations);
      expect(
        found,
        `New accessibility violations on ${route.path} [${lang}]:\n` +
          found.map((f) => `  ${f.impact?.padEnd(8)} ${f.rule}  ${f.target}\n    ${f.help}`).join('\n'),
      ).toEqual([]);
    });
  }
}

/**
 * Language of Page / Language of Parts cannot be left to the generic scan:
 * axe checks that `lang` is present and well-formed, not that it matches the content.
 * The portal marks intentionally mixed-language content with data-lang so this can be asserted.
 */
test.describe('bilingual document language', () => {
  for (const lang of languages) {
    test(`document and mixed-language fragments declare ${lang} correctly`, async ({ page }) => {
      await page.goto(`/${lang}/competitions/`);

      await expect(page.locator('html')).toHaveAttribute('lang', lang);

      // Every fragment flagged as the other official language must declare it.
      const other = lang === 'en-CA' ? 'fr-CA' : 'en-CA';
      const fragments = page.locator('[data-lang]');
      for (let i = 0; i < (await fragments.count()); i++) {
        const el = fragments.nth(i);
        await expect(el).toHaveAttribute('lang', await el.getAttribute('data-lang') ?? other);
      }

      // The language toggle points at the other language and says so to assistive tech.
      const toggle = page.getByRole('link', { name: lang === 'en-CA' ? 'Français' : 'English' });
      await expect(toggle).toHaveAttribute('lang', other);
      await expect(toggle).toHaveAttribute('hreflang', other);
    });
  }
});
```

The PCF control is scanned in isolation by the same tooling against its test harness page, so a control regression fails without needing a portal deployment.

### Pipeline step

```yaml
# build/azure-pipelines/pr-validation.yml (accessibility stage)
- stage: accessibility
  displayName: Accessibility gate
  dependsOn: deploy_review_environment
  jobs:
    - job: axe_scan
      displayName: axe-core / WCAG 2.1 AA
      pool: { vmImage: ubuntu-latest }
      steps:
        - task: NodeTool@0
          inputs: { versionSpec: '20.x' }

        - script: npm ci
          workingDirectory: tests/a11y
          displayName: Install

        - script: npx playwright install --with-deps chromium
          workingDirectory: tests/a11y
          displayName: Install browser

        - script: npx playwright test --reporter=junit,html
          workingDirectory: tests/a11y
          displayName: Scan portal (EN + FR)
          env:
            PORTAL_BASE_URL: $(reviewPortalUrl)
            PORTAL_TEST_USER: $(a11yTestUser)
            # Key Vault-backed variable group; never a literal in YAML.
            PORTAL_TEST_SECRET: $(a11yTestSecret)

        - task: PublishTestResults@2
          condition: succeededOrFailed()
          inputs:
            testResultsFormat: JUnit
            testResultsFiles: tests/a11y/results/*.xml
            testRunTitle: Accessibility (WCAG 2.1 AA)

        - publish: tests/a11y/playwright-report
          artifact: a11y-report
          condition: succeededOrFailed()
```

**Branch policy:** the `accessibility` stage is a required check on `main`. A failing scan blocks merge in exactly the same way a failing unit test does.

---

## What automation cannot catch

Automated rules find roughly the machine-checkable subset — missing names, bad contrast ratios, invalid ARIA, absent `lang`. They cannot judge whether an announcement is *useful*, whether reading order is *meaningful*, or whether a keyboard user can actually finish the task. Those are tested by a person, on a schedule, with the result recorded.

| ID | Scenario | Tool | Steps | Pass criteria | WCAG area |
|---|---|---|---|---|---|
| M-01 | Submit an application keyboard-only | Keyboard only, no mouse | Sign in → start application → complete all sections → upload a document → submit | Every step reachable and completable; visible focus at all times; no point where `Tab`/`Shift+Tab`/`Escape` cannot leave a component | Keyboard, No Keyboard Trap, Focus Visible |
| M-02 | Budget table and file upload with a screen reader | NVDA + Firefox, JAWS + Chrome | Navigate the budget table by row/column; add a budget line; attach a file; remove it | Row and column headers announced; the remove button announces *what* it removes, not "button"; upload result announced without moving focus | Info and Relationships, Name Role Value, Status Messages |
| M-03 | Validation errors on submit | NVDA + Firefox | Submit an incomplete application | Error summary receives focus; each error names the field and the correction in the user's language; errors are linked to their fields, not merely coloured | Error Identification, Error Suggestion, Status Messages |
| M-04 | Merit matrix (PCF) end to end | VoiceOver + Safari, NVDA + Chrome | Arrow through the score grid; enter a score; trigger the normalisation warning | Grid announces position and application; entered score confirmed; the "insufficient sample to normalise" state announced, not just styled | Name Role Value, Status Messages |
| M-05 | Meaningful sequence with CSS off | Browser reader mode / disable stylesheets | Load application form and review summary | Content order still tells the same story; no instruction depends on a visual position ("the box on the right") | Meaningful Sequence, Sensory Characteristics |
| M-06 | Reflow and text spacing | Browser at 400% zoom, 320 px width; text-spacing bookmarklet | Application form, competition list, dashboards | No horizontal scrolling for reading; no clipped or overlapping text; sticky headers do not swallow the viewport | Reflow, Text Spacing |
| M-07 | Forced colours | Windows High Contrast, both themes | All portal routes; model-driven views with status icons | Status still distinguishable; icons and focus indicators remain visible; nothing conveyed by background colour alone | Use of Colour, Non-text Contrast |
| M-08 | Bilingual announcement quality | NVDA with an EN voice, then an FR voice | Load FR portal; load EN page containing an FR programme title | Screen reader switches pronunciation at the marked fragment; French content is not read with an English voice | Language of Page, Language of Parts |
| M-09 | Session timeout and interruptions | Any AT | Leave a part-complete application idle until the timeout warning | Warning announced, not only shown; time can be extended; no data lost silently | Timing Adjustable, Status Messages |
| M-10 | Model-driven staff journey | NVDA + Chrome | Triage a submitted application, assign reviewers, resolve a conflict-of-interest finding | Custom dialogs trap and restore focus; conflict findings readable as text, not colour-coded chips only | Keyboard, Use of Colour, Focus Order |

**Cadence:** M-01 through M-04 run against every release candidate. The full set runs before any release that changes the portal layout, the form engine, or the PCF control. Findings become defects with the same severity language as functional bugs — no separate, softer "accessibility backlog".

---

## Acceptance criteria template

Every user story that produces UI copies this block into its acceptance criteria. If a story cannot fill it in, the story is not ready.

```markdown
### Accessibility acceptance criteria

- [ ] **Keyboard:** the whole task can be completed with the keyboard alone, in a logical
      order, with a visible focus indicator and no trap.
- [ ] **Programmatic name and role:** every interactive element has an accessible name
      that matches its visible label; custom widgets declare a correct role and state.
- [ ] **Structure:** one `<h1>`; heading levels do not skip; content sits inside a
      landmark; tables use real header cells.
- [ ] **Not colour alone:** any status, error, or difference conveyed by colour is also
      conveyed by text or a shape with a text alternative.
- [ ] **Errors:** validation errors are announced, identify the field by name, and say
      how to fix it — in the user's chosen official language.
- [ ] **Dynamic content:** anything that changes without a page load announces through a
      live region or receives focus deliberately.
- [ ] **Language:** the page declares its language; any fragment in the other official
      language declares its own with `lang`.
- [ ] **Automated:** the axe-core scan passes with no new violations on affected routes.
- [ ] **Manual:** the applicable manual scripts (list IDs) pass with NVDA and one of
      JAWS or VoiceOver.
```

---

## The bilingual dimension

Bilingual delivery creates an accessibility failure mode that monolingual sites never hit: a screen reader that pronounces French with an English speech engine produces output that is not merely awkward, it is unintelligible. This is a real barrier, not a polish item.

| Situation | Rule | Enforcement |
|---|---|---|
| Page language | `<html lang="en-CA">` or `<html lang="fr-CA">`, emitted once by the base layout from the Power Pages language context — never hard-coded in a child template | Playwright assertion; template lint forbids `<html` outside the base layout |
| Language toggle | The link to the other language carries `lang` and `hreflang` for that language, and its text is in that language ("Français", "English") | Playwright assertion above |
| Mixed content on one page | A programme title, institution name, or quoted policy text in the other official language is wrapped in an element with `lang` set to that language | `LocalizedText` rendering helper emits `lang` automatically; a raw string interpolation of the other language is a review rejection |
| Untranslated technical strings | Do not mark ORCID iDs, business numbers, or file names with a language — they are not prose | Convention, documented in the code review checklist |
| Dataverse base languages | Dataverse provisions French as its own language pack; there is no separate Canadian French base language. Canadian French terminology therefore lives in solution labels and control resource files, while the portal still declares `fr-CA` because that is what the *content* is | Terminology review sits with the content owner, not the developer |
| PCF strings | Resolved from the manifest `resx` resources by `context.userSettings.languageId`, with `en-CA`/`fr-CA` mapping documented in the control README | Unit test fails if a string key exists in one resource file and not the other |

The equivalent rule for content, and how the French build is prevented from drifting behind the English one, lives in [Bilingual strategy](03-bilingual-strategy.md).

---

## Honest limits

- These are the gates and scripts, run against a reference implementation. **No conformance claim, no audit, no certification.** A real deployment needs an independent accessibility assessment, and users of assistive technology in the testing loop — not just developers driving NVDA.
- Automated scanning covers a minority of WCAG success criteria. The baseline file makes that honest by naming what is knowingly outstanding rather than tuning the scan until it is green.
- Model-driven app coverage is weaker than portal coverage, because the scan targets the surfaces the team authors. Out-of-box model-driven behaviour is Microsoft's conformance story; our customisations are ours, and those are what M-10 exercises.
