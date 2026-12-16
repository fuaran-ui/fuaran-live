# CLAUDE.md — fuaran-live (the Fuaran site: showcase + playground)

This repo is the **serverless, client-only Fuaran site** — one codebase, two static entries deployed as two origins:

- **The playground** (`index.html`) — prompt an LLM with your own key, watch it emit canonical wire-format JSON, and see the `Fuaran.UI` tree render live. No account, no server, no backend.
- **The showcase** (`showcase.html` + the bare teleport receiver `receiver.html`) — the zero-key-egress half: small, self-contained pages, one per capability, grouped by four pillars. Every page delivers its wow from recorded replay artefacts — no key, ever. Its own Fable project (`app/showcase/`) imports **none** of the provider/key machinery, so the built showcase artifact contains no key-egress code — inspectable in the shipped files, enforced by its per-entry CSP.

This repo sits in the Fuaran workspace alongside the `fuaran` F# language tier and the `fuaran-ts` TypeScript reference implementation. Cross-repo development conventions (port allocation, launcher patterns, formatting mandate, publication boundary) live at the maintainers' workspace level and are not shipped here.

## Posture

- **Apache 2.0 from day one**, public by design — like `fuaran-ts`, this plants the canonical-implementation flag. It consumes only the public `@fuaran-ui/*` packages; it must never reference a private sibling or a private package name.
- **No server, no login, no secrets.** The only key-bearing network egress anywhere is the playground's BYOK provider call from the user's browser; the visitor's key is held in the tab only and never persisted to disk by default. The showcase entries send no key anywhere (their one non-`'self'` allowance is the pinned Pyodide CDN — a static, opt-in runtime download for the in-browser Python host).
- **The corpus sink is off in the public build, and that is a build fact rather than a runtime check.** The opt-in anonymous session-corpus contribution (`app/Contribute.fs`) posts only to an endpoint an operator sets in `VITE_CORPUS_SINK`; the public build sets none, so no control renders, no POST has a destination, and the shipped `connect-src` gains nothing. Two rules bind any change here: the builder stays **key-blind by construction** — it opens no key store and `Byok.fs` knows nothing of it, both checked at the source by `test/corpusSink.test.ts` — and the endpoint's admissibility rule stays in the one place (`src/corpus/sink.ts`) the build and the app both read, so the CSP and the code that opens the connection cannot drift. See [`docs/CORPUS-SINK.md`](docs/CORPUS-SINK.md).

## Layout

