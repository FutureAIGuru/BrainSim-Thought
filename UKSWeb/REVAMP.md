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

## Phase 4 — Merge overlapping endpoints (done 2026-11-29)

Candidates. Each needs a decision before it's done, and each changes `wwwroot/`.

- [x] **One read endpoint** (2026-11-29; items "describing one Thought" and "the graph's three modes"). `GET /api/thoughts?labels=…&include=children,linksTo,history,graph&expand&separate&sequenceValues` replaces `/api/children`, `/api/events` and `/api/graph` (`label`, `labels[]`, `ids[]`). Response `{thoughts: [{label, children?, linksTo?, history?, graph?}], missing, graph?}`: one combined `graph`, or with `separate=true` one per Thought. Labels not found go in `missing` instead of a 404. `/api/attributes` stays separate (it evaluates rules). Names follow the UKS API (`Labeled`, `Children`, `LinksTo`, `AddStatementRecordingHistory`). `GraphEndpoints.cs` removed. Pages: `uks-graph.js` has `read(labels, options)` and `readThought(label)` (throws a 404-style error, which `experiments.js` and the graph's single-root lookups rely on); `index.html`, `uks-query.js` and `demo-components.js` read `thoughts[0]`. Verified: all 14 old reads give identical data (smoke test converts the new responses back to the old shapes); the changed scripts pass `node --check`. Pages spot-checked by the user.
- [x] **Listing and matching sequences** (2026-11-29). `GET /api/sequence-matches?values=` is now `GET /api/sequences?match=`: without `match` it lists, with it it searches (`FindSequencesByActivation`, as before). Responses unchanged (`{sequences}` / `{matches}`). `uks-sequences.js` and README updated.
- [x] ~~**Two ways to store a sequence.**~~ Not merged (user, 2026-11-29): the live input is kept apart so it can't match itself.
- [x] ~~**Statements vs text import.**~~ Not merged (user, 2026-11-29): the pseudo-English statement parser does a different job from the parser of formatted relationships.
- [x] ~~**Sandbox naming.**~~ Left as is (user, 2026-11-29). The shared response record for `GET /api/sandbox` and `POST /api/sandboxes` goes with the Phase 5 response records.
- [x] Not merged, but sharing code: `/api/attributes` and `/api/candidates` share `AttributeSnapshot` in `AttributeEndpoints` (done in Phase 2).

## Phase 5 — Documentation

- [x] Response records (2026-11-29). Every response is a named record beside its handler (`SandboxInfo`, `DemoEntry`, `ThoughtsResponse`/`ThoughtEntry`/`LinkRow`/`HistoryEntry`, `StatementAdded`, `AttributesResponse`/`AttributeRow`, `CandidatesResponse`, `TextExport`, `SequencesResponse`, `GraphPacket`/`GraphNode`/`GraphLink`, ...); every error is `ApiError(error, code?, limit?)`. Optional fields are omitted, not sent as null. `GET /api/sequences` has one response type with `sequences` or `matches`. JSON unchanged (smoke test identical).
- [x] OpenAPI + viewer (2026-11-29). `Microsoft.AspNetCore.OpenApi` 10.0.10 (`AddOpenApi`, `MapOpenApi` at `/openapi/v1.json`) and `Scalar.AspNetCore` 3.3.0 (`MapScalarApiReference` at `/scalar`), both in production (user's choice). `GenerateDocumentationFile` on (CS1591/CS1573 suppressed: not every member or parameter needs a comment); summaries, `<param>` tags and record `<param>` docs appear in the description. `[ProducesResponseType]` on each handler declares its response and error types; `RequireSandbox` adds the 404 and `DocumentSandboxSessions` the required `session` parameter to every sandbox endpoint. Scalar serves its script from this host; telemetry off; proxy off (`ProxyUrl = ""`), so "Try it" requests never go through proxy.scalar.com. `Microsoft.OpenApi` pinned to 2.13.1: the 2.0.0 the OpenAPI package pulls in has a known high-severity vulnerability (GHSA-v5pm-xwqc-g5wc).
- [x] Header comment in `Program.cs`: sessions, idle expiry, the approximate limit, and where the documentation is.
- [x] README: the service section starts by pointing to `/scalar`. Not trimmed further: the rest explains design, which the generated reference doesn't.
- [ ] Link rows use the UKS names (`source`/`relationshipType`/`target` → `from`/`linkType`/`to`). Bigger than it looked: the same names are used by the lab definitions (~70 author-written facts in lab1/2/4.html), the pages' state, and page state saved in visitors' browsers (`uks-query.js` checks `row.relationshipType`), so a rename there invalidates saved state. Awaiting the user's decision on scope (API only with a mapping in the pages, or everything).
- [ ] Candidates for the UKS API (the web service should mirror the API, and its simplifications may move back): reading history (the counterpart of `AddStatementRecordingHistory`, now `ThoughtEndpoints.History`); the sequence cell helpers (`SequenceCell`: value without metadata, delay facet, next cell). Each is the user's call, since the core API is frozen.
