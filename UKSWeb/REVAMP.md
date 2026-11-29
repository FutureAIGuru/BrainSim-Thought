# UKSWeb revamp

Tracker for restructuring `Program.cs` (917 lines of top-level endpoints and helpers). Each phase ends with a review stop. Phases 1–2 change no behavior; every endpoint change from Phase 3 on is made together with its callers in `wwwroot/` and the "Service interface" section of `README.md`.

## Principles

- `Program.cs` reads as a table of contents: settings, services, and the route table listing every endpoint.
- One concern per file, each with an opening comment (the same rule as `UKS/`).
- Sandbox lookup, locking and the size limit are written once, not in every endpoint.
- Request and response shapes are named records, so they can be documented and show up in OpenAPI.
- The web host keeps its own rules (sessions, the size limit, demo vocabularies); the UKS library knows nothing of them.

## Phase 1 — Small fixes (done 2026-11-28)

- [x] Text import's bracket check skipped `//` comments but not `#`. It now follows the parser: a comment (`#` or `//`) starts only outside brackets and quotes, so `[x->is->C#4]` is still a label. Moved to `TextFileCheck.cs`; tests in `UKS.Tests/TextFileCheckTests.cs` (linked).
- [x] Parenthesized `kind == "colors" || (kind == "music" && label == "t:new")`.
- [x] `/api/graph` `ids` branch now says "Supply at most 256 Thought IDs."
- [x] `/api/attributes` explanation: no change; the difference is deliberate and now has a comment. A rule is stored with a possibility subtype (`is.?` under `is`), so rules are found with `HasAncestor`; what a rule concludes and a plain assertion have the type itself.
- [x] `/api/candidates` `total`: no change; it counts every attribute the user chose, so the page shows "1/2 match". Comment added.
- [x] Session ID length is `SandboxRegistry.IdLength`, computed from `IdBytes`.

## Phase 2 — Split the file (done 2026-11-28)