**Built entirely in Fuaran itself (F#/Fable) — Phase 326.** The playground is one
`Fuaran.MVU` component whose view is one `Fuaran.UI` tree, mounted by
`Fuaran.UI.MVU`'s `Live.treesWith` and drawn through the F# `Fuaran.UI.Renderer`
(Phase 2078); there is no TypeScript app shell, and neither app project uses Feliz,
Elmish or a React hook (`test/pureFuaranSurface.test.ts`). The remaining TS is the
query-portal Fable bridge, the wire-format parity render-hosts, and the CSP origin constants.

```
fuaran-live/
├── index.html              # the PLAYGROUND entry; loads /app/output/App.js, mounts #fuaran-live-fs-root
├── showcase.html           # the SHOWCASE entry; loads /app/showcase/output/App.js, mounts #fuaran-showcase-root
├── receiver.html           # the bare teleport receiver (HOST 2); loads /app/showcase/output/Receiver.js
├── vite.config.ts          # port 24070, base './', per-entry CSP plugin; VITE_SITE=showcase builds the
│                           #   showcase artifact (dist-showcase/, entry renamed index.html); VITE_DUAL_HOST parity pages
├── app/                    # the playground Fable project (compiled to app/output/, gitignored)
│   ├── FuaranLive.fsproj   #   the language tier as published packages, versions from ../Directory.Build.props
│   ├── shared/Brand.fs     #   the SHARED brand module (palette theme + persisted light/dark preference)
│   ├── shared/Interop.fs   #   the SHARED small JS interop helpers (tolerant JSON, fetch-as-text, clipboard, …)
│   ├── shared/PatternBank.fs # the SHARED pattern bank: engine + both seed catalogues (showcase links it)
│   ├── testing/            #   TEST-ONLY probes + flat adapters the vitest suite imports; nothing in the app does
│   ├── Ports.fs            #   IAIProvider + EffectPorts seams (port of the former ports.ts)
│   ├── Byok.fs             #   memory key store + browser effect ports + the Anthropic `fetch` provider
│   ├── SystemPrompt.fs     #   the system prompt = the language repo's drift-checked prompt pack
│   │                       #   (fuaran-dotnet/docs/prompt-pack/system-prompt.md, ?raw sibling import — the
│   │                       #   eval-measured teaching) + a chat-surface overlay; locked by
│   │                       #   test/promptPack.test.ts + closedLoop.test.ts
│   ├── Session.fs          #   in-memory session + closed loop (decode→apply→fold over linked Fuaran.UI.Ops)
│   ├── App.fs              #   the page component: Model/Msg/pure update, its effects + resources and their
│   │                       #   interpreter, the chrome + chat/preview/inspector panes, and the mount
│   ├── ElementSeam.fs      #   the ONE seam for the elements a Node cannot be (the key field, the parity frames)
│   └── showcase/           # the showcase Fable project (own Showcase.fsproj; compiled to app/showcase/output/)
│       ├── Pillars.fs      #   the four pillars (titles, slugs, blurbs)
│       ├── Exhibit.fs      #   the one page frame (title / lede / body / honesty) + the render seams
│       ├── Conformance.fs  #   the CI conformance panel (honest staleness — grey on stale, never fake green)
│       ├── …               #   one file per page, compiled by a glob (+ per-page *.ts helpers + app.css)
│       ├── pyodide.ts      #   the one shared Pyodide loader the three Python pages boot through
│       ├── Registry.fs     #   the page registry: one entry per page, each loaded as its own chunk
│       ├── Pages.fs        #   hash routing + navigation + the pillar index, all derived from the registry
│       ├── App.fs          #   the showcase shell (topbar + pillar nav + routes + footer) + boot
│       └── Receiver.fs     #   the vacant receiver page root
├── app.css (in app/)       # playground chrome styles (the .fl-* classes); showcase chrome rides app/showcase/app.css (.ds-*)
├── scripts/fable-app.mjs   # `dotnet fable` wrapper for BOTH projects — any compiler error fails the build; asserts the required artefacts exist
├── src/                    # remaining TS (NOT the app shell):
│   ├── query-portal/       #   the Phase 324/325 Fable↔TS bridge facade (core.ts + sources.ts)
│   ├── hosts/              #   the wire-format parity render-host iframes (ts/fable) + protocol
│   └── byok/origins.ts     #   provider-origin constants (imported by vite.config.ts for the CSP)
├── fable-host/             # the F# (Fable) parity render host + the query-portal bridge (QueryPortalBridge.fs)
├── test/queryPortal.test.ts   # vitest — the F#↔TS query-portal gate (the shell-coupled tests were retired with the shell)
├── gates/                  # the conformance suite (projection-conformance/, its own vitest config) + the opt-in Playwright gates (parity/, measure/); `test/` is the unit suite
├── run.ps1                 # Stage-1 launcher (dotnet tool restore + Invoke-Pnpm)
└── .github/workflows/      # ci.yml + pages.yml + azure-static-web-apps.yml
```

**Build:** `pnpm run dev` / `build` run `dotnet fable` over both projects (via `scripts/fable-app.mjs`)
then Vite; `fable:app:watch` rebuilds the playground F# live alongside `vite`. Two artifacts, one per
origin: the default `pnpm build` emits the playground (`dist/`, index.html only); `pnpm build:showcase`
emits the showcase (`dist-showcase/`, showcase.html renamed to index.html + receiver.html). Each entry
carries its own CSP: the playground allows `connect-src` to the BYOK provider origins; the showcase
allows `'self'` plus only the pinned Pyodide CDN (the opt-in in-browser Python host). In dev, one Vite
server (24070) serves all entries; the playground door on the showcase landing targets
`VITE_PLAYGROUND_ORIGIN` in production and falls back to this origin's index page in dev.
`VITE_DUAL_HOST=1` additionally emits the `ts-host.html` / `fable-host.html` parity pages.

**`dotnet build` is not a supported gate for the two app projects** (`app/FuaranLive.fsproj`,
`app/showcase/Showcase.fsproj`), and cannot be made one: the Fuaran packages' .NET assemblies are
built _without_ `FABLE_COMPILER` — Fable-only members there (e.g. the renderer's
`StateStore.useStateKeys` React hook, `#if FABLE_COMPILER`-guarded by design) are absent from the
assemblies, and any call site fails FS0039. `dotnet fable` recompiles every package from its
`fable/` sources with `FABLE_COMPILER` defined everywhere, which is why the real pipeline is green. Both fsprojs carry a `FableOnlyGuard` target
that fails a plain `dotnet build` immediately with this explanation (design-time builds are exempt;
`-p:SkipFableOnlyGuard=true` bypasses it). The Fable compile via `scripts/fable-app.mjs` is the
typecheck gate.

**Test gate — `pnpm test` runs BOTH vitest suites, and both are required before any commit.** It
chains `test:unit` (`vitest.config.ts`, the `test/` suite) and `conformance`
(`vitest.conformance.config.ts`, the `gates/projection-conformance/` harness, which executes the
Fable-compiled projector's generated source against the real `@fuaran-ui/*` packages and asserts a
byte-identical re-encode over every Node fixture in the sibling `../wire-format-fixtures` corpus).
The split exists because a projection change can break the byte round-trip while the entire unit
suite stays green — the conformance leg is the only local check that catches it, so it rides the
default `pnpm test` rather than being a separate opt-in run. **There are TWO Fable outputs, and naming only one of them is the commonest way to run a smaller
suite than you think you ran.** Run BOTH before `pnpm test`:

```
pnpm run fable:app   # the playground + showcase apps  -> app/output, app/showcase/output
pnpm run fable       # the fable-host bridge            -> fable-host/output
```

`src/query-portal/core.ts` imports `fable-host/output/QueryPortalBridge.js`, so four suites
(`emission`, `queryPortal`, `refine`, `retrieval`) reach it transitively. Compile only the apps and
those four arrive as **Failed Suites** with `Failed to load url ../../fable-host/output/…` — loud,
not silent, but easy to read as an environment problem and skip past, and the passing count beside
them is then a count over 37 files rather than 41 (measured 2026-09-12: 471 passing without the
bridge, 504 passing + 1 skipped with it). Read the FILE count, not just the test count: `41 passed
(41)` is the shape of a complete unit run. CI runs the same two suites (`ci.yml` runs the unit leg
plus the conformance publisher; `conformance.yml` is the dedicated corpus gate).

## Dependencies

The `@fuaran-ui/*` packages resolve from the public npm registry (`^0.1.0`). The committed
`pnpm-lock.yaml` is authoritative — CI and local installs use `pnpm install --frozen-lockfile`.
For inner-loop iteration against unpublished sibling changes, a temporary `pnpm.overrides`
`link:` bridge to a local `fuaran-ts` checkout works, but must never be committed.

**The NuGet half, and the one rule that governs it.** The F# projects pin the public `Fuaran.UI.*`,
`Fuaran.Core.*`, `Fuaran.Program.*` and `Fable.*` / `Feliz` families, all restored from the public
registry — `nuget.config` declares it FIRST, ahead of the local folder feed, and says why beside the
order: this repo's whole posture is that a maintainer's build resolves what a stranger's build
resolves. **So every id pinned here must be obtainable from the public registry, and a `Fuaran.`
prefix is not evidence that one is** — publication is a property of the registry, never of the name,
and the failure mode is silent in exactly the wrong direction: a pin only a maintainer's local feed
can serve builds perfectly here and makes the repo unbuildable for everyone else, with the first
person to hit it being a stranger who cannot fix it.

`test/restoreGraphPublic.test.ts` is the standing lock, on the same convention as the in-page
emitter locks below. It is an **exact id set** rather than a prefix pattern, precisely because the
prefix proves nothing: a new id reddens the unit suite until someone adds it deliberately, and that
act is where the registry gets checked. The lock is offline, so it does not claim a version is
served _today_ — `ci.yml` restores with no local feed and is what proves that on every push.
Raising a pin stays a separate deliberate act: the four CI workflows that build the playground
check the language tier out at a tier ref (for its prompt pack only; no project compiles that
checkout) and must move together with it, per [`docs/tier-pin.md`](docs/tier-pin.md). The same
suite holds every project inside the repository: no `ProjectReference` or linked source reaches a
sibling checkout, and the showcase deploy builds from published packages alone.

**The shared wire core.** `Fuaran.UI.AiWire` is the portable AI-connector wire substrate that
`app/Byok.fs` and `app/Projection.fs` are built on — the insertion-ordered `JsonValue` model with
its byte-stable canonical writer, the host-bridged parser, the provider contract records and the
one-method `IHttpTransport` egress seam. It was four vendored files in this repo until Phase 1698
published it and deleted the copy. **`app/vendor/` must stay gone** (the lock asserts it): the
parser reads untrusted provider responses, so carrying a copy means owning security fixes for it,
which makes re-vendoring a decision rather than a convenience.

**What is NOT shared, and would not become shared by adopting a package: `app/Agent.fs`'s loop.**
The emit→observe→repair loop in this repo is its own — over a thousand lines of Fable over JS interop and
browser DOM reading, built around the browser rather than ported to it. **No published package
provides that loop.** Phase 1753 checked the public registry directly and found none, and its
finding is recorded here because the opposite assumption is the natural one to make: publishing the
wire substrate removed an obstacle to sharing a loop built on it, and removing an obstacle is not
the same act as sharing. Two consequences for anyone working here: there is nothing to adopt, and
an id that merely _looks_ as though it would provide one must not be pinned unless the public
registry serves it — which is the rule above, and the reason the lock is written the way it is.

**The agent-mode prompt in `app/Agent.fs` is a reference prompt, and
`test/agentPromptReference.test.ts` keeps it one.** It names the six tools the loop registers and the
emit→observe→repair procedure, and teaches by procedure rather than by example: the wire teaching,
with its corpus-generated examples, is the language repo's published prompt pack inlined by
`app/SystemPrompt.fs`, and the agent suffix adds no fenced example of its own. The lock asserts
exactly that shape — no fenced block in the suffix, a tool list that matches the registered tool
table by name in both directions, and a size ceiling. The ceiling is deliberately a number rather
than a judgement: a new paragraph reddens the suite until someone raises it, and that act is where
"does this belong in a public reference prompt?" gets asked instead of assumed. Content that tunes
a loop — few-shot exemplar trees, provider-specific routing, convergence heuristics — is not a fit
for this repo's prompt and does not become one by improving the demo.

## Effect / provider portability (§4l)

Everything effectful is an injected F# interface (`app/Ports.fs`): `IAIProvider` (the LLM call) and `EffectPorts` (clipboard / download / notify / warn). The browser implementations live in `app/Byok.fs` (the Anthropic `fetch` provider + the memory key store + the browser effect ports). The page's pure `update` depends on none of them: it returns its effects as values, and the page's interpreter performs them through the interfaces, so a server host could drive the identical loop with a different provider impl.

## Production security headers — what is set, and what is deliberately not

The shipped policy is split across two files, by what each can enforce. The
Content-Security-Policy that governs script, style, connect and font is a
`<meta>` policy written by `vite.config.ts`; `frame-ancestors`, which is
header-only by spec and silently ignored in a `<meta>` policy, plus the
transport and sniffing headers, live in `public/staticwebapp.config.json`'s
`globalHeaders`.

Two absences are decisions rather than gaps, recorded here because both are
obvious things to "fix" and each would make the posture worse:

- **No `report-to` on the CSP.** A reporting directive names an endpoint that
  receives violation reports. This site is static, serverless and
  account-free — there is no collector to name, and nothing here may acquire
  one casually, since a violation report carries the page URL and the blocked
  resource. A `report-to` naming an endpoint that does not exist is inert
  configuration that reads, to the next person auditing the file, as reporting
  that is switched on. Add it in the same change as an endpoint, or not at all.
- **No CDN in the DUAL-HOST production policy** (`prodCsp`), even though
  `src/query-portal/duckdbSource.ts` would need jsDelivr. That module is
  library code with tests and no shipped entry point wires it, so widening a
  production policy today would buy a capability nothing uses at the cost of
  the default-deny the policy exists for. The `showcaseCsp` DOES name jsDelivr,
  for Pyodide, which is genuinely loaded — the difference between the two
  policies is exactly the difference between a capability that ships and one
  that does not. Wiring the DuckDB source into an entry means widening
  `prodCsp` in the same change; `duckdbSource.ts` says so at the call.

`Strict-Transport-Security` IS set (`max-age=31536000; includeSubDomains`), with
no `preload`: preloading is a submission to a browser-maintained list that is
slow and awkward to leave, and it is a decision about the DOMAIN rather than
about this deployment.

## Formatting mandate

Per the workspace mandate, every commit is preceded by a Prettier pass (`pnpm format` / `pnpm format:check`). TS-side commits run Prettier where F#-side commits run Fantomas; both are non-negotiable.

## Emitter-lock convention (in-page wire is CI-locked)

The showcase pages hand-author wire-format JSON in three shapes: TypeScript object
literals with `$type`, Python dicts in the Pyodide host files (`public/**/*.py`), and
canned strings. Any such surface is an **in-page wire emitter**, and every one carries an
automated certification in the vitest suite. The standing lock + the full emitter inventory
(with every deliberate exclusion and its reason) live in
[`test/emitterLocks.test.ts`](test/emitterLocks.test.ts); Rosetta's byte-parity strip is
additionally pinned in [`test/rosettaParity.test.ts`](test/rosettaParity.test.ts).

**The rule:** any NEW in-page wire emitter ships with its lock in the same change-set.
Hand-authored wire without a lock is a review defect. The strongest available form per
surface is: decode the emitter's output with the real strict decoder (`@fuaran-ui/ops`
`decodeNode`) and assert it re-encodes to itself through `encodeNode` (decode then re-encode
is the identity) – so the emitter is both strictly decodable and already canonical. For a
Python host, run it headlessly (spawn `python`, exec the stdlib-only file, drive its builder
over default inputs), skipping cleanly with a named reason when no interpreter exists. A
surface that genuinely cannot run headlessly is documented as page-manual, exactly like
Rosetta's Pyodide leg – but prefer headless.

