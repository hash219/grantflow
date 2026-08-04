# Code review checklist

**Verdict: the reviewer's job is to find the defect that tests cannot, and to refuse the change that will be expensive in eighteen months.** Style is the linter's job. Correctness is the test suite's job. Judgement is yours.

Approval is a signature. After you approve, the defect is shared.

Related: [Definition of Done](definition-of-done.md) · [C# standards](coding-standards-csharp.md) · [TypeScript standards](coding-standards-typescript.md)

---

## Before requesting review (author)

- [ ] The PR description says **why**, not what — the diff already says what.
- [ ] Under ~400 changed lines, or split, or a walkthrough is booked. *Review quality collapses past that; big PRs get rubber-stamped.*
- [ ] Commits are coherent; no `wip` or `fix fix`. *The reviewer reads commit by commit when the diff is large.*
- [ ] Self-reviewed the diff in the PR view. *You will catch the debug line, the commented-out block and the stray `Console.WriteLine` yourself.*
- [ ] Pipeline green before a human is asked to look. *A reviewer's time is the scarcest thing on the team.*

---

## Dataverse and solution hygiene

- [ ] Schema changes are in the unpacked solution in source control, not made by hand in an environment. *An environment-only change is invisible to the next release and will be lost.*
- [ ] Publisher prefix and naming conventions match existing tables and columns. *Mixed prefixes make a solution impossible to split later.*
- [ ] New column has a deliberate type — Choice vs lookup vs text — and the choice is justified in the PR. *A text column standing in for a Choice is a data-quality incident with a two-year fuse.*
- [ ] Choice option values are set explicitly, not auto-assigned. *Auto-assigned values differ across environments and break integrations.*
- [ ] Security roles and table permissions are part of the change, not "granted afterwards." *Permissions applied by hand in Production are undocumented and unrepeatable.*
- [ ] Nothing depends on an environment-specific GUID. *Hardcoded record IDs work exactly once, in the environment they were copied from.*
- [ ] Environment-specific values come from environment variables or connection references. *Otherwise a deployment needs a rebuild.*
- [ ] Cascading behaviour on new relationships is deliberate, especially delete. *A default cascade can silently delete peer review history.*
- [ ] Audit is enabled on anything decision-bearing: eligibility outcome, merit score, award amount, payment status. *"Why was this rejected?" is asked years later, under challenge.*
- [ ] Solution version bumped and changelog entry written. *See [ALM](../07-alm-branching-release.md).*

---

## C# plugins

- [ ] **No business logic in the plugin.** It maps context in, calls the domain, maps result out. *Logic in a plugin can only be exercised by deploying and clicking ([ADR-0002](../adr/0002-thin-plugins-pure-domain.md)).*
- [ ] Registration stage and mode match the intent — pre-validation for cross-record guards outside the transaction, pre-operation to mutate the Target, post-operation to read the committed state. *Wrong stage silently loses writes or extends a transaction the user is waiting on.*
- [ ] Depth guard present (`context.Depth > 1` → return), or a written reason it is safe without one. *Without it, one plugin that updates its own table is an infinite loop and an outage.*
- [ ] No synchronous outbound HTTP or third-party calls. *The sandbox has a hard execution limit; a slow endpoint turns into a Dataverse write timeout for every user.*
- [ ] No `Retrieve` or `RetrieveMultiple` inside a loop. *N+1 against Dataverse is the single most common cause of a plugin that passes UAT and dies at volume.*
- [ ] `ColumnSet` is explicit; never `new ColumnSet(true)`. *All-columns retrieves cost throughput and pull Protected B fields into memory you did not intend to touch.*
- [ ] Pre/post images request only the attributes actually used. *Images are serialised on every execution.*
- [ ] No mutable `static` fields and no `[ThreadStatic]`. *The sandbox reuses plugin instances across threads and users; static state leaks one user's data into another's execution.*
- [ ] `InvalidPluginExecutionException` is used only for messages a user should read, and carries both languages. *Its message becomes the dialog text; a stack trace there is both unhelpful and a disclosure risk.*
- [ ] Everything else is traced with the correlation ID and rethrown, not swallowed. *A swallowed exception in a pre-operation step produces silently wrong data.*
- [ ] Synchronous vs asynchronous registration is a deliberate choice, stated in the PR. *Synchronous means the user waits; asynchronous means the user does not see the failure.*
- [ ] Configuration comes from secure/unsecure config or environment variables, not constants. *Otherwise every environment needs a different binary.*
- [ ] `ExecuteMultiple` is used with `ContinueOnError` chosen deliberately **and the responses inspected**. *Unchecked `ExecuteMultiple` fails silently, item by item.*
- [ ] No `Thread.Sleep`, no `Task.Run`, no `.Result` / `.Wait()`. *There is no reliable thread pool or synchronisation context to rely on in the sandbox.*

---

## Domain layer

- [ ] The rule has no Dataverse, HTTP, file or clock dependency. *That purity is the reason the suite runs in milliseconds and the reason it is worth writing.*
- [ ] The outcome is auditable — code, severity, evidence, bilingual rationale — not a boolean. *"The system said no" is not defensible when a funding decision is challenged.*
- [ ] Money is `decimal`, never `double`, and rounding is explicit. *Binary floating point cannot represent a cent, and a schedule that sums to $149,999.99 is an audit finding.*
- [ ] Value objects are immutable and validate on construction. *A half-built `LocalizedText` should not be constructible.*
- [ ] Fiscal year logic uses the shared fiscal calendar, never `DateTime.Year`. *The federal fiscal year runs 1 April – 31 March; a calendar year assumption is wrong nine months out of twelve.*

---

## Azure Functions and integrations

- [ ] Idempotent — a redelivered message produces the same end state. *Service Bus guarantees at-least-once delivery; assume duplicates.*
- [ ] Retry policy and timeout are explicit; failures are classified retryable vs terminal. *Infinite retry on a terminal error is a self-inflicted denial of service.*
- [ ] Poison/dead-letter path exists and is observable. *A dead-letter queue nobody watches is data loss with extra steps.*
- [ ] Outbound payloads are validated against the committed contract. *The contract in `src/functions/contracts/` is the agreement; code drifting from it is the bug.*
- [ ] `CancellationToken` accepted and passed through. *Otherwise a scale-in event orphans work mid-flight.*
- [ ] `HttpClient` from `IHttpClientFactory`, never `new HttpClient()` per call. *Socket exhaustion under load.*

---

## TypeScript and PCF

- [ ] No `any`, no non-null `!` assertions used to silence the compiler. *Both convert a compile-time error into a runtime one in front of a user.*
- [ ] No direct `Xrm` global access from a PCF control. *`Xrm` is not guaranteed in the harness, a custom page or the portal — the control must work from `context`.*
- [ ] `updateView` is idempotent, cheap, and does not `await`. *It is called far more often than authors expect; expensive work there makes the whole form feel broken.*
- [ ] Everything registered in `init` is torn down in `destroy` — listeners, observers, timers, aborts. *PCF controls are recreated on navigation; leaks show up as a form that gets slower all afternoon.*
- [ ] `notifyOutputChanged` is called only when the value actually changed. *Calling it unconditionally from `updateView` is an infinite loop.*
- [ ] Web API calls use `$select`, are debounced, and are aborted on `destroy`. *Unshaped queries on every keystroke is how a control gets throttled.*
- [ ] No `innerHTML` with data that came from a record. *Applicant-supplied text reaching `innerHTML` is stored XSS.*
- [ ] Bundle size within budget ([budget](coding-standards-typescript.md#bundle-budget)). *Every kilobyte is paid by every user on every form load.*

---

## Security and privacy

- [ ] No personal information in log messages, exception text, telemetry dimensions or trace payloads — identifiers only. *Telemetry has a different access boundary than Dataverse; Protected B content must not cross it.*
- [ ] No secrets, connection strings, keys or tokens in source, config files, or unsecure plugin config. *Unsecure config is readable by anyone who can read the solution.*
- [ ] New outbound endpoint is recorded and reviewed before merge. *An undeclared egress path is the finding that stops a release.*
- [ ] Portal-facing tables have explicit table permissions and web roles; the default is deny. *A Power Pages table with no permission entry is the classic accidental data exposure.*
- [ ] Impersonation (`CallerId`) or elevated service context is justified in writing. *It bypasses the security model the assessment relied on.*
- [ ] User-supplied input is validated server-side, not only in the form script. *Client validation is a courtesy; the Web API is the real door.*
- [ ] File uploads restricted by type and size. *The grant application portal accepts documents from the public internet.*
- [ ] Error messages returned to the portal reveal nothing about internal structure. *Stack traces on an anonymous-facing page are reconnaissance.*

---

## Performance

- [ ] Query shaping: explicit columns, filters expressed in the query, paging set. *Filtering in memory after retrieving everything is the same defect written politely.*
- [ ] No N+1 retrieves — use a link-entity or an `In` filter. *One query with 200 rows beats 200 queries every time.*
- [ ] Bulk writes are batched in sensible chunks and handle throttling responses. *Ignoring a 429 turns a slow job into a failed one.*
- [ ] FetchXML/QueryExpression that can return unbounded rows uses paging cookies, not `TopCount` as a guess. *A competition deadline day is when the row counts stop being small.*
- [ ] Considered whether a rollup, calculated column or view would do the job without code. *Platform features are free to operate; plugins are not.*
- [ ] New filter/sort column has an index consideration recorded. *Views over unindexed columns degrade quietly as data grows.*
- [ ] Nothing expensive runs synchronously on `Create`/`Update` of a high-volume table. *Application submission is high-volume on exactly the days it matters most.*

---

## Bilingual

- [ ] No user-facing string literal in code — resources or `LocalizedText` only. *A literal is a string that will never be translated.*
- [ ] Both languages present, and the French reviewed by someone who reads French. *The build test proves presence, not correctness.*
- [ ] The rule emits a **code**; only the UI picks a language. *Language selection inside a rule makes the rule untestable and the code unstable.*
- [ ] Formatting of dates, numbers and currency follows the user's language. *Hardcoded formats read as broken to half the users.*
- [ ] Layout tolerates longer French text; no fixed widths or truncation. *French running longer than English is predictable, so it is designable.*
- [ ] `lang` attribute set where an element's language differs from the page. *Otherwise a screen reader pronounces French with an English voice.*

---

## Accessibility

- [ ] Every interactive element is reachable and operable by keyboard, in a logical order, with visible focus. *This is the single check that catches the most real failures.*
- [ ] Semantic HTML first; ARIA only where no native semantics exist. *Incorrect ARIA is worse than none.*
- [ ] Every input has a programmatic label; errors are associated with `aria-describedby` and summarised at the top. *A field outlined in red announces nothing.*
- [ ] Dynamic changes are announced (`aria-live` / status role) — recalculated scores, async validation, save confirmation. *Silent updates are invisible to a screen-reader user.*
- [ ] Contrast: 4.5:1 text, 3:1 controls and meaningful graphics. *Reviewers are expected to actually measure, not eyeball.*
- [ ] Status is never conveyed by colour alone — conflict severity uses icon plus text. *Colour-only severity is unreadable to a large minority of users.*
- [ ] Focus is managed on dialog open/close and after validation failure. *Focus left on a removed element strands keyboard users.*
- [ ] Motion respects `prefers-reduced-motion`. *Vestibular triggers are an accessibility failure, not a preference.*

---

## Testability

- [ ] New behaviour is testable without an environment; if it is not, ask why the logic is not in the domain. *This is the question that keeps the architecture intact.*
- [ ] Test names describe behaviour, not method names. *A failing test should be readable in the pipeline log without opening the file.*
- [ ] Boundaries covered: zero, one, exact-boundary date, leap day, empty French string, single reviewer, zero variance. *These are where GrantFlow's real defects live.*
- [ ] No hidden dependency on clock, culture, time zone, or test ordering. *A test that fails on 31 March or in French is a test the team learns to ignore.*
- [ ] Assertions are specific — the message tells you what broke. *`Assert.True(result)` is a test that costs more than it saves.*

---

## Review conduct

| Practice | Standard |
|---|---|
| Turnaround | First response within one working day. If you cannot, say so and hand it on. |
| Comment taxonomy | Prefix every comment: **blocking** / **suggestion** / **nit** / **question**. Ambiguity about whether a comment blocks wastes more time than the comment saves. |
| Tone | Comment on the code, never the author. Ask before asserting when you might be missing context. |
| Author duty | Respond to every comment. Disagreement is fine and is resolved in the PR, not by quietly resolving the thread. |
| Escalation | Two rounds without convergence → 10 minutes on a call, decision recorded in the PR, ADR if it sets precedent. |
| The Development Manager | Reviews for standards drift and risk, not to be the bottleneck. Any developer's approval is sufficient to merge. |