- [x] `Program.cs`: header comment, services, middleware, the route table.
- [x] `Sandboxes/`: `Sandbox` (replaces the tuple of `StrongBox`es; also holds the starting size and the live sequence input, which were `ConditionalWeakTable`s keyed by store), `SandboxSettings`, `SandboxRegistry`, `SandboxCleanupService` (`BackgroundService`), `SandboxSessionMiddleware`, `DemoCatalog`, `Quota`.
- [x] `Sequences/`: `SequenceVocabulary` (one copy of colors, notes, kinds) and `DemoSequences` (store, cells, describe).
- [x] `Graph/GraphSnapshot.cs`.
- [x] `Endpoints/`: Sandbox, TextFile, Thought, Attribute, Graph, Sequence. Handlers are `internal` static methods with `///` summaries. `Program.cs` is the route table: every `Map…` call is there, one line per endpoint (user's choice, so the whole API is visible in one place).
- [x] `GlobalUsings.cs` (`System.Text.Json`, `UKS.Helpers`, aliases `Thought`/`Link`/`SeqElement`).
- Verified by calling every endpoint (about 70 requests, including error cases) before and after and comparing the responses. The only differences were the `#` fix and the IDs it shifts.

## Phase 3 — Remove repetition (done 2026-11-29)

- [x] Sessions (2026-11-29). In the route table, `MapGroup("/api").RequireSandbox()` marks the endpoints that need a session; demos and sandbox creation are in a plain group. The middleware checks that mark on the matched endpoint (after `UseRouting`) in place of path strings, and stores the `Sandbox` in `HttpContext.Items`. `Sandbox.BindAsync` hands it to any handler with a `Sandbox` parameter, which replaced the 14 copies of `sandboxes[(string)context.Items["session"]!]` and the registry's indexer. A middleware rather than an endpoint filter, because filters run after parameter binding. `/api/candidates` binds `types`/`targets` as `string[]`, like `/api/graph`. Only difference: an unknown `/api/...` path is now a plain 404 (no session check, no `X-Demo-Changed`).
- [x] ~~`sandbox.Run(store => …)`~~ Dropped (2026-11-29): it would only rename `lock (sandbox.Sync)` and move every early `return` into a lambda; the plain `lock` is clearer.
- [x] Thought limit (2026-11-29). The copy-first check is gone (user: "it only needs to be approximate"). `Quota.Reached` refuses a change once the sandbox is at or over the limit, so the change that crosses it is kept (a text import is at most 1 MB). Statements and text imports run in `UKS.TryChange`, which undoes them if they throw: the parser creates Thoughts as it reads, and the copy had also kept a bad statement from leaving partial additions. The live color input has no check (it replaces itself, at most 32 cells). One 409 response: "This demo is limited to N added Thoughts, including relationships. Delete some content before adding more." with `limit`.
- [x] Cell helpers (2026-11-29). `Sequences/SequenceCell.cs`: `ValueLink`/`Value` (VLU, not metadata), `ValueLinks` (all VLU), `Delay`, `NextLink`/`Next`. They follow links, not `SeqElement` properties, because the live input's cells are plain Thoughts. `DemoSequences.FirstCell(owner, kind)` and `Values(cells)` replace the owner→first-cell and value-label lookups. Replaced 11 inline lookups in `SequenceEndpoints`, `DemoSequences` and `GraphSnapshot`; `GraphSnapshot`'s private `ValueLink` moved there. Not done: looking up `VLU`/`NXT` once per request (`Labeled` is a dictionary lookup; not worth the parameter).
- [x] Request records (2026-11-29). `TextImportInput`, `ColorInput`, `RememberInput` (beside their handlers, like `StatementInput`) replace the hand-parsed `JsonElement`s; the handlers only check values. Text import's 2 MB request limit is now `[RequestSizeLimit]` on the handler (the body is read before the handler runs); checked: 3 MB gets 413. Difference: a body that isn't JSON of the right shape (e.g. a number where a string belongs) gets ASP.NET's plain 400, not our message. The pages always send well-formed bodies.
- Response records moved to Phase 5, where the documentation needs them.

## Phase 4 — Merge overlapping endpoints

Candidates. Each needs a decision before it's done, and each changes `wwwroot/`.

- [ ] **Describing one Thought.** `/api/children` (children + stored outgoing links), `/api/graph?expand=true` (links both ways), `/api/events` (history) and `/api/attributes` (evaluated, with inheritance) all describe one Thought. `uks-query.js` calls `/api/children` only to fill a Delete dropdown. Proposal: `GET /api/thoughts/{label}?include=children,links,events`, with `/api/attributes` kept separate (it evaluates rules, so it's slower and its answers aren't stored facts).
- [ ] **The graph's three modes.** `label`, `labels[]` and `ids[]` are three code paths. `label` is `labels` with one entry; `ids` is "expand each root and return separate snapshots". Proposal: `labels[]` + `expand` + `separate=true`.
- [ ] **Listing and matching sequences.** `GET /api/sequences?kind=` and `GET /api/sequence-matches?kind=&values=` both walk every sequence of a kind. Proposal: `GET /api/sequences?kind=&match=[…]&matchFirst&matchLast`.
- [ ] **Two ways to store a sequence.** `POST /api/sequences` (remembered) and `POST /api/sequence-input` (the private live input that isn't stored as knowledge) both take a list of values. Possibly one endpoint with `remember: false`. Low confidence: the two are kept separate on purpose so the live input can't match itself.
- [ ] **Statements vs text import.** `POST /api/statements` and `POST /api/text-import` both add knowledge, but through different parsers (`StatementInputParser` vs the UKS text format). Merging the endpoints means first deciding whether one parser can do both jobs (attribute phrases, nesting). Decide; don't merge by default.
- [ ] **Sandbox naming.** `GET /api/sandbox` and `POST /api/sandboxes` return the same shape; share one record. Consider `/api/sandboxes/{id}`. `GET /api/sandbox` is also the keepalive poll (`X-Sandbox-Poll`), so keep or rename that path on purpose.
- [ ] Not merged, but sharing code: `/api/attributes` and `/api/candidates` both use `attributeSnapshot`, which moves into the Attribute endpoints file.

## Phase 5 — Documentation

- [ ] Response records in place of anonymous objects (moved from Phase 3), so responses are described too.
- [ ] Header comment in `Program.cs`: sandboxes keyed by a URL session ID, idle expiry, the per-user limit.
- [ ] OpenAPI: `Microsoft.AspNetCore.OpenApi` (`AddOpenApi`, `MapOpenApi`), a viewer (`Scalar.AspNetCore`, `MapScalarApiReference`), `<GenerateDocumentationFile>true</GenerateDocumentationFile>`.
- [ ] `.WithSummary`/`.WithDescription`/`.WithTags` or `///` comments on every handler; `///` comments on request and response records (the JSON the pages depend on: `isEventCell`, `structural`, `evidenceLinkIds`, …).
- [ ] Declare the `session` parameter on the `/api` group so the docs show it.
- [ ] Decide whether the API page is served in production or only in development.
- [ ] Shorten README's "Service interface" to a summary plus a link to the generated page.
