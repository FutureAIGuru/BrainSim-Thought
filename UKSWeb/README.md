# UKS web proof of concept

## Guided experiment draft

Open `/lab1.html` for the Chapter 2 demo: Fido's attributes,
Relationship types, Relationships as Thoughts, and attributes of Relationships.
Presets follow Chapter 2 of *Current Manuscript*: color, tail, barking, yard,
chasing a ball, and Figure 2.3's fetch/frisbee/personal-experience structure.
Graph labels use `[source → type → target]`, including nested brackets; English
descriptions stay in the choice buttons. A choice toggles between adding its
Relationship (+) and deleting it (−). Choices accumulate across steps,
starting with Fido is a dog. Next requires a successful add, delete, root change,
node drag, or expansion in that experiment; Back preserves the graph.
Buttons reflect actual UKS membership after reload and changes from another tab.
Tapping an edge reveals its Relationship Thought, with labels excluded from hit
testing so they cannot intercept edge clicks. Hover details appear at lower left.
The graph measures its own pane rather than the browser. On narrow screens the
prompt and graph stack, with the prompt scrolling independently.

The root field offers suggestions and also accepts an existing Thought label.
Help contains the graph instructions and inactivity note. The color key remains
visible below the graph; the embedded page has no separate site header or footer.
Deleting a Relationship also deletes its dependent attributes through the UKS;
unconnected ordinary Thoughts remain. Reload preserves the session's knowledge.
The draft keeps prompts in JavaScript pending agreement on their UKS representation.
Existing editor and graph pages remain
available at their original addresses. Embed this page using
`https://Brainsim-Thought.onrender.com/lab1.html` after deployment.
The previous `/experiments.html` address redirects to it, preserving session and root.

Open `/demo-frame.html` to preview the demo inside an iframe with a local
approximation of the WordPress header, footer, colors, and typography. The width
selector tests available width, an 820px tablet, and a 390px phone without
reloading the embedded demo or losing its session. This is a development preview,
not a replacement for WordPress or a synchronized copy of its menus.

### Adding another experiment

| File | Responsibility |
| --- | --- |
| `wwwroot/lab1.html` | Chapter 2 layout, facts, steps, title, and default root. |
| `wwwroot/experiments.js` | Common guided-demo engine: choices, add/remove, prerequisites, membership checks, prompts, progress, and Help. No chapter-specific content or graph implementation. |
| `wwwroot/demo-components.js` | Mounts selectors, editors, sequence controls, and results from each step's choices. |
| `wwwroot/uks-query.js`, `wwwroot/uks-sequences.js` | Shared query/editor and sequence component behavior. |
| `wwwroot/experiments.css` | Common responsive layout, typography, colors, buttons, and panels. |
| `wwwroot/uks-graph.js` | Shared UKS graph component: snapshots, root loading, expansion/collapse, refresh, reachable graph composition, component-role descriptions, labels, rendering, camera, and resizing. |
| `wwwroot/graph.js` | Small adapter connecting the standalone `graph.html` controls to the same graph component. It is not a second graph implementation. |

To add a demo, copy `lab1.html` to a new page such as `lab2.html`.
Change its layout, chapter/title, initial root, `facts`, and `steps`. Keep the
common CSS import and `startExperiment({ facts, steps })` call. Do not copy or
modify the common JavaScript for each chapter. Help is populated by the engine.
The existing element IDs are the engine's UI hooks; they can be rearranged.
The prompt column width can be adjusted with `--prompt-width` on that page's
`main` element. More substantial layout differences can be supplied in the page.

Each fact supplies `source`, `relationshipType`, `target`, and an English
`caption`. A quoted multiword target stays one Thought. `sourceFact` names another
fact's array index when the source is itself a Relationship; the engine builds
the bracketed input and adds that prerequisite automatically. `requires` can
name additional prerequisite indices. Each step supplies `title`, `copy`, `try`,
and `choices` (fact indices and component entries). Earlier choices carry forward automatically.
See “Composing a step's content” below for selectors, editors, and result components.

`uks-graph.js` exports `createUKSGraph` for demo engines or independent pages.
Pages use `loadRoot`, `setPresets`, `refresh`, `fit`, and `setLabels`; graph state
and drawing stay inside the component. Hovering expanded components or their
connectors identifies Source, Type, and Target in the lower-left display.
Changes to the common engine, component, or CSS apply to every importing demo.

One ASP.NET Core application serves a relationship editor, a 3D graph page, and JSON operations. It references `../UKS/UKS.csproj` directly. Each sandbox gets an independent UKS instance. Demo selection, shared URL access, and limits live entirely in this web host; it uses the current CJS UKS library without importing the MultiUser branch's UKS changes. No desktop application, Python installation, frontend build, or test project is needed.

## Build and run in Visual Studio

1. Install Visual Studio 2022 version 17.8 or newer with the **ASP.NET and web development** workload and the .NET 8 SDK/targeting pack.
2. Open `UKSWeb.sln` in this folder.
3. Set **UKSWeb** as the startup project if necessary.
4. Choose **Build Solution**, then press **Ctrl+F5**. The browser opens at <http://localhost:5080>.

The separate solution includes only UKSWeb and UKS, avoiding the desktop solution's other dependencies.

## Build and run from a terminal

With the .NET 8 SDK or a later SDK with .NET 8 targeting support installed, run these commands from the repository root:

```powershell
dotnet build UKSWeb/UKSWeb.csproj
dotnet run --project UKSWeb/UKSWeb.csproj --no-build
```

Open <http://localhost:5080>. Stop the service with **Ctrl+C**. Running a framework-dependent build requires the .NET 8 ASP.NET Core runtime (included with the .NET 8 SDK).

## Deploy with Docker / Render

The repository-root `Dockerfile` builds UKSWeb and UKS, then runs the published service in a Linux ASP.NET Core image. The `.dockerignore` includes the two projects and their XML demo content while excluding desktop code and local build outputs.

When ready to deploy, commit and push the web project, deployment files, and independent-instance UKS changes to the branch selected by your host. For a Render Docker web service, use:

- **Branch:** select the branch you intend to deploy. `MultiUser` still deploys the older live demo until you change the host configuration or merge the integration into that branch.
- **Root Directory:** leave empty (the repository root). Do not set it to `UKSWeb`, because the build also needs the sibling UKS project.
- **Dockerfile Path:** `./Dockerfile`.
- **Docker Build Context Directory:** repository root (`.`), if this setting is shown.
- **Docker Command:** leave empty; the image supplies its own start command.

Redeploy after pushing. The application listens on all interfaces at the host's `PORT` environment variable, or port 8080 when PORT is unset. Docker is needed on the build host, not on visitors' computers.

To build and run locally with Docker installed, run from the repository root:

```powershell
docker build -t uks-web .
docker run --rm -p 5080:8080 uks-web
```

Open <http://localhost:5080>. Container restarts and deployments discard in-memory additions. Sandbox links remain valid only while this server process retains their in-memory UKSs.

## Try it

1. Add **Fido**, **is-a**, **dog** using the three fields.
2. Look up **dog** in the Thought content area. **Fido** appears as a child.
3. Add **Rover**, **is-a**, **dog**. The displayed children refresh to include both.
4. An ordinary relationship such as **Fido**, **is**, **brown** can also be added. It does not make brown a child of Fido: children specifically follow the UKS is-a hierarchy.
5. Click the trash button beside **Fido** to delete that Thought from UKS. The child list refreshes automatically. This deletes the Thought, rather than just its parent relationship.
6. Add **dog**, **has**, **fur**, then show **dog**. A separate `[dog → has → fur]` row appears alongside the children. The scrollable list shows only direct stored relationships, including parent relationships; it does not include inherited attributes or evaluate exceptions. Each relationship row also has a trash button. It deletes that specific stored relationship while preserving its source, relationship type, and target Thoughts.

After a lookup, the displayed Thought's content refreshes every two seconds, including changes made in another browser tab. Editing the lookup field does not change the watched Thought until **Show content** is pressed. Unchanged results retain their existing rows; changed results preserve the list's scroll position. Automatic requests pause while the page is hidden and resume when it becomes visible. No server or UKS changes are required for this polling mechanism.

Opening a demo entry URL creates a fresh in-memory UKS. Opening a copied address reuses that exact UKS with full access. Editor and graph tabs preserve the current content. The service is separate from any running desktop BrainSim process. Restarting the service discards its sandboxes and invalidates their links.

## Three-field statement input

The personal demo editor parses each field using `StatementInputParser.cs`, which calls the existing UKS phrase and nested-statement functions.

- Existing Thought labels are reused. Quoted labels such as `"family dog"` can contain spaces literally.
- Source and Target phrases put attributes before the noun: `big dog` creates/reuses `dog.big`.
- Relationship type phrases put attributes after the verb: `has 3` creates/reuses `has.3`. Nouns follow the desktop singularization convention. `have 4` normalizes to `has.4`, including inside nested Relationships; other verb forms are preserved.
- Bracketed arrow expressions can occupy any field. Both `->` and `→` are accepted.

For example, enter these three fields:

```text
Source:             [Fido->gets->wet]
Relationship type:  IF
Target:             [[Fido->is->outside] AND [weather->is->rainy]]
```

The existing parser makes the conclusion and premises possible Relationships (`gets.?`, `is.?`) and retains IF/AND as structural Relationships with inherited capabilities. Entering the rule does not assert that Fido is outside, that the weather is rainy, or that Fido is wet. The Added message shows the complete nested expression. The content list continues to show stored direct Relationships; inference uses the existing UKS query API.

A statement that can't be parsed is undone, so it leaves no partial additions.

## 3D graph explorer