What is NOT an emitter: F#-authored trees built through the real `Fuaran.*` constructors and
encoded by `CanonicalJson` / `Fuaran.Core.Wire` are canon-by-construction (the reference
encoder is its own oracle). Adversarial reject fixtures (assert-reject, not assert-canonical)
and scripted-provider fixtures emulating an LLM's lenient-accept emissions are excluded with
their reasons named in the inventory.

## Promotion captures - a build product, not a committed asset

`scripts/capture-exhibits.mjs` drives every showcase exhibit in a real browser and writes one
full-page PNG each into gitignored `dist-showcase/captures/`. **They are never committed**, and that
is settled rather than open: a screenshot in git is wrong the first moment anybody edits the page it
depicts, and nothing says so. What is reviewable is the `--manifest` the same run writes - base URL,
viewport, browser build, and a sha256 per file - which is text, diffs, and says which exhibits
actually changed. The manifest is a build product too, for the same reason; what is committed is the
rule.

The decision, the per-exhibit DOM claims a capture is worth nothing without, the 375px overflow
sweep, and `PLAYWRIGHT_CHANNEL` (drive an installed Chrome/Edge on a machine where the Playwright
binaries cannot be downloaded) are in [`docs/promotion-captures.md`](docs/promotion-captures.md).

## Port allocation

Vite dev `24070`, preview `14070` — the `1407x` / `2407x` slot this repo's own [`ports.json`](ports.json) declares, validated by `roadmapctl ports <workspace-root>` against every other claim in the estate. The app is static; **no server port** is allocated — the "server" half of the slot is the Vite preview port. The two halves are INDEX-PAIRED (roadmap-engine Phase 423, which moved the dev band `24040`–`24049` → `24070`–`24079`); the gate preview ports sit one above each (`14071` parity, `24071` measure), inside this repo's own bands.
