# TypeScript coding standards

**Verdict: strict mode on, `any` banned, and no PCF control may touch a global.** A control that only works when hosted on a model-driven form is a control that cannot be tested, cannot be reused on a custom page, and will break the day it is embedded somewhere new.

Scope: `src/pcf/merit-score-matrix` (PowerApps Component Framework) and `src/webresources` (model-driven form scripts).

Related: [Code review checklist](code-review-checklist.md) · [C# standards](coding-standards-csharp.md)

---

## Compiler configuration

`tsconfig.json` — non-negotiable options:

```json
{
  "compilerOptions": {
    "target": "ES2020",
    "module": "ESNext",
    "moduleResolution": "node",
    "lib": ["ES2020", "DOM"],
    "strict": true,
    "noImplicitOverride": true,
    "noUncheckedIndexedAccess": true,
    "exactOptionalPropertyTypes": true,
    "noFallthroughCasesInSwitch": true,
    "noImplicitReturns": true,
    "noUnusedLocals": true,
    "noUnusedParameters": true,
    "forceConsistentCasingInFileNames": true,
    "isolatedModules": true,
    "sourceMap": true
  }
}
```

`noUncheckedIndexedAccess` is the option teams disable first and regret later: `scores[i]` is `number | undefined` because the array may be shorter than you assumed, and in the merit matrix it regularly is.

---

## The `any` rule

| Rule | Reason |
|---|---|
| `any` is a build error (`@typescript-eslint/no-explicit-any`) | It disables the only safety net TypeScript provides, silently, for everything downstream |
| `unknown` + a type guard at every external boundary | Web API responses, `context.parameters`, JSON from a fixture — none of it is typed until you prove it |
| No `as` casts to force a shape | A cast is a promise the compiler cannot check; a guard is one it can |
| `!` non-null assertion requires a comment stating why null is impossible | If you cannot state it, it is possible |
| `@ts-ignore` is banned; `@ts-expect-error` with a comment is allowed | `expect-error` fails the build once the underlying issue is fixed, so it cleans itself up |

Types for Dataverse records are generated from the solution metadata, not hand-written. Hand-written record interfaces drift the week after they are written.

---

## Lint configuration

```json
{
  "rules": {
    "@typescript-eslint/no-explicit-any": "error",
    "@typescript-eslint/no-unsafe-assignment": "error",
    "@typescript-eslint/no-unsafe-member-access": "error",
    "@typescript-eslint/no-floating-promises": "error",
    "@typescript-eslint/await-thenable": "error",
    "@typescript-eslint/consistent-type-imports": "error",
    "no-restricted-globals": ["error",
      { "name": "Xrm", "message": "PCF controls use ComponentFramework context, not Xrm." },
      { "name": "parent", "message": "Do not reach into the host page." }
    ],
    "no-restricted-syntax": ["error",
      { "selector": "MemberExpression[property.name='innerHTML']",
        "message": "Use textContent; record data must never be parsed as HTML." }
    ],
    "jsx-a11y/no-noninteractive-element-to-interactive-role": "error"
  }
}
```

`no-floating-promises` earns its place: an unawaited Web API call in `updateView` produces a control that works on a fast connection and misbehaves on a slow one.

---

## PCF lifecycle

| Method | Belongs here | Must not |
|---|---|---|
| `init` | Cache `context` and `notifyOutputChanged`, build the DOM skeleton once, register listeners, call `context.mode.trackContainerResize(true)` | Assume parameters are final; do long work; render data-dependent content |
| `updateView` | Read `context.parameters`, diff against last render, patch only what changed | `await` anything; call `notifyOutputChanged`; rebuild the DOM; start a network request per call |
| `getOutputs` | Return the current output values, synchronously | Compute anything expensive; cause a side effect |
| `destroy` | Remove every listener, observer, timer and in-flight request created in `init` | Leave anything registered |

Rules that follow from that table:

- **`updateView` is called far more often than authors expect** — on every parameter change, container resize, and host re-render. Treat it as a hot path.
- `notifyOutputChanged` is called only when a value genuinely changed, and never from inside `updateView`. Calling it unconditionally is an infinite loop that presents as a frozen form.
- Controls are destroyed and recreated on navigation. Anything not cleaned up in `destroy` accumulates for as long as the user keeps the app open.
- Use `context.mode.allocatedWidth` / `allocatedHeight`, never `window.innerWidth`. The control does not own the viewport.
- Read the user's language from `context.userSettings.languageId`; format through `context.formatting`. Never assume `en-CA`.
- `context.mode.isControlDisabled` and `isVisible` are honoured. A control that ignores the disabled state is a security-adjacent bug on a read-only form.

---

## No direct `Xrm` access from PCF

| What you want | Use |
|---|---|
| Field values | `context.parameters` |
| Query records | `context.webAPI` |
| Open a record or dialog | `context.navigation` |
| Files, base64, device | `context.utils`, `context.device` |
| Language, date format, currency | `context.userSettings`, `context.formatting` |
| Resource strings | `context.resources.getString(key)` |

Reasons, in order of how often they bite:

1. The PCF test harness has no `Xrm`, so any control touching it stops being testable.
2. A custom page or a Power Pages host may not provide `Xrm` at all.
3. `Xrm` couples the control to one form's schema, which defeats the point of a component.

Model-driven **form scripts** in `src/webresources` may use `Xrm` — that is their supported API. They must still never call the Web API on `onLoad` for data the form already has, and never register a handler that a page reload will duplicate.

---

## Web API usage

- Always `$select`. An unshaped `retrieveMultipleRecords` returns every column of every row.
- `$filter` server-side. Filtering in JavaScript after retrieving everything is the same defect in a friendlier language.
- Page with `maxPageSize` and follow `@odata.nextLink`; never assume one page.
- Encode every user-supplied value used in an OData filter. Unencoded quotes in an applicant's institution name break the query at best.
- Debounce user-driven queries (250–300 ms) and cancel superseded ones with `AbortController`. The merit matrix recalculates on typing.
- Handle throttling: on `429`, honour `Retry-After` with bounded retries. Not handling it converts a slow moment into an error dialog.
- Cache reference data (rubric definitions, choice labels) for the control's lifetime. It does not change mid-session.
- Errors are surfaced to the user in their language, with a code, and logged with the correlation ID — never as a raw OData error string.

---

## DOM and accessibility

- Semantic elements first. `<button>` before `<div role="button">` — the native element brings keyboard, focus and announcement for free.
- **Never `innerHTML` with record data.** Applicant-supplied text reaching `innerHTML` is stored XSS. `textContent` always.
- Every control has an accessible name in both languages, from resources, not a literal.
- The score grid is a real grid: `role="grid"` with roving `tabindex`, arrow-key navigation, and `aria-rowindex`/`aria-colindex` so position is announced.
- Recalculated values are announced through a polite live region. A score that changes silently is invisible to a screen-reader user.
- Focus is managed explicitly on open, close, and validation failure; focus is never left on a removed node.
- Contrast 4.5:1 for text and 3:1 for controls, taken from shared design tokens rather than hex literals scattered through the code.
- Severity and status use icon plus text, never colour alone.
- Animation is wrapped in `prefers-reduced-motion`.
- No `tabindex` greater than 0. It reorders the whole page, not just your control.

---

## Bundle budget

| Artifact | Budget (minified + gzipped) | Enforced |
|---|---|---|
| `merit-score-matrix` bundle | 90 KB | Pipeline step fails the build over budget |
| Any single form web resource | 30 KB | Pipeline |

Rules:

- Platform-provided React and Fluent are used where the platform provides them; anything bundled counts against the budget.
- No date/utility library added for a handful of functions. `Intl` is already in the browser.
- Tree-shakeable imports only — `import { x } from 'lib'`, never `import * as lib`.
- A budget increase is a PR discussion with a stated reason, not a silent config edit. Every kilobyte is downloaded by every user on every form load, including the ones on a satellite link in the North.

---

## Testing

| Layer | Approach |
|---|---|
| Scoring math mirrored from the domain | Property tests (`fast-check`) against the **same JSON fixtures** the C# tests use, in `tests/fixtures/` — one source of truth, two implementations, proven equivalent |
| Rendering and interaction | `@testing-library/dom` — query by role and accessible name, which tests accessibility and behaviour in one assertion |
| Accessibility | `jest-axe` on the rendered control; serious/critical findings fail |
| Lifecycle | Explicit tests that `destroy` removes what `init` added, and that `updateView` twice with identical parameters produces no second render |
| Web API | Fake `context.webAPI` returning committed fixtures. No network in tests, ever |

Not done: snapshot tests of whole DOM trees. They fail on every legitimate change, get regenerated without reading, and prove nothing. Assert the behaviour you care about.