Click **Explore UKS in 3D** on the editor, or open `/graph.html`. The link preserves the current demo session and root label. The graph page uses [3d-force-graph](https://github.com/vasturiano/3d-force-graph), pinned to version 1.80.1 and loaded from jsDelivr, plus three-spritetext 1.10.0 from esm.sh for visible labels. It requires internet access to those CDNs and a WebGL-capable browser; no Node.js or frontend build is needed.

- Enter a root label and press **Load root**. Initially only that Thought appears.
- **Single-click a node** to expand its immediate incoming and outgoing relationships; click an expanded node again to collapse it. Descendant neighborhoods that are no longer reachable through another expanded branch are removed too. Neighbors do not expand until clicked. Loading a root again resets the explored view.
- **Click an ordinary edge** to replace it visually with its actual relationship Thought and three connector edges: source → relationship, relationship type → relationship, and relationship → target. Those connector edges are structural display elements and cannot be expanded. The source, type, and target nodes remain normal expandable Thoughts. For example, expanding `dog → has.4 → leg`, then clicking the `has.4` node, lets you navigate to `4`. Collapsing a promoted relationship node restores the ordinary edge. These operations do not modify UKS content or consume quota.
- Node labels are shown by default. Uncheck **Labels** to hide them; hovering still shows the full label. Hover over an edge for its relationship type and endpoints; arrows indicate direction.
- Already-expanded neighborhoods refresh automatically every two seconds; **Refresh now** performs an immediate check and fits the graph. New nodes are also fitted into view automatically so they cannot be added off-screen unnoticed. Unchanged graphs keep their view and are not rebuilt. Disconnected branches disappear. Unexpanded neighbors stay unexpanded. Refresh pauses while the page is hidden and checks immediately when it becomes visible again.
- Drag the background to rotate, scroll to zoom, and right-drag to pan. **Fit graph** frames all revealed nodes; expansion also fits after the layout settles.
- Gold denotes the root, blue denotes unexpanded nodes, green denotes expanded nodes, and purple denotes relationship nodes and their structural connectors. Only the current demo session's content is returned. No inherited relationships are computed.

The graph pages read through `GET /api/thoughts?labels=dog&include=graph&session=<key>` (described below). Returned `nodes` carry labels; `links` carry source/target IDs and a `type` label. The IDs are the Thoughts' labels, including generated `unl_…` labels, so unnamed Thoughts and nested Relationships can be explored. This is a read-only view; expanding nodes does not consume the Thought allowance.

Expanded neighborhoods are refreshed with `separate=true&expand=true`, up to 256 labels per request (larger graphs in batches); Thoughts deleted meanwhile come back in `missing`. No descendants are fetched unless their nodes were explicitly expanded.

Expanded neighborhoods refresh through the shared graph component's batch API. HTML and JavaScript responses require cache revalidation. Reload the page after changing static files; restart the service after changing server code. An already-open tab continues using the scripts it loaded until reloaded.

## Demo links and shared addresses

Most visitors open a demo URL and use the page directly:

```text
http://localhost:5080/?demo=Demo1.xml
http://localhost:5080/graph.html?demo=DemoText.xml
http://localhost:5080/graph.html?demo=NatureAnimals.xml&root=Fido
```

The server recognizes filenames and demo names from its packaged XML catalog. Each entry link opens a fresh UKS loaded from that XML. The source XML remains unchanged. Desktop modules do not execute in the web host; these pages explore and edit the stored content.

The **XML dropdown at the top right** is the only demo control. Changing its selection immediately opens a fresh copy of the selected file. Standard UKS starts from the normal initialized content. There is no separate create button or sharing toolbar.

The page automatically preserves its current content with a short opaque `session` key in the URL, along with the demo and root. Refreshing or moving between the editor and 3D page reopens the same content. Users do not need to manage IDs or accounts.

**Copy the address bar to share the current live demo.** Anyone with that address has full access, including additions and deletion. There are no viewing/editing modes or separate editing secrets. To distribute fresh-start demos, use a URL containing only `demo` (and optionally `root`), without a session key.

## Warnings when leaving changes

Selecting another XML file opens it immediately. Leaving, closing, reloading, and switching demos never prompt about edits. Moving between the editor and graph for the same session preserves its content; reloading the session does too.

Switching demos does not immediately erase the previous one. Its original address continues to work until inactivity expiration or a server restart. The footer explains when edits are deleted.

## Inactivity expiration

Sandboxes expire after **30 minutes without user activity** by default. Set `SandboxIdleMinutes` to a positive number to change this; fractional minutes are supported. For example:

```powershell
$env:SandboxIdleMinutes = '15'
dotnet run --project UKSWeb/UKSWeb.csproj
```

Manual browsing, page opens, edits, and trusted input such as graph dragging, scrolling, and typing reset inactivity. Any visitor using a shared address can keep that session active. Local input is reported through a throttled activity request; no heartbeat runs merely because a tab is open.

Automatic refresh calls carry `X-Sandbox-Poll: 1` and do not reset inactivity. An unattended visible tab therefore expires normally. When the server reports `sandbox_unavailable`, the pages stop polling, disable edits, and invite the visitor to choose an XML file again. The expired URL is never silently replaced with fresh content.

The server checks expiry before admitting a request and sweeps idle entries periodically (at most once a minute). Requests already in progress hold a lease until their response completes. Cleanup skips busy sandboxes rather than blocking behind their work; a manual operation gets a fresh idle interval after it finishes. Cleanup removes the UKS from the registry and drops expired graph handles. Memory is reclaimed by normal garbage collection.

## Configuring XML demos

The web project links the top-level `BrainSimulator/UKSContent/*.xml` files into a `Demos` directory in its build and publish output. Docker includes the same content. No duplicate XML source files are needed.

To use a different server-controlled catalog, set the **`DemoDirectory`** configuration value or environment variable to a directory of XML files. Relative paths are resolved against the application's content root. Only top-level XML files in that directory are available. Browser requests select a catalog entry; arbitrary file paths, traversal paths, and remote URLs are rejected. Add files and restart the service to refresh the catalog.

## Sandbox isolation and Thought allowance

Each session key identifies an independent UKS, including its own initial content. Each request works on its session's UKS by name; there is no ambient selection. Each sandbox has its own lock, so operations in different sandboxes can proceed concurrently. Graph handles are checked against the selected UKS, including batch requests.

Each sandbox may add **1,000 stored Thoughts** by default. Links count too, including automatically created hierarchy and sequence links. The complete XML-loaded or standard initial content is excluded from this allowance. Deleting additions releases capacity; deleting initial content does not grant extra capacity.

Set **`ThoughtLimitPerUser`** to another positive integer through service configuration or an environment variable. The existing configuration name is retained:

```powershell
$env:ThoughtLimitPerUser = '2000'
dotnet run --project UKSWeb/UKSWeb.csproj
```

The allowance is approximate: it is checked before each addition, so the addition that crosses it is kept (a text import is at most 1 MB), and later additions return HTTP 409. Reads and deletion remain available at the limit; deleting content makes room again. Statements and text imports that fail partway are undone. The allowance is intended for small demonstration sandboxes.

## Service interface

The complete reference for every endpoint, its parameters, and its responses is generated from the code: open `/scalar` on a running server (for example `http://localhost:5000/scalar`). The OpenAPI description it reads is at `/openapi/v1.json`, for tools that generate clients. Both are available in production. The viewer's script is served by this host (no CDN), telemetry is off, and "Try it" requests go directly to this host, never through Scalar's proxy. The notes below explain the design.

`POST /api/sandboxes?demo=dogs` creates an XML-loaded sandbox; omit `demo` for standard initialization. Returns `id`, `demo`, `thoughtLimit`, `idleTimeoutMinutes`, and `hasChanges`. Creation is explicit; reading pages or existing sandbox metadata never calls this operation when a session key is supplied.

`GET /api/sandbox?session=<key>` returns `id`, `demo`, `thoughtLimit`, `idleTimeoutMinutes`, and `hasChanges`. Unknown or expired keys return HTTP 404 with `code: "sandbox_unavailable"`. `GET /api/demos` returns the public XML catalog.

All content operations below require `session=<key>`. The key grants full access; no separate credentials or editing headers are used. Successful additions and deletions mark the session changed. Content responses include `X-Demo-Changed: 1` once it has been edited, reporting whether the session has been edited.

`POST /api/statements`, with `Content-Type: application/json`:

```json
{"source":"Fido","relationshipType":"is-a","target":"dog"}
```

Calls `StatementInputParser.Add`, which resolves labels and attribute phrases, parses nested Relationships, and calls the existing UKS statement API. Standard sandboxes use `CreateInitialStructure()`; XML sandboxes use `LoadXml()` and establish their allowance baseline after loading. Returns readable `source`, `relationshipType`, and `target` expressions, formatting nested Relationships recursively. Normal UKS relationship rules apply, including inverse normalization.

`GET /api/thoughts?labels=dog&include=children,linksTo`:

```json
{"thoughts":[{"label":"dog","children":[{"label":"Fido"}],"linksTo":[{"id":"unl_1042","source":"dog","relationshipType":"has","target":"fur"}]}],"missing":[]}
```

Reads Thoughts of the selected sandbox by label: repeat `labels` for several (up to 256). Labels not found are listed in `missing` (not an error). `include` (comma-separated or repeated) chooses what each Thought carries:

- `children`: its direct children, sorted by label.
- `linksTo`: its directly stored outgoing relationships, sorted by type and target. No inherited attributes or rules; those come from `/api/attributes`.
- `history`: the values displaced from it (`AddStatementRecordingHistory`), newest first, each with `relationship`, `validUntil` and `secondsAgo`.
- `graph`: a graph packet for the 3D pages. Add `expand=true` for direct connections and `sequenceValues=true` for the values of sequence cells. One combined `graph` covers all the Thoughts; with `separate=true` each Thought gets its own `graph`. A node's display label can show the Relationship in bracket notation.

Only explicit response data is serialized, never the graph objects. Requests are serialized within each sandbox.

Sequence detection uses direct `VLU` link identity, then follows `NXT` until the end or a repeated Thought. Each sequence describes its ordered cell labels and optional cycle endpoint. Each cell supplies its `sequenceValue` separately, preserving repeated values as distinct positions.

Both graph pages use `uks-graph.js` for sequence composition, compact rigid rows, whole-row dragging, camera fitting, and graph-command Help. The controller's `loadThoughts([label, ...])` displays multiple starting Thoughts. Call `loadThoughts([])` to clear the view.

`DELETE /api/thoughts?label=Fido` resolves the label in the selected session, then calls `Thought.Delete()`. Use the same endpoint for a Relationship, passing the row’s `id` as the label. A missing label returns HTTP 404 and a blank label returns HTTP 400.

For example, `GET /api/thoughts?labels=dog&include=children&session=<key>` lists children in that UKS. Use the same session key for POST and DELETE.

This project uses the BrainSim Thought API: `Thought`, `Link : Thought`, `LinksTo`, and `LinksFrom`. Every Thought has an immutable containing `Store`. Equality distinguishes containing UKSs, so identical labels in different sandboxes remain distinct. Only response data is sent to the browser, never live UKS objects.

The `*_wpftmp.csproj` file in the desktop folder is a generated WPF build file. It is not referenced by this project or solution.

## Before a public deployment

The current web host still needs resource controls beyond per-sandbox Thought quotas: a total sandbox/memory cap, limits on sandbox creation and concurrent expensive operations, and limits on statement field sizes and graph response work. XML baselines consume memory too; quotas check additions after previewing an operation, so a large rejected input can still consume CPU and temporary memory.

The web project and Docker images target .NET 8, whose support ends November 10, 2026. Upgrade the web host and container runtime to a supported release such as .NET 10 before ongoing public operation. See [Microsoft's support notice](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/).

Use HTTPS for shared demo addresses. The 3D page currently executes scripts loaded from external CDNs; self-hosting the complete graph dependency bundle would remove that external script trust from pages whose URLs grant access to demo content.

Run a single application process/replica with the current in-memory design. Multiple processes have different session registries; requests routed to another process cannot find existing content. A restart intentionally loses its sandboxes. Plan memory/error monitoring and deployment restarts accordingly.


## Search, inheritance, and exceptions demo

Open `/lab2.html` for the second guided demo, or `/demo-frame.html?lab=2` to test it inside the WordPress-style frame. Its three steps show effective attributes (with direct/inherited provenance), candidate search from selected attributes, and the dog/Tripper leg-count exception. The attribute dialog uses dropdowns throughout. Candidate scores are the existing UKS ranking, not probabilities; displayed match counts are checked against effective attributes.

`lab2.html` contains the sample facts, steps, and selectable vocabulary. `experiments.js` manages the common progression and optional initial facts; `uks-query.js` manages reusable query controls and results; `uks-graph.js` remains the only graph implementation. On a fresh sandbox the page seeds a small animal hierarchy; reloads preserve edits while the sample Thought Tweety remains present. The third step's Tripper exception starts absent and can be added or removed. The comparison highlights differing relationship types for the same target.

`GET /api/attributes?label=Fido&session=<key>` calls `GetAttributes` and returns effective relationships with inheritance depth/category. These are query values, not stored Relationship handles. `GET /api/candidates?root=animal&types=has&targets=fur&types=is&targets=brown&session=<key>` accepts up to 16 attribute pairs, calls `SearchByAttributes`, and returns up to 100 positive-score candidates with graph handles and effective match counts. The graph displays the first 32 together; individual candidates can be inspected. Query patterns are temporary unlabeled Thoughts, detached in a `finally` block. All query calls use the sandbox lock; no underlying UKS changes are required.


Query-demo results now live in the wider left column. Thought selection loads attributes immediately; it needs no submit button. The Thought Manager lists direct relationships using the existing children endpoint and deletes the chosen stored handle through the relationship endpoint. Inherited results are managed at their originating Thought.

Attribute responses include `evidenceLinkIds` and `evidenceThoughtIds`. They come from `UKS.GetEvidence`: the inheritable links from the source up to the Thought that stores the attribute, nearest first, then the stored attribute. `depth` is the number of inheritance links in that evidence, not a candidate search score. If a computed result has no matching stored support, its evidence arrays are empty. The evidence is supporting stored links, not an internal search execution trace. Candidate responses include the effective attributes matching their search criteria with the same evidence metadata. The shared graph controller's `setEvidence(attributes, {fit, automatic})` displays and highlights those stored links in orange, including structural connectors if a highlighted Relationship is expanded. Clicking an attribute focuses its support; polling refreshes the selected explanation without refitting the camera.


Background refresh pauses while a select/input is focused or any dialog is open; polling no longer disables controls. The attribute dialog opens beside the left edge of the graph and is clamped to the viewport. Experiment instructions follow query results immediately above navigation. Supporting relationships change color to orange without changing line/arrow size. Emphasis expires after two seconds; automatic polling updates evidence without renewing the timeout. The supporting graph remains visible after its colors return to normal.


The query demo opens with no selected Thought or results. The exception step uses the same selector as attribute lookup and shows only the selected Thought's effective attributes. Its suggested add/remove relationships are filtered to that Thought: Tripper's leg count/barking exceptions and robot-dog's food/fur exceptions. `robot-dog is-a dog` is a baseline fact; explicit negative properties are optional. Adding an exception removes the inherited default from effective results; removing it restores the default. Existing sandboxes missing robot-dog receive only its baseline membership via the configurable `seedGroups` bootstrap, without resetting prior edits. The Thought Manager places Add and Delete to the right of their dropdown rows.


## Language lab (Lab 6)

Open `/lab6.html` or `/demo-frame.html?lab=6`. Experiment 1, Learning What Words Mean: three animals have been seen and no word heard; hearing phrases while looking at one of them gives each word weighted `means` links to it and to its class. It uses no part of the interpreter.

- The lab starts from `BrainSimulator/UKSContent/DemoWords.xml`, an ordinary XML demo; a page names its demo with `<body data-demo="words">` (`?demo=` in the address wins). The XML is made from `DemoWords.txt` by `UPDATE_LAB6=1 dotnet test UKS.Tests/UKS.Tests.csproj --filter Lab6WordsTests`; the same tests run the lessons (`wwwroot/lab6-lessons.json`) headless.
- `POST /api/hear` with `{"phrase":"Good dog.","attending":"O1","language":"English"}` associates each word with the Thought attended and its classes (`PlasticityAgents.Associate`). Only words of that language lose weight by not being said.
- `GET /api/meanings` lists every word and what it may mean, the strongest first.
- `POST /api/agents/create-classes` and `/api/agents/bubble-attributes` run `ClassAgents.CreateClasses` and `BubbleAttributes`.
- `GET /api/tree?depth=3` also reads the levels below (in `levels`, by ID); rows say whether they are still being learned (`isPlastic`) and name their picture (`image`, from `hasImage`).
- `uks-tree.js` options `weightBars`, `images` (a picture's label to its URL) and `expand` (levels open at first). The components are in `uks-words.js`; pictures are `wwwroot/images/<label>.jpg`.

Experiment 2, Language Is Not Meaning: a sentence with blanks to choose, in English, Spanish or French, goes around the book's Fig 9.4 (input language, templates and classes, meanings, output language), and is answered in the same language. Each blank is a combo box: pick a word or type one. It starts from the standard UKS.

- `POST /api/language` with `{"text":"What are dogs?","answerIn":"ES"}` (`answerIn` EN, ES or FR; omit it for the language of the input) reads what was said with the sandbox's `LanguageAgent` (`UKS/Agents/Agent.Language.cs`) and returns JSON: `answer`, `outcome`, `waitsFor`, and for each of `sentences` its `words`, `reading` (the winning templates as a tree), `matches` (every template that matched), `meanings` and `results` (relationships, whole and as `from`/`type`/`to`), `said` (sentences generated, with their templates) and `attempts` (for a sentence nothing read, how far each template got). `"add": true` adds to the last input: an explanation, a correction, yes or no.
- The first call loads the three languages' text files (`UKSContent`, copied beside the program), about half a second. The newest 20 sentence records are kept; neither they nor the languages count toward the Thought limit.
- The sentences are data (`wwwroot/lab6-sentences.json`); `UKS.Tests/Lab6LanguageTests.cs` checks that each means the same in every language and can be answered in each. The components are in `uks-language.js`.
Experiment 3, One Word, Many Forms: a word is stored in the present singular, and modifiers change it, by rule or by exception (`uks-inflection.js`).

- `GET /api/language/forms?text=dogs chased feet` (1 to 8 English words) returns for each word its base word, modifier and what made it: `how` is `rule`, `exception` or `base`; `rules` is the rule after the general ones it is an exception to, each a `baseEnding` and a `formEnding`, sequences of letters and wildcards; `rejected` holds what an exception blocks (goed), `guesses` what an unknown word could be a form of (wugs), `forms` the word's other forms. It uses the sandbox's `InflectionAgent`, not the language agent.

Experiment 4, How Templates Build a Meaning: the winning reading of any sentence, drawn as boxes over the words, each box showing its template as a sequence whose elements sit over what fills them (`uks-reading.js`). New words are allowed (`isNew`), as are "Did you mean" questions; a sentence nothing read shows the templates that came nearest.

- `GET /api/language/words?language=EN` lists the base words known in a language with their classes (the page asks for it when a step opens, which loads the languages).

Experiment 5, Type Anything, Teach Anything: a conversation, examples that play themselves (`lab6-examples.json`, checked by `UKS.Tests/Lab6LanguageTests.cs`), the templates and rules learned, and the UKS tree (`uks-talk.js`). `POST /api/language` returns `templates` (every learned template: its `sequence`, what it `means`, its weight) and `learned` (rules this input taught, such as `[more→hasProperty→isTransitive]`).

Under the graph's panel a strip counts the whole UKS (`showSize` in `startExperiment`, `uks-size.js`): `GET /api/size` returns `nodes`, `relationships` and about how many `megabytes`. A step's `prepare` names a request that loads what it needs, so the counts are right from the start.

What these pages share (slots for wildcards, how meanings are written, the panel over the graph) is in `uks-language-parts.js`.

- A step's `freshUKS` can name its `demo` (`''` is the standard UKS); every experiment starts fresh, so going back to Experiment 1 starts it over.

## Algorithms lab (Lab 5)

Open `/lab5.html` or `/demo-frame.html?lab=5`. Five experiments: asking and telling (`.?` asks, `??` matches anything, `.!` writes), a pointer moved by hand with `@` paths, a context block choosing between cases, a program (FollowWord) run step by step or in slow motion, and Alphabetize (which of two words comes first). The programs and their data are the UKS text file `wwwroot/lab5-algorithms.txt` (excerpted from the desktop's Algorithm.xml), imported into a new sandbox through the page's `seedText` option; `UKS.Tests/Lab5AlgorithmsTests.cs` runs them headless. The components are in `uks-algorithms.js`.

- `POST /api/actions` with `{"action":"[Fido->is-a.?->??]"}` carries out an action without storing it (`ApplyTestOrSetAction`): a `.?` type returns the matching links, a `.!` type writes. An `@` path is not followed here; only the runner follows it.
- `POST /api/runner/execute?instruction=movePointer` executes one stored instruction (`AlgorithmRunner.ExecuteInstruction`).
- `GET /api/runner/context?block=FollowWord_Responses` lists a context block's cases, their tests and current scores, and the case that would run.
- `GET /api/runner` also reports `lastWave`, what the last wave executed. The sandbox's runner keeps the links a program writes (`WorkingLinkLifetime` forever), so readers can examine them.

## Sequences demo

Open `/lab3.html` or `/demo-frame.html?lab=3`. The four steps cover spelling, matching letter fragments, recording order on a 3-by-3 color pad, and recognizing/completing melodies. Words are added by dropdown selection; all sequence VLU links are always shown. Tune examples are short public-domain melody phrases with quarter-second duration units and Web Audio playback. Matching compares ordered values, not timing intervals or rhythm. A partial match is an exact contiguous fragment of a stored sequence, rather than approximate spelling/pitch matching.

The page supplies words, fragments, color-order examples, tunes and step text. Shared `experiments.js` handles progression; `uks-sequences.js` handles sequence input/results; all graph behavior remains in `uks-graph.js`. The sequence lab always requests `sequenceValues=true`, including graph expansion and root changes, to include VLU targets and links alongside the NXT chain. Sequence cells remain a rigid row; exposed distinct value Thoughts occupy a separate row and repeated values share their canonical Thought. Graph discovery continues to follow VLU/NXT identities, without requiring SeqElement classification.

`POST /api/sequences` accepts `{kind:"word"|"colors"|"music",label,values:[...]}` within the selected session. Words and music use the existing UKS `AddSequenceAndLink` with compression disabled. Color examples use `CreateFirstElement`/`InsertAfter` to keep remembered cells independent of disposable live input. Writes are previewed in a separate in-memory UKS for the existing Thought allowance. A repeated identical addition reuses its sequence; an occupied name with different content returns 409. `GET /api/sequences?kind=...` lists that sandbox's demo sequences. `GET /api/sequences?kind=...&match=<JSON array>` uses `FindSequencesByActivation` to return complete matches and occurrences within stored sequences, including offset, matched length and the following values. This remainder supplies music completion. Search uses a temporary, unlabelled options Thought that is deleted afterward; it creates no stored query sequence.


The shared graph temporarily disables its global centering force when fixed sequence rows are visible. Otherwise that force can push free referrer nodes far away while trying to balance an immovable row. Links into a sequence start use a shorter, stronger spring (including expanded Relationship target connectors); owners remain free to drag. Ordinary centering resumes when no sequence rows remain.


All three guided demos use the shared `guided-demo` layout: a 411px left pane, a bounded explanation above a persistent scrollable `action-zone`, optional independently scrollable results, and a bottom Try This region above Back/Next. Choices, query controls, keyboards, digit pads and tune controls all live inside the action zone. Its size is independent of the number of controls; step changes reset its scroll position and ordinary updates preserve it. Feedback space is reserved so messages do not resize the actions. Try This reserves approximately two extra text lines (7.5 line heights total), scales with its font, and scrolls on overflow; responsive height caps keep navigation reachable in smaller viewports.


The author-written step fields `title`, `copy`, and `try` accept trusted HTML, including `<strong>`, `<b>`, `<em>`, `<br>`, `<p>`, `<ol>`, `<ul>`, and `<li>`. Use JavaScript template literals (backticks) for multiline content, for example:

```javascript
try: `<strong>Try these steps:</strong>
  <ol>
    <li>Add <b>Fido is a dog</b>.</li>
    <li>Click the Relationship to explore it.</li>
  </ol>`
```

These HTML fields are supplied only by the experiment author. UKS labels, visitor input, query results, and status messages still render as plain text. Try This and explanation containers support block elements such as lists and remain scrollable.


Refreshing a guided demo resumes its current step and completed-step gates, input selections, entered sequence buffers, displayed query/match results, scroll positions, graph roots/expansions, node positions and camera view. Each tab stores its UI state in sessionStorage, keyed by the UKS session and experiment path. Results and graph handles are revalidated against the live UKS on restoration; the browser does not restore an old copy of the knowledge store. A different session/demo has separate progress, shared URLs do not transfer a visitor's UI state, and expiry/server restarts still discard UKS content. Browser storage failures leave the demo usable with ordinary initial UI state. No exit warnings are installed.


For embedded demos, the shared session client also remembers the active sandbox ID/root for each demo path/XML selection in that tab. When WordPress reloads an iframe's original URL without a `session` parameter, the iframe recovers that sandbox and its UI progress. An expired remembered sandbox starts a fresh demo; an explicitly supplied expired/shared session still reports unavailable. Choosing an XML file explicitly clears that destination's remembered session so it continues to create fresh content. All of this uses tab-scoped browser storage and does not extend server lifetime or introduce exit warnings.


Relationship annotations retain their source/type/target components in the graph even if the base Relationship was previously displayed only as an edge. The server projects those components from the actual UKS Link fields, recursively handling nested Relationship endpoints. The shared selection helper keeps that structure when trimming a snapshot to a selected fact, and composition replaces the ordinary edge with its represented Relationship node to avoid duplicate representations. These component connectors are display metadata, not newly asserted UKS relationships. Genuinely disconnected stored content remains separate; the renderer does not invent a connection to the current root.


Clicking a represented Relationship now collapses it even when its components were revealed automatically for an annotation. The view restores its ordinary edge and hides dependent annotation branches, leaving their stored UKS links and added-choice state untouched. Clicking that edge reopens the Relationship. Explicit collapsed IDs are tab-state data, survive refresh, and are respected by automatic polling. Adding a newly selected annotation reveals the relevant source components again. Disconnected explicit roots are preserved; collapse filters a dependency branch rather than inventing connections or deleting content.


Reset Content beside Fit View starts a fresh sandbox for the same demo/XML baseline and returns to its first step. Guided demo baseline facts are seeded normally; progress, inputs and graph view start fresh under the new session ID. The old shared address is not modified. This action also works when the previous sandbox has expired and needs no departure confirmation.

Choices accumulate by default. To start a new set of action buttons at a particular step, set `inheritChoices: false` alongside that step's `choices` array. Subsequent steps accumulate from that boundary until the next such reset. For example:

```javascript
{ title: 'A fresh set of choices', inheritChoices: false, choices: [5, 6, 7],
  copy: '...', try: '...' }
```

This changes which choices are offered, not the stored UKS content. Use Reset Content when the knowledge store itself should start fresh.


To remove only selected preset choices while retaining others, use `removeChoices: [0, 1]` on a step. These numbers index the page's facts array, like `choices`. Removal is applied after that step's additions and carries forward; a later step can offer a removed choice again by listing it in `choices`. Neither `removeChoices` nor `inheritChoices` deletes a stored relationship.

To start a step with an empty graph view, set `clearGraph: true` on it. Entering the step (Next, Back or a progress button) clears the view; the UKS keeps its content, unlike `freshUKS`, which starts a new sandbox.

### Composing a step's content

A step's `choices` array accepts fact indices and reusable component entries in display order. All controls and results live in the scrollable action area; Try This remains below it. Experiment 1's fifth step now includes a Thought selector, Thought Manager, and attribute results. Experiments 2 and 3 use the same component mechanism.

```js
{
  title: 'Advanced topics',
  inheritChoices: false,
  choices: [
    14, 15,
    { component: 'thought-selector', id: 'subject' },
    { component: 'attribute-editor', label: 'Thought Manager…' },
    { component: 'attribute-results', source: 'subject', height: '12rem' }
  ]
}
```

`demo-components.js` mounts the components; `uks-query.js` and `uks-sequences.js` own their behavior and state. The experiment HTML supplies facts, steps, selectable vocabulary (`query`), words, and tunes (`sequence`). For a Thought Manager without a `query` configuration, vocabulary defaults to the page's facts. Supply `query.subjects`, `query.types`, and `query.targets` to offer additional selections.

| Component | Purpose / step mode |
| --- | --- |
| `thought-selector` | Choose the subject in attributes/exceptions mode. |
| `attribute-editor` | Open the existing Add/Delete attribute dialog. |
| `attribute-search` | Attribute checkboxes that search automatically when changed, in candidates mode. |
| `attribute-choices` | Attribute checkboxes without the enclosing search group; changes search automatically. |
| `attribute-results`, `candidate-results` | Output of the current query; optional `source` names the selector/search `id`. |
| `word-input` | Dropdown-only word selection, immediately adding its spelling. |
| `color-pad`, `note-keyboard` | Input controls for colors or music respectively. |
| `sequence-input` | Current input pattern. |
| `sequence-finder` | Shared steps 2–4 finder: Clear, Remember, Match, followed by Match first/Match last checkboxes. |
| `sequence-actions` | Action-row-only variant of the finder. |
| `sequence-match` | Match the current letter, digit, or note buffer. |
| `remember-sequence` | Store the current color order. |
| `tune-selector`, `playback` | Select/learn a tune or play entered notes, in music mode. |
| `sequence-library` | Stored-sequence list. VLU links are always visible in sequence labs. |
| `sequence-results` | Sequence display, matches, or melody completion output. |
| `html` | Trusted author HTML, for example `{component:'html', id:'note', html:'<b>Try this</b>'}`. |

Use the step's existing `query: 'attributes' | 'candidates' | 'exceptions'` or `sequence: 'spelling' | 'letters' | 'colors' | 'music'` to choose its mode. There is one candidate-search stream, one subject-attribute stream, and one sequence stream per page, with at most one instance of each control/result component per step. Candidate search and a Thought selector can coexist with separate candidate and attribute results. The optional result `source` binds to that stream's selector/search ID; it does not create additional independent queries. Place the producer and its results in the same step. `height` optionally bounds the result box; results scroll when longer.

Components carry forward like fact choices. An `id` identifies a component across steps; otherwise its component name does. Repeating its ID/name updates it in place. Use `inheritChoices: false` to start fresh, or `removeChoices: [14, 'attribute-editor', 'subject']` to remove selected fact indices, component names, or explicit IDs. These settings affect the offered UI only, never delete UKS data.


The Thought Manager dialog has a **Use menus** checkbox. Checked, Source Thought, Relationship type, and Target offer preset identities without a NEW item. Unchecked, they become text fields sent unchanged to the same `/api/statements` parser as the table page. Examples include `big dog`, `have 3`, a sequence such as `^c a t`, and bracketed nested Relationships or IF/AND expressions. Menu mode quotes noun choices to retain exact identities; text mode leaves parsing to the server. The selected mode is retained in the tab's saved demo state.


Preset facts have a single `target` field. There is no separate `targetLabel`. Quote a literal target in `target` when required by the parser; English wording belongs in `caption`. The statement endpoint returns the actual Relationship and endpoint handles, and the guided engine retains that result to recognize parsed facts and restore their state after refresh.


Candidate results use compact list rows. Each row shows matched/selected attribute count and the search weight returned by SearchByAttributes, matching the Windows query display. Query links use its default weight of 0.9. Stored Relationship and inheritance-link weights determine the returned values. Attribute result rows show inherited origin/hop count and the effective Relationship weight returned by GetAttributes. Checkbox changes search automatically after a short debounce; clearing all selections clears candidate output. There is no Find candidates button.


Results components default to their natural content height. They do not stretch to fill leftover space or have an internal height cap. The action/content area scrolls the entire ordered choices list, including any candidate results, later Thought selectors, and attribute results. Try This and Back/Next remain outside this scroller.


Input shortcuts: choosing a graph root displays it immediately; Enter also commits a typed root or highlighted root suggestion. Enter in the Thought Manager's Target textbox performs Add and leaves the dialog open. Selecting a preset word stores/displays it directly; Enter in the custom Word textbox performs Add. The Show/Add buttons remain available. IME composition Enter does not trigger these shortcuts.

Graph JavaScript libraries are snapshotted in wwwroot/external and served locally. See [external/README.md](wwwroot/external/README.md) for pinned versions, licenses, download sources, and update instructions. No JavaScript CDN is required; Google Fonts and the WordPress preview logo remain external resources.


The temporal-sequence step uses `sequence: 'colors'` with a `color-pad`. Its nine squares reference the UKS's existing red, orange, yellow, green, blue, purple, brown, pink, and white Thoughts. Each selection (and Undo/Clear) updates a private live VLU/NXT chain through `POST /api/sequence-input`; this input is excluded from remembered examples. Remember order stores an independent sequence, so subsequent input edits cannot delete it. The shared graph colors the actual color Thoughts; sequence cells retain their normal structural colors, even when displaying their VLU target names. The core UKS library is unchanged.

Remember and Match in the color and music steps clear the input only after success, without clearing the stored/matching graph or result list. Match retains a separate submitted pattern for refresh, page restoration. Include `sequence-finder` after `sequence-input` instead of separate Remember/Match components to keep actions and matching options together.

The finder sends `matchFirst` and `matchLast` booleans to `/api/sequences?match=`. The host adds the existing UKS `mustMatchFirst` / `mustMatchLast` properties to its temporary search-options Thought. Neither checked allows a contiguous match anywhere; first requires a prefix, last requires a suffix, and both require the whole sequence. Changing a checkbox reruns the entered or last submitted pattern without clearing new input. Options survive page refresh.


Guided pages are named `lab1.html`, `lab2.html`, and `lab3.html`; each lab contains numbered experiments. The frame preview selects a lab with `/demo-frame.html?lab=3`. Update embedding URLs to the new page names. Shared `experiments.js` and `experiments.css` retain their names.

Lab 3's spelling experiment opens at `word` with its relationships expanded. Selecting a word creates its ordinary `is-a word` relationship and displays the selected spelling alongside the word hierarchy. Word sequence owners are children of `word`; color sequence owners belong to `color-sequence`, and music sequence owners to `melody`. No `DemoSequences` grouping is created.

Sequence graph cells have no permanent text labels; hovering identifies the actual Thought (for example, `w:cat-seq0`) without synthetic position annotations. The stored-sequence chooser, detail heading, and VLU/NXT listing use those element names. Adding a spelling accumulates its expanded word owner alongside earlier additions; choosing a stored spelling replaces that expanded set with the selected word. This set is saved in the tab's demo state.

Experiment 2 uses a typed letter pattern in `sequence-input`, with Clear, Remember, and Match (Enter also matches). Its pattern remains visible after Remember/Match and across refresh; Clear empties it. Sequence matches appear as compact rows: owner label on the left, values on the right with matched values highlighted. Clicking the label still opens the sequence. Undo is removed from the shared finder.


Experiment 3 records timed color orders. Color clicks measure intervals rounded to quarter-second units, clamped to 1–12. Three seconds without another click ends capture; only Remember learns the order. Manual Remember ends capture immediately; Match cancels automatic remembering and searches only color values. Clear and leaving the step cancel capture/playback timers. Order names (`o:1`, `o:2`, ...) are allocated by the server under the sandbox lock.

Each stored color cell has two VLU links: its color Thought and a `delay:N` Thought beneath `duration`. Delay Thoughts store their integer unit count in V; `duration` supplies the inherited `isSequenceMetadata` property. The existing UKS `GetElementValue` accepts an optional ancestor class; its default and `SeqElement.VLU` select a primary, non-metadata value. Replacing a primary preserves metadata, prepending moves all facets together, and deleting a duration preserves the color. Flattening and matching therefore ignore durations, without adding sequence positions. Timed color examples are built independently so differently timed orders never share disposable cells.

The graph returns and draws all VLU facets, with duration values in a separate row. Selecting a stored color order starts visual playback: the corresponding color square lights up and the input display builds the replayed pattern using stored delays. Playback is cancellable by a new action and does not run through the recording handlers or create new orders. The older paragraph stating that the core UKS is unchanged predates this timing extension.

The shared graph exposes `setPlayback(cellId)` / `setPlayback(null)`. A single glow sprite follows the active cell's rendered object, with no changes to position, size, or UKS content. It cannot intercept node/edge picking. Timed color replay advances the halo using stored delays; stored melody and remainder playback advance it with their note schedule. Completion, Clear, step changes, or another playback clear it. The frame callback runs only while a halo is active.

Selected patterns now persist in every finder until Clear is pressed. Remember, Match, the three-second capture timeout, library selection, and playback do not clear or replace them. Color capture closes after remembering/matching so its final delay stays fixed, and refresh does not remember the same retained capture again. Adding another color explicitly extends the retained pattern and resumes capture. Playback progress appears separately in the results area.


Experiment 4 uses an inline SVG piano keyboard (C4–C5, including black keys). Its keys support mouse, touch, Enter, and Space; clicking sounds a short note and appends it to the retained pattern. No image-map coordinates, external audio assets, or Use opening button are needed. Preset names are Twinkle, Mary, and Ode; their `delays` arrays live beside `values` in lab3.html and use the same quarter-second units as color timing.

Notes are ordinary Thoughts named C4, E4, C#4, etc., beneath `note`; the web host no longer creates `note:` labels. Stored melody cells have note and duration VLU links. Entered melodies record tap intervals independently from the color pattern, close after a three-second pause, and receive server-allocated names t:1, t:2, etc. Remember and Match preserve input until Clear. Matching ignores durations.

Stored melody playback and remainder playback schedule audio from saved delays, with synchronized piano-key highlighting and graph-cell halos. Clicking another key, Clear, a step change, or new playback stops queued audio and highlights. Selecting a stored melody replays it; selecting a preset fills the input, and Remember learns it.


All lab navigation bars have Quit immediately left of Next / More demos, returning the containing page to https://futureaisociety.org/demos. Music dropdown captions may be long; their first word supplies the newly created Thought name. Choosing a tune only fills the retained notes and timings. Pauses end capture without learning; only Remember stores it. Remember reuses existing sequences with identical values and delays, under the sandbox lock. Search never creates a learned sequence.

The table page (index.html) has Save and Load beside Show content. Save exports the selected root's descendants and outgoing dependencies using UKS.ExportTextFile, then downloads a UTF-8 .txt file through the browser. Export uses a private UKS copy so temporary formatter labels do not alter the live store. Load reads only the file selected by the user and merges it with UKS.ImportTextFile. A preview validates the import and Thought allowance before touching the live store; uploads are limited to 1 MB and bounded nesting/line lengths. Temporary server files are removed after each operation. No local filesystem permission is needed beyond the normal download/file chooser.

GET /api/text-export?root=... returns the existing UKS text format and a download filename; POST /api/text-import accepts {content:...}. Text import now restores the formatter's existing V: metadata on standalone Thoughts, including integer delay values. Round trips retain sequence structure, timings, and matching; repeated merges do not create copies. Save/load status remains separate from the auto-refresh status.
