# The language-tier pin — what `ref:` means in the workflows, and how to bump it

Four workflows check the F# language tier out as a sibling
(`repository: fuaran-ui/fuaran-dotnet`, `path: fuaran-dotnet`) at an exact
`ref:` — `ci.yml`, `pages.yml`, `azure-static-web-apps.yml` and `parity.yml`,
the four that build the playground bundle. No project compiles that checkout
(Phase 2140 moved the last one, the showcase, to packages); the one input read
from it is the playground's prompt pack, which `app/SystemPrompt.fs` inlines with
a `?raw` import. The showcase deploy (`azure-static-web-apps-showcase.yml`) and
the projection-conformance gate (`conformance.yml`) build nothing that reads the
tier's source, so they no longer check it out at all.

This document is that pin's rationale and its bump procedure. It lives here
rather than in the workflows because it was duplicated verbatim across all six
workflows that carried it then, and a fifty-line comment copied six times drifts:
on 2026-09-09 every copy still opened by announcing a release tag of `v0.12.0`
while the `ref:` beside it read `v0.79.0`, five bumps later. One copy can be
wrong; six copies are wrong in different places.

Each workflow now carries a short pointer here and the `ref:` itself.

## One binding: `Directory.Build.props` (Phase 2079)

Every F# project here reads its package versions from the repository's
`Directory.Build.props`, which declares ONE version property per producing
repository: `FuaranUIVersion` (the whole `Fuaran.UI.*` family, including
`Fuaran.UI.AiWire` and the program loop's UI adapter `Fuaran.UI.Program`),
`FuaranCoreVersion` (`Fuaran.Core.*`), `FuaranProgramVersion`
(`Fuaran.Program.Runtime`), and one each for the Fable, Elmish, Elmish.React
and Feliz toolchain packages (the last three read by the parity host alone since
Phase 2078). No project file spells a number.
`test/restoreGraphPublic.test.ts` locks three things about it: every pin reads a
property that file declares, each producer family reads its own one property,
and the `ref:` every workflow checks the tier out at equals
`v$(FuaranUIVersion)`. Since Phase 2140 all three projects compile the tier as
packages at that one property, so `app/Projection.fs`, `app/shared/Brand.fs` and
`app/navigator/Cursor.fs` — compiled into both the playground and the showcase —
compile against one tier version by construction; the `ref:` lock now keeps the
playground's prompt pack teaching the same release the playground compiles. Two
further locks in the same suite keep the posture from eroding: no project
reference or linked file reaches outside the repository, and the showcase-only
workflows check no tier source out.

### Why each project binds as it does

- **The playground (`app/FuaranLive.fsproj`) takes published packages**, since
  2026-08-26 (it began, like the others, as project references plus linked
  `Fuaran.UI.Ops` sources). It consumes the bounded program loop, which is
  distributed as a package declaring its own `Fuaran.UI.*` dependencies; a
  ProjectReference to `Fuaran.UI` substitutes that project for the package's
  dependency while Fable still extracts every other `Fuaran.UI.*` package's
  sources into `fable_modules/`, where `Fuaran.UI` is then out of scope and the
  compile dies in thousands of errors. Linked copies of Ops/OpStream sources
  compounded it with a second definition of the same modules. So the whole
  family became packages, at one version.
- **The parity render host (`fable-host/FableHost.fsproj`) takes published
  packages since Phase 2079.** From the first public release it took
  ProjectReferences plus four linked `Fuaran.UI.Ops` / `OpStream` source files
  (`Repair.fs`, `JsonDecode.fs`, `Introspect.fs`, `CanonicalJson.fs`), to keep
  its Fable graph minimal and in step with the source defining the contract.
  Every linked file's module ships Fable-source-packed in the published
  `Fuaran.UI.Ops` and `Fuaran.UI.OpStream.Abstractions` packages, and the
  linked set had to be extended by hand each time the decoder grew a
  dependency (twice: `Introspect.fs`, then `Repair.fs` at v0.90.0). In CI the
  checkout was pinned to the same release tag the packages carry, so the parity
  view compared the same contract either way; as packages, both sides of it —
  this host and the TypeScript host's `@fuaran-ui/*` packages — are what a
  stranger restores.
- **The showcase (`app/showcase/Showcase.fsproj`) takes published packages
  since Phase 2140.** Until then it bound the tier by SOURCE, through six
  ProjectReferences into the sibling checkout this document's `ref:` names: its
  Git for Interfaces page runs `Fuaran.UI.OpStream.Dag.Merge` (the structural
  3-way merge engine) in the browser, and that package was published for .NET
  hosts only — no `fable/` sources, by the language tier's recorded decision
  (its Phase 2128) — so Fable could not compile it from the registry, and the
  binding could not be mixed (one ProjectReference among packages is the
  substitution failure described for the playground above). The language tier
  reversed that decision (operator ruling, 2026-10-06; its Phase 2139), and the
  0.96.0 nupkgs of `Fuaran.UI.OpStream.Dag.Merge`,
  `Fuaran.UI.StyleObserver.Abstractions` and
  `Fuaran.UI.LayoutObserver.Abstractions` — the three members the showcase uses
  beyond the playground's set — each carry their `fable/` sources (checked by
  opening the published packages, 2026-10-21). The six references became
  `PackageReference`s on `FuaranUIVersion`, with no source edit: a package at a
  release tag compiles the same sources the tag's checkout held. The proof was a
  cold build in a layout where no tier checkout existed beside the repository,
  with an empty package cache: the Fable compile, the projection-conformance
  gate and the showcase build were green, and every showcase route rendered in a
  browser, Git for Interfaces' merge included.

## What the pin is

**No project compiles this checkout.** Every F# project consumes the language
tier as published nuget.org packages at `FuaranUIVersion`. What the `ref:` still
decides is which release's prompt pack (`docs/prompt-pack/system-prompt.md` in
the tier) the playground ships as its system prompt, and which one
`test/promptPack.test.ts` checks it against. That is still a pin in every sense
the package pins are, spelled as a git ref: the prompt teaches a tier, and it
must be the tier the playground compiles. Until Phase 2140 the showcase also
compiled its tier from this checkout, which is what the history below records.

**It is a release TAG, and a tag is immutable**, so it is no less deliberate
than the bare commit SHA it replaced. It was a SHA from Phase 761 until v0.75.0,
for a reason that has since expired: the showcase had adopted contracts
postdating every released tag, so no tag could compile it.

**The corpus checkout beside it stays UNPINNED, deliberately** — that is the
shared conformance gate, and pinning it would let this repo certify against a
specification the format has moved past.

## Bumping it is a SOURCE-AFFECTING act

Not housekeeping. A tier release that widens a record breaks every full-literal
construction of it in `app/showcase/` and `app/`, so the version raise and the
source migration land in ONE commit and cannot be split. Since Phase 2140 that
cost arrives through `FuaranUIVersion` alone — the packages carry the contract —
and the `ref:` moves with it so the prompt pack the playground ships names the
same release.

**To bump: raise `FuaranUIVersion` in `Directory.Build.props` and the `ref:` in
the four workflows that carry one together** (grep the ref), with the source
migration and the package-raise checklist below in the same commit. The
restore-graph suite refuses the commit that moves one without the other.

## Why the two siblings are pinned differently

The tier is PINNED and the corpus is NOT, and the asymmetry is deliberate.

The tier's checkout feeds the shipped prompt (and, until Phase 2140, the
showcase's compile). Floating it on a default branch meant any upstream push
could redden this repo with no commit here — which is exactly what happened on
2026-07-27, when a required `RenderContext` field landed upstream and all six
workflows then carrying the checkout failed on a CI-only commit — or change the
prompt the playground ships without anyone here choosing it. An exact ref turns
that into a deliberate bump.

The corpus is the shared conformance gate every host certifies against, and the
whole point of giving it one home is that all hosts see the same current
specification. Pinning it would reintroduce precisely the drift that split
bought out.

## Why a tag was not automatically the more rigorous choice

Worth keeping, because the intuition runs the other way. Phases 692–694
flattened `NodeKind` and reshaped the authoring surface (`TextSource`,
`NodeId`, `SemanticStyle`, `SelectOption`). This repo adopted that contract
while no release tag carried it — v0.6.0 was the newest and PREDATED the change
— so a tag pin named a contract the source no longer targeted, and every
workflow compiled the migrated app against the old types. The pin moved to a
commit SHA, which is at least as deliberate as a tag (a tag can be moved; a SHA
cannot), on the stated intent of returning to a tag once the tier cut a release
carrying the flattening. v0.12.0 was that release; the return was made there,
and its tree was one test-only commit ahead of the SHA the pin had named, so
the contract compiled against did not move at the switch.

## History — what each raise cost

- **v0.12.0** — the return to a tag, after the SHA era described above.
- **v0.75.0** — the release that let the pin return to a tag a second time,
  after the showcase had again adopted contracts postdating every released tag.
- **v0.78.0** (2026-09-08, with the package pins in `app/FuaranLive.fsproj` and
  `app/showcase/Showcase.fsproj`): widens `Action.Navigate` to a
  `(TextSource, NavigateTarget)` pair, adds a required `Node.visible`, adds
  `SwitchCase.when` while making its `match` optional, and adds
  `RenderContext.CustomHashFloor` — every one of which the showcase source
  names. It also carries the Fable dynamic-Huffman inflate fix the teleport
  receiver needs to accept a bundle any standard deflater produced, and the
  print-break, node-tooltip and upload-sink members.
- **v0.78.1** (same day) — not a widening. The renderer's resume path named a
  wire type its Fable-only arm never opened, so v0.78.0 built for .NET and
  failed to Fable-compile for every consumer, this repo included through both
  the packaged playground copy and the project-referenced showcase copy. The
  showcase checks the tier out, so the ref is what carries the fix here.
- **v0.79.0** (2026-09-09, Phase 1627) — the tier's first deliberately BREAKING
  release in some time: `RenderContext` gains a required `Csp` field, so every
  full-literal construction of it in `app/showcase/` stops compiling. That is
  the source-affecting cost this document warns about, arriving in full, which
  is why the four `Csp = Csp.Permissive` assignments landed in the SAME commit
  as the ref. `Permissive` is the tier's own canonical default and emits
  byte-identical output, so the showcase's rendered bytes did not move.
- **v0.80.0** (2026-09-10, Phase 1669) — **the cheapest raise this document
  records, and worth writing down for that reason.** Against v0.79.0 the tier's
  whole `src/` delta is one file: `ProviderCallTelemetry` gains an optional
  `Subject` member. Nothing under `app/showcase/` constructs that record — the
  grep is empty across `app/` and `test/` — so the record widening cannot reach
  this repo at all, and the raise cost ZERO source migration. That is the
  exception rather than the rule: a raise is a source-affecting act by default
  (v0.79.0 is the worked example), and the way to know which kind you have is to
  diff the tier's `src/` between the two tags and check whether the showcase
  names what moved. Do that BEFORE budgeting the raise, not after.

  It rides with the package-pin raise the showcase's conformance needed —
  `@fuaran-ui/ui` 0.20.0, `renderer` 0.22.0, `ops` 0.25.0, `schema` 0.21.0, and
  `fuaran-py` 0.5.0 — which is what carries the declared FileUpload upload
  ceilings into both conformance arms. The playground's packaged `Fuaran.UI.*`
  pin in `app/FuaranLive.fsproj` is a separate slot on its own rhythm and did
  not move here.

- **v0.90.0** (2026-10-03) — a ten-release jump, and source-affecting in three
  ways the showcase names. `Node` gains a required `Fallback` (the two
  hand-built `Node<unit>` literals in `Relay.fs` and `Rosetta.fs` set
  `Fallback = None`); `ModuleAffordance` gains `Scope` (`AgentReadable.fs` sets
  `None`, which is the page itself); and the dataframe surface — `DataFrame`,
  `ColExpr`, `Agg`, `Transform`, `DataFrameCodec` — moved out of `Fuaran.Core`
  into the `Fuaran.Compute.DataFrame` package, namespace `Fuaran.Compute`,
  reached through the tier's own reference (`open Fuaran.Compute` in
  `LivingSheet.fs`, `Charts.fs`, `PatternBank.fs`; the GroupBy aggregate list
  is annotated `Agg list` so its `{ Name; Fn; Of }` literals do not resolve to
  `FragmentSignature`). `Cell` gained a `Decimal` case, so `cellText` gains the
  arm. The tier pins `Fuaran.Core.*` at 0.34.0, so the showcase's two direct
  Core pins (`Function`, `Wire`) moved 0.21.0 → 0.34.0 in the same commit — a
  number left behind is an NU1605 downgrade, which kills the Fable cracker.
- **v0.91.0** (2026-10-04, Phase 1882) — a raise of the second, cheap kind,
  found by the diff the v0.80.0 entry asks for. Against v0.90.0 the tier's
  library delta the showcase can reach is `Fuaran.UI.Ops/JsonDecode.fs`,
  `Fuaran.UI/PreEmitValidate.fs` (the expression bound now counts a rounding
  scale, so a document near `MaxExprNodes` that v0.90.0 accepted may be refused
  — the release is classed breaking for that BEHAVIOUR, and no showcase page
  authors a document near the bound) and the re-synced embedded renderer
  bundle; the rest is the new `Fuaran.UI.Program*` adapter packages, which no
  showcase project references. No showcase record widened and the tier still
  declares `Fuaran.Core.*` 0.34.0, so the two direct Core pins did not move.
  The one source edit rides for completeness rather than necessity: the
  `SlotTree` arm in `TypedQuestion.fs`'s `spaceText`, whose absence has been an
  incomplete-match warning since Core 0.31.0 grew the tree space. It rides with
  the `@fuaran-ui/*` 0.29.0 set (`ops` 0.29.0, `schema` 0.25.0, `ui` 0.23.0,
  `renderer` 0.26.0) and `fuaran-ui` 0.8.0, the releases carrying Phases 1810,
  1811, 1812 and 1892 — which is what cleared the projection-conformance
  quarantine's TypeScript entries and its four Python 1812 / 1892 entries.
- **v0.93.0** (2026-10-12, Phase 2215) — the release carrying Phase 2177's
  `FormFieldKind` reshape: every case's `value` is a `Binding<JVal>` and its
  handler is one `onChange` taking a `JVal`, so Checkbox and Toggle no longer
  have an `onToggle`. The showcase needed no source edit at this raise, because
  Phase 2210 had already moved its form fields onto the
  `FormFieldKind.*Declarative` helpers, whose signatures did not change; that
  was verified by compiling the showcase against a `v0.93.0` source archive laid
  out as the sibling (`--noCache`). The tier declares `Fuaran.Core.*` 0.36.0,
  which the floor already met. It rides with the `@fuaran-ui/*` v0.30.0 set
  (`schema` 0.26.0, `ops` 0.30.0, `renderer` 0.27.0, `ui` 0.24.0, `ai-tools`
  0.14.0, `charts` 0.14.4, `op-stream` 0.11.4) and `fuaran-ui` 0.9.0, and the
  specification checkout's temporary pin to its last pre-2177 commit goes with
  it: that pin existed only because no pinned host had released 2177 yet.
- **v0.94.0** (2026-10-15, Phase 2243) — a breaking release for F# consumers:
  `PreEmitValidate.DefectSeverity` is gone (the tier reports one
  `Fuaran.Core.Severity`, which gains `Info`), both render contexts hold their
  egress, hash-floor, CSP and scope settings in one `Policy` record, and a client
  context is built by `Render.RenderContext.create` plus `with`. The showcase's
  four full `RenderContext` literals (`AgentReadable`, `Exhibit`, `Send`,
  `TypedQuestion`) became `create` with `Runtime` and `Policy` set; each keeps
  its explicit non-local egress denial, which is also `RenderPolicy.defaults`.
  Verified by compiling the showcase against a `v0.94.0` source archive laid out
  as the sibling. The tier declares `Fuaran.Core.*` 0.36.0 and
  `Fuaran.Program.Runtime` 0.9.0, which the floors already met.
- **v0.96.0** (2026-10-18, Phase 2306) — a two-release jump over v0.95.0, and
  source-affecting in two ways the showcase names. `Fuaran.UI.Hashing.sha256Hex`
  is gone (Phase 2309): the tier hashes through `Fuaran.Core.Hash.sha256Hex`, the
  same lowercase hex over the same bytes, so `Charts`, `Relay`, `Rosetta`,
  `Skins` and `TimeMachine` call it there and no rendered hash moves (TimeMachine's
  private alias went with it). `TreeOp` gained `PatchStyle` at v0.95.0 (in
  Phase 2291) and the tier's diff now emits it, so the op-name summaries in
  `Charts` and `Pandas` gain the arm rather than raising a match failure on a
  style edit.
  Verified by compiling the showcase against a `v0.96.0` source archive laid out
  as the sibling. The tier declares `Fuaran.Core.*` 0.36.0 and
  `Fuaran.Program.Runtime` 0.9.0, which the floors already met.
- **v0.96.0, the showcase leaves the checkout** (2026-10-21, Phase 2140) — no
  version moved. The showcase's six ProjectReferences became PackageReferences
  at `FuaranUIVersion` (see "Why each project binds as it does"), and the
  showcase deploy and the conformance gate stopped checking the tier out. The
  `ref:` stays in the four workflows that build the playground, for its prompt
  pack, and its meaning narrowed from "the showcase's compiled tier" to "the
  prompt the playground ships".
- **v0.97.0** (2026-10-28, Phase 2227) — the release that moves the tier onto
  Fuaran.Core 0.38.1's typed column, and source-affecting in the ways Core's
  `0.37.0` migration notes list. Every `{ Name; Type; Cells }` column literal in
  `Charts`, `LivingSheet`, `LinkedBrushing`, `PivotSandbox` and `TypedRefusal`
  is a typed builder (`Column.ofStrs` / `ofInts` / `ofFloats` over a `Vector`,
  `AllValid`), every schema entry a `Field.create`, and the table reads go
  through `Table.tryColumn` / `Table.rowCount` / `Column.cell`; `Fuaran.Core.Row`
  is gone, so the row accessors spell `Map<string, obj>`; `WireVersioning` reads
  its widgets through Core's typed `Decoder` (the `Decode.*Field` helpers left)
  and qualifies `Versioning.Evolution`. Two wire changes ride the release, both
  re-pinned rather than worked around: a multi-select carries `values` and no
  `value` (its Phase 1962, so `SelectSpec.Value` is an option), and a member at
  its declared default leaves the canonical form (its Phase 2300 rule 1 —
  `Flex.wrap: false`, `Heading.variant: Standard` and thirteen more). The
  Rosetta exemplar's TypeScript and Python hosts drop `wrap: false`, and its
  Rust and Go WebAssembly artefacts were rebuilt from hosts carrying the same
  rule (`public/rosetta/PROVENANCE.md`). The tier declares `Fuaran.Core.*`
  0.38.1 and `Fuaran.Program.Runtime` 0.10.0, so both floors moved. It rides
  with the `@fuaran-ui/*` v0.31.0 set (`ops` 0.31.0, `schema` 0.27.0,
  `renderer` 0.28.0, `ui` 0.25.0, `ai-tools` 0.14.1, `charts` 0.14.5,
  `op-stream` 0.11.5), the TypeScript release carrying the same two wire rules.
- **v0.99.1** (2026-10-29, Phase 2399) — a two-release jump (0.98.0 was never
  released; 0.98.1 and 0.99.1 were), and source-affecting in three ways. Core
  0.40's wire module folds `Canon` into `Canonical`, so every `Canon.render` is
  `Canonical.write Rendering.CrossHost` and `Canon.typed` is `Canonical.typed`
  (`Ask`, `AgentReadable`, `TypedQuestion`, `WireVersioning` and a probe);
  `Versioning.Profile` is `Versioning.Capability`, and an envelope that will not
  parse is a typed `EnvelopeRefusal`, read through `EnvelopeRefusal.describe`.
  `CellFormat.Number` / `Currency` / `Percent` gain the fraction digits and the
  locale a figure may carry (its Phases 2490 / 2499), so every literal states
  `None` for them. And Core 0.40's op stream adds a non-generic `Anchor` record
  (a chain boundary) to the `Fuaran.Core` namespace, beside placement's
  `Anchor<'Id>`: the qualified `Fuaran.Core.Anchor<NodeId>` now resolves to the
  record and fails, so the navigator names it unqualified under
  `open Fuaran.Core`. The tier declares `Fuaran.Core.*` 0.40.2,
  `Fuaran.Compute.DataFrame` / `ColumnOps` 0.41.0 (transitive) and
  `Fuaran.Program.Runtime` / `Bounded` 0.13.0, so both floors moved; Core 0.40.3
  and Program 0.13.1 are released but were not adopted, the floors being what
  the release was built and certified on. The `@fuaran-ui/*` v0.31.0 set did
  not move: it is still the newest on npm, so the four fixtures the tier now
  certifies and those packages cannot encode (a figure's locale and fraction
  digits, a metric's comparisons) are quarantined on the TypeScript arm.

- **v0.104.0** (2026-11-11, Phase 2647) — a five-release jump over v0.99.1, and source-affecting for the showcase's merge pages. The UI op-stream DAG is Core's DAG: `DagMerge.mergeDag` is the one merge, and `TreeMerge`, `DagReplay`, `DagPrimacy` and `MergeConflict` are gone; a refusal is a typed `ReconcileFault` with a class. The Git for Interfaces, Counterfactual and Time Machine pages were rewritten over `DagReconcile` (the reconciliation policy over Core's conflict report) and show the refusal envelope, the agreement rule and Core node addresses. `Fuaran.Core.*` moved 0.40.2 → 0.42.0; `Fuaran.Program.Runtime` stays at 0.13.0. It rides with the `@fuaran-ui/*` v0.33.1 set (`ops` 0.33.1, `schema` 0.28.1, `renderer` 0.29.1, `ui` 0.27.0, `ai-tools` 0.14.3, `charts` 0.15.1, `op-stream` 0.12.1).

- **v0.108.0** (2026-11-27, Phase 2756) — a four-release jump over v0.104.0
  (0.105.0 is the tier's announced breaking cut; 0.106.0, 0.107.0 and 0.108.0
  follow it), taken for the derivation trace (`Derivation.trace`, its Phase 2749)
  and the renderer's derivation disclosure under `RenderPolicy.DerivationTrace`,
  which the Show Your Working page is built on. Source-affecting in three ways,
  each a recorded breaking entry of those releases: a select option's and a map
  marker's `Label` is a `TextSource` (its Phase 2811), so every literal option
  label is `TextSource.Literal`; Core 0.45's function registry carries its gate
  context as a type argument, a hole declaration states its composed `Slots`, a
  capability declares its result, and a signature names each hole by a qualified
  name under a segment grammar, so the Pattern Bank registers its patterns as
  `FunctionRegistry<unit>`, with `Returns.Value(SlotTree(Some kind))` and each
  hole named by its address (its labels, "a label", are not segments); and
  Core's `ValueSpace` gains `Document`, which both question-table readers name.
  Two behaviours moved under the suite: a precedence merge that met an edit
  beside a removal of its node refuses with typed `DeleteModify` entries, where
  the fold used to fault (its Phase 2695; Time Machine's test now asserts the
  typed refusal), and the palette offers the new plain `Text` node (its Phase
  2536), which `@fuaran-ui/ops` 0.33.5, the newest on npm, predates, so the
  structural-edit sweep declares it a TypeScript-decoder lag that reddens when
  npm serves it. `Fuaran.Core.*` moved 0.42.0 → 0.45.0 and
  `Fuaran.Program.Runtime` 0.13.0 → 0.17.0. The tier now declares FSharp.Core
  10.1.300, which an SDK of the 10.0.3xx band or later supplies implicitly (CI's
  `10.0.x` does; a 10.0.2xx SDK reports NU1605 and the Fable cracker stops on
  it). Every Fable-compiled project therefore pins FSharp.Core directly at
  `FSharpCoreVersion` (10.1.300), so the restore no longer depends on the SDK
  band. The `@fuaran-ui/*` v0.33.1 set did not move: no newer npm release carries
  anything the raise or the page needs.
- **v0.109.0** (2026-11-27, Phase 2868) — a one-release step over v0.108.0,
  taken for its Phase 2867 (a declared `style.direction` keeps the node's
  alignment). That change is to the reference stylesheet only and the release
  adds no public surface, so no source moved: both Fable outputs compiled
  unchanged. The floors did not move either — the 0.109.0 nuspecs declare
  `Fuaran.Core.*` 0.45.0, `Fuaran.Program.Runtime` 0.17.0 and
  `Fuaran.Compute.*` 0.47.0, as 0.108.0 did. **The raise does not change what
  the bidi page shows, and that is structural, not a defect of the raise:** no
  page here loads the F# renderer's stylesheet. Every entry imports
  `@fuaran-ui/renderer/css` (the `importSideEffects` in `app/App.fs`,
  `app/showcase/App.fs` and `app/showcase/Receiver.fs`), the npm package's
  copy, and at the raise the newest one npm served (0.29.1) predated the fix:
  the row that declares `ltr` still aligned to the left edge of its
  right-to-left card. A stylesheet fix therefore reaches these pages through
  the npm `@fuaran-ui/renderer` range in `package.json`, never through
  `FuaranUIVersion`. So the same phase moved the npm family to the
  `@fuaran-ui/*` v0.33.6 set, the first to carry the fix: `renderer` 0.30.0,
  and with it every range its peers require to resolve one family — `ops`
  0.34.0, `schema` 0.29.0, `charts` 0.16.0, `ui` 0.29.0, `op-stream` 0.12.3
  and `ai-tools` 0.14.4. On it the declared row's label and `0417/2026-B` end
  at the same right edge as Amount and Due. The family raise closed two
  declared lags as their locks said it would: `ops` 0.34.0 decodes `Text` (the
  structural-edit sweep's `TS_DECODER_LAG` is empty again), and `ui` 0.29.0
  models `action.choose` / `action.require`, so `app/Projection.fs` emits both
  and their TypeScript-arm quarantine entries are gone; `fuaran.text` stays
  quarantined there, since `ui` 0.29.0 still exports no `text`.
- **v0.109.1** (2026-11-28, Phase 2759) — a patch step over v0.109.0, taken
  for Phase 2874: `Fuaran.UI.Fragments`, the certified fragment library, now
  ships its F# sources under `fable/`, so a Fable consumer can compile it. The
  showcase's Scenario Desk page is built from it and pins it at
  `FuaranUIVersion` (it is a member of the same release). The rest of the tier
  delta is the renderer's handler strip reading attribute names rather than
  values (`Sanitize.fs`, no public surface) and the reference stylesheet, which
  no page here loads (see v0.109.0). No source outside the new page moved, and
  the 0.109.1 nuspecs declare the same floors as 0.109.0.
- **v0.110.0** (2026-11-29, Phase 2903) — a minor step over v0.109.1, and the
  first raise since Phase 2079 that is a source migration and not a pin change.
  It is taken for Phase 2750 (a declared grid edit is committed as the
  grid-edit op), which the undo-grid and drag-the-curve pages need. The release
  is in the breaking class because of Phase 2514: the client renderer leaves
  Feliz, and every public signature that named Feliz's `ReactElement` now names
  the renderer's own opaque `RenderedElement`. The converter moved to a new
  package, `Fuaran.UI.Renderer.Feliz`, and `Rendered.toReact` is identity at
  runtime. With the pin alone raised, the playground and showcase compile failed
  at 68 sites and the parity host at 3. All three projects now reference
  `Fuaran.UI.Renderer.Feliz` at `FuaranUIVersion`, and each site pipes the
  renderer's result through `Rendered.toReact` where it becomes a Feliz child or
  a page's `ReactElement` return. That conversion is the page-frame seam (for
  example `Exhibit.renderStatic`), never page logic. Two smaller moves rode the
  same release. Phase 2880 gave `Node` a `KeptMembers` field, so the two
  hand-written record literals (the Relay and Rosetta metric nodes) set it to
  `KeptMembers.empty`, which is what every tier constructor writes. Phase 2750
  moved the `GridEdit` codec from `Fuaran.UI.ServerDriven` to
  `Fuaran.UI.Renderer`, so the undo-grid probe opens that namespace. The runtime
  wrappers (the typed question's, the playground's panel runtime and the
  console's) forward `TryRenderCustom` without a type annotation, so they took
  the new element type by inference and needed nothing. Phase 2887's
  registration form is a member on the registry, not on `IFuaranRuntime`, and
  no project here registers a Custom renderer. No wire byte, class or element
  the renderer emits moves (the release notes for Phase 2514 say so), and the
  0.110.0 nuspecs declare `Fuaran.Core.*` 0.46.0, `Fuaran.Program.Runtime` 0.17.0
  and `Fuaran.Compute.*` 0.47.0, the floors already pinned.
- **v0.111.0** (2026-11-30, Phase 2761) — a minor step over v0.110.0, taken for
  Phase 2755's `Curve` form field, whose knot list the drag-the-curve page feeds
  to a pipeline as a named parameter. The release is in the breaking class
  through Phase 2858 (slot arguments validated in one id space), Phase 2900
  (`Render.gridCellCommit` takes the displayed rows with their source index) and
  the new `FormFieldKind` case, but here it cost one call site: the undo-grid
  probe passes its unsorted, unpaged rows as `List.indexed rows`. Nothing here
  builds a slot argument, and no project matches `FormFieldKind` exhaustively.
  The source projector's F# arm learned the `Curve` case, its `RangePair` scales
  and the `CurveMethod` tokens, so the four Curve corpus fixtures round-trip
  there; the TypeScript arm quarantines them until an `@fuaran-ui/ui` release
  models the case, and the Python host's manifest already names it unmodelled.
  The v0.111.0 prompt pack teaches a repair op (Phase 1886) whose target appears
  only in the finding it repairs, so the closed-loop suite applies such an op
  against the corpus node it targets. The 0.111.0 nuspecs declare `Fuaran.Core.*`
  0.46.0 and `Fuaran.Program.Runtime` 0.17.0, the floors already pinned, and
  `Fuaran.Compute.*` 0.50.1. The geometric algebra pin (`FuaranComputeVersion`)
  moved with it from 0.47.0: the tier's DataFrame reaches the same Elementary
  and Solvers chain, so at 0.47.0 the restore resolved that chain at 0.50.1 and
  compiled the 0.47.0 algebra against it. Its sources and its law file are
  byte-identical between the two releases, and the geometry suite is green on
  the raise.
- **v0.112.0** (2026-12-01, Phase 2918) — a minor step over v0.111.0, taken for
  the transfer landing control: it reads "Drop here to add to the end" and is
  shown only while a row that list can take is being dragged or has been lifted
  by keyboard (an empty list always shows it). The roster page's how-to note
  names the new label and no longer explains what the control is for. The
  release is in the breaking class through Phase 2916
  (`RenderParity.customStrictRefusalText` gains a parameter), which no project
  here calls. The 0.112.0 packages declare the same `Fuaran.Core.*` 0.46.0,
  `Fuaran.Program.Runtime` 0.17.0 and `Fuaran.Compute.*` 0.50.1 as 0.111.0, so
  no floor moved.
- **v0.114.0** (2026-12-10, Phase 3092) — three slots over v0.112.0 (0.113.0,
  0.113.1 and 0.114.0), taken for the stylesheet floors: `Theme.toCss` holds
  every theme token to the raw-style floor (Phase 3029) and the theme-manifest
  bridge refuses unsafe values (Phase 3091). The showcase gains
  `Fuaran.UI.ThemeManifest`, compiled from its `fable/` sources. Two breaking
  entries reached this repo, both through the source projector: `DrawingSpec`
  gains `Handles` and `Manipulation` (Phases 3076, 3077), so its F# record table
  learns them and the three new records, and the TypeScript arm wraps a handle's
  bare `label` as a `TextSource`. The `@fuaran-ui/*` set moved with it (renderer
  0.31.0 and the peers it names), which models the Curve form field and the grid
  edit record, so the TypeScript arm learns Curve and those quarantine entries
  clear. The pinned Python host (fuaran-ui 0.12.0) has neither new Drawing
  field, so the five fixtures the tier brought into scope are declared Python
  residuals in the quarantine. The other breaking entries (Phase 2961's required decode members, the
  WebSocket reconnect of Phase 2819, the page projections of Phase 3014 and the
  bridge's `CoverageReport.Refused`) touch no project here. The 0.114.0 packages
  declare the same `Fuaran.Core.*` 0.46.0, `Fuaran.Program.Runtime` 0.17.0 and
  `Fuaran.Compute.*` 0.50.1, so no floor moved.
- **v0.115.1** (2026-12-13, Phase 3157) — a minor step over v0.114.0 (0.115.0
  skipped after Fable JSDoc `*/` escaping fix in `Fuaran.UI.ThemeManifest`),
  taken for `Fuaran.UI.ColourDesigner` (Phases 3154–3156), which powers the
  showcase's interactive `/colour-designer` Studio route. The `Fuaran.UI.Program`
  0.115.1 adapter declares `Fuaran.Program.Runtime` 0.20.0 (Phase 3115), so
  `FuaranProgramVersion` moves from `0.17.0` to `0.20.0` alongside it; the
  0.115.1 nuspecs keep `Fuaran.Core.*` at `0.46.0` and `Fuaran.Compute.*` at
  `0.50.1`.
- **v0.118.0** (2026-12-14, Phase 3183) — crosses Phases 3158–3162, 3175–3176,
  and 3179–3180: unifies retired per-spec visual fields (`HeadingVariant`,
  `ButtonVariant`, `BadgeVariant`, `MetricSpec.Tone`/`Weight`/`Emphasis`,
  `CalloutSpec.Tone`, etc.) onto `Node.Style`, retires `BoxRole.Card`/
  `Dashboard`/`Separator` in favour of landmark `BoxRole`s, widens `Theme` to
  the 191 `:root` CSS-variable contract, adds `Fuaran.UI.MVU` (`0.118.0`) with
  `Children.placeLinked` scoped child mounting, and pairs with
  `Fuaran.MVU` / `Fuaran.MVU.React` / `Fuaran.MVU.Browser` (`0.4.0`, bound by
  `FuaranMvuVersion`). The `0.118.0` nuspecs floor `Fuaran.Core.*` at
  `0.47.1`, while `Fuaran.Program.Runtime` (`0.20.0`) and `Fuaran.Compute.*`
  (`0.50.1`) hold steady.
- **v0.119.0** (2026-12-15, Phase 3186) — taken for two fixes the showcase
  needs: an inline-document `Embed` renders under a Trusted Types CSP (so the
  sealed frames on Degradation, Every Screen, Send and Relay mount), and chart
  end labels and edge-crossing 3D labels are placed where a reader looks
  (`fuaran#3194`, `fuaran#3195`; the text metrics move from
  `Fuaran.UI.Charts.TextMetrics` to `Fuaran.UI.TextMetrics`, which nothing here
  called). The `0.119.0` nuspecs keep `Fuaran.Core.*` at `0.47.1` and
  `Fuaran.Program.Runtime` at `0.20.0`, and raise `Fuaran.Compute.*` to
  `0.52.0`, whose `Agg` gains `Weight: string option`: every aggregate built
  here names no weight and says so with `Weight = None`.
- **v0.120.0** (2026-12-16, Phase 3208) — taken so the playground can take
  `Fuaran.MVU` 0.5.1, whose run helper (`Run`) the agent run and the showcase's
  pandas cell now run through: 0.5.1 is built on `Fuaran.Core` 0.48.0, and
  0.120.0 is the first tier release built on that Core (with `Fuaran.Compute`
  0.53.0). Core 0.48.0 adds the 64-bit integer to the column model, so three
  exhaustive matches over `Cell` gain the `Int64` case: the two showcase cell
  printers (`LivingSheet.fs`, `UndoGrid.fs`) print its digits, and the fable
  host's query-portal bridge carries it across as its canonical digit text in
  both directions, as it carries a decimal. The tier's own change (an embedded
  `int64` in a document is refused by name; a host's in-memory `int64` renders
  as an exact decimal) reaches nothing here.
- **v0.121.0** (2026-12-17, Phase 3207) — taken with the `@fuaran-ui/*` v0.36.0
  set (`renderer` 0.32.0, `charts` 0.17.1; the renderer now names `charts`
  ^0.17.1 as its peer), which carry two corrections to the reference
  stylesheet's defaults: a declared appearance is painted once, on the element,
  and an undeclared section draws no frame (Phase 3205); and below 768 px a
  grid that declares its tracks or has one column, and below 640 px a row that
  wraps, keep the layout the author declared (Phase 3206). The sites carried
  rules to undo the old defaults; this raise lets them go. The `0.121.0`
  nuspecs keep `Fuaran.Core.*` at `0.48.0` and `Fuaran.Program.Runtime` at
  `0.20.0`, and declare `Fuaran.Compute.*` at `0.54.0` with the mathematics at
  `0.55.0`, which is what the showcase already pinned.
- **v0.125.0** (2026-12-23, Phase 3131) — crosses `0.123.0`, `0.124.0` and
  `0.125.0` together with the `@fuaran-ui/*` v0.38.0 npm family (`renderer`
  0.33.1, `charts` 0.18.1, `ops` 0.35.3, `schema` 0.32.0, `ui` 0.30.3,
  `op-stream` 0.12.6, `ai-tools` 0.14.7) and `fuaran-ui` 0.15.1 on PyPI. Taken
  for the charting wave (Phases 2768, 2843, 3124–3131, 3232, 3255): seven new
  `ChartKind`s (`Donut`, `Histogram`, `BoxPlot`, `RangeBar`, `Treemap`,
  `Sankey`, `Choropleth`), `ChartSpec.Series` composed multi-series / dual-axis /
  normalized stacks / forecast roles, `ChartXScale.Instant` and `ChartYScale`
  (`IncludeZero`, `FitData`, `Log10`, `SymLog`, `Temporal`, `Instant`),
  `ChartLegendPosition.EndsWithSeries`, `ChartSpec.Handles` direct manipulation,
  `ViewportStateKey` / `BrushStateKey` / `ShowNavigator`, `TransformParam.Field`,
  `Transform.Lttb` / `EnvelopeBin`, `<canvas>` high-density mark rendering, the
  declarative `Select` `Action.SetState` resolution in Run mode, and the new
  Fable-source-packed `Fuaran.UI.Charts3D` package. Every full-literal
  `TransformParam` construction gains `Field = None`, `app/Projection.fs` learns
  the widened chart, drawing-scale and transform-parameter contracts across all
  three conformance arms, and the `0.125.0` nuspecs raise `FuaranComputeVersion`
  `0.54.0 → 0.55.0` and `FuaranComputeMathVersion` `0.55.0 → 0.57.0` while
  holding `Fuaran.Core.*` at `0.48.0` and `Fuaran.Program.Runtime` at `0.20.0`.

## The package pins — the same release, by package

Everything above is about the `ref:` in the workflows. Every F# project consumes
the tier as published nuget.org packages, at `FuaranUIVersion` — the playground
and the parity host since Phase 2079 or before, the showcase since Phase 2140.
Until Phase 2079 the package family was a SEPARATE slot on its own rhythm (the
two were unequal from the ref's v0.80.0 against a 0.79.0 package family, and
raised separately again on 2026-09-22), and `Projection.fs` was compiled against
two tier versions as a result. They are now one number, held equal by the
restore-graph suite, so a raise is one act with both costs: the source migration
(above) and the package checklist below.

**What a package raise touches**, all in one commit:

1. `FuaranUIVersion` in `Directory.Build.props`, and the four workflow `ref:`s;
2. **`FuaranCoreVersion` beside it** — read the new tier's nuspec from the
   registry and make this AT LEAST its declared Core version (a floor; see
   "Why Core is a floor" below). These are DIRECT pins on
   packages the tier also depends on, so a number left behind does not hold
   Core back, it downgrades the tier's own dependency and emits NU1605, and one
   NU160x line on msbuild's stdout kills the Fable project cracker outright
   (an unpublished pin is NU1603, a warning followed by a silent substitution of
   the nearest higher version, with the same effect on the cracker);
3. **`FuaranProgramVersion`** when the new `Fuaran.UI.Program` adapter declares a
   higher floor on `Fuaran.Program.Runtime` (below it is NU1605);
4. `app/output/fable_modules/<PackageId>.<Version>/` paths, which carry the
   version — `test/tierOutput.ts` (the one place the suite names them) and
   `scripts/fable-app.mjs`;
5. any declared tier lag the raise closes — see the canonical-form assertion in
   `test/permalinkGallery.test.ts`, whose normalisation is deleted rather than
   kept once the tier emits the canonical spelling;
6. the registry-evidence block in `test/restoreGraphPublic.test.ts`.
7. **`FuaranMvuVersion`**, whenever point 2 moves the Core floor: `Fuaran.MVU`
   names `Fuaran.Core` in its own nuspecs, so the MVU release pinned here must
   be one built on the same Core, or the graph holds a Core it was not built
   against (read its nuspec as for point 2). And after any raise that moves a
   union the sources match over, compile once with `--noCache` before trusting
   a green: a cached crack can skip the compile and print success over an
   incomplete match (FS0025) that a fresh one reports.

### History — the package family

- **0.79.0 → 0.85.0** (2026-09-22) — the release whose `SchemaGen` emits Phase
  1821's canonical dataframe spellings (`project.columns`, `TransformSortKey.column`;
  the old `cols` / `col` remain decode aliases). It took the F# arm of the
  projection-conformance gate from five failing transform fixtures to none, and
  closed the one-member normalisation `test/permalinkGallery.test.ts` had been
  carrying to keep its byte comparison honest about the lag. It also moved
  `Fuaran.Core.*` 0.21.0 → 0.28.0 per point 2 above. The `ref:` did **not**
  move with it: no showcase contract needed it, and a five-release source jump
  carries its own migration budget that this raise had no reason to spend.
- **0.85.0 → 0.86.0** (Phase 1915) — the floor the bounded program loop's UI
  adapter (`Fuaran.Program.UI` 0.6.0) declared on every member of the family,
  so a pin below it would have been NU1605 rather than a choice. The tier
  change a playground tree can observe: a state binding with NO declared
  default, at a slot nothing has written, resolves as UNRESOLVED where it
  resolved to the empty value — a tree that wants the empty value declares it
  as the binding's default. `Fuaran.Core.*` moved 0.28.0 → 0.32.0 with it.
- **0.86.0 → 0.91.0** (Phase 2016) — the release that first ships the loop's UI
  adapter INSIDE this family, as `Fuaran.UI.Program` (it was
  `Fuaran.Program.UI`, released with the loop's core up to 0.7.1), so the
  adapter moves with the family rather than with the loop; the core
  (`Fuaran.Program.Runtime`) stays on its own producer's line at 0.7.1, the
  adapter's floor. From 0.90.0 the dataframe pipeline types (`Transform`,
  `ColExpr`, `Slot` and the enums beside them) live in the `Fuaran.Compute`
  namespace; from 0.91.0 the expression bound counts a rounding scale as a
  node. `Fuaran.Core.*` moved 0.32.0 → 0.34.0.
- **0.91.0 → 0.93.0** (Phase 2215) — the same release, by package. The F#
  schema table in `app/Projection.fs` follows the reshape: every `FormFieldKind`
  value slot is described as a `Binding<JVal>` whose `Static` encodes bare
  (`BS<j>`), and Checkbox/Toggle's handler row is `onChange`. The `RangePair` and
  `DateTimeRangePair` rows went with it, since only the old typed `Range` and
  `DateTimeRange` value slots read them. `Fuaran.UI.Program` 0.93.0 floors
  `Fuaran.Program.Runtime` at 0.9.0, so `FuaranProgramVersion` moved 0.7.1 →
  0.9.0 (point 3); `Fuaran.Core.*` stays at 0.36.0.
- **0.93.0 → 0.94.0** (Phase 2243) — the same release, by package. The
  playground's three severity sites (`A11yWalk`, `PropertyEditor`, `Session`)
  read `Fuaran.Core.Severity`. `A11yWalk`'s own two-case copy of the severity
  is now an abbreviation of it, so its `info` tag exists for a severity no
  Fuaran check raises today. `Fuaran.Core.*` stays at 0.36.0 and
  `Fuaran.Program.Runtime` at 0.9.0.
- **0.94.0 → 0.96.0** (Phase 2306) — the same release, by package. The
  playground's two chain-seed hashes (`Session.baseHash`, a panel's `BaseHash`)
  call `Fuaran.Core.Hash.sha256Hex` (Phase 2309; the value is byte-identical).
  The refine pane reads Core's diff vocabulary (Phase 2304): `TreeDiff.Changes`
  is `Fuaran.Core.Diff.Change<NodeId> list`, a same-parent reposition is one
  `Reordered` entry on the PARENT, and a Heading or Markdown text change is a
  `Changed` entry whose two texts the pane reads off the trees, so the readout
  still shows the character delta. The structural editor takes Core's `Anchor`
  and a same-parent move is a bare reorder (Phase 2306). `Fuaran.Core.*` stays
  at 0.36.0 and `Fuaran.Program.Runtime` at 0.9.0.
- **0.96.0 → 0.97.0** (Phase 2227) — the same release, by package, and the
  first on Core's typed column: `Fuaran.Core.*` moved 0.36.0 → 0.38.1 and
  `Fuaran.Program.Runtime` 0.9.0 → 0.10.0 (points 2 and 3). The Pattern Bank's
  signature entries carry Core's `HoleKind` as their `Kind` (Core Phase 409);
  its compute sample and the gallery's sales explorer build their columns with
  the typed builders. The playground's F# view (`app/Projection.fs`) spells an
  embedded column the same way — a typed builder over the wire's `values` and
  `validity`, or `Column.ofCells` for a date or timestamp column, whose wire
  text the bridge reads — and a timestamp type with its unit. The parity host's
  query bridge builds its refined table through `Column.ofCells` from a schema
  read at run time, and reads it back with `Column.cell`. Three readers follow
  the wire's two new rules: `getKindSchema` carries a spec's `if` / `then` /
  `else` as `conditional` (a single-select's `value`), the structural editor's
  default synthesis reads it, and the property editor shows a member absent at
  its declared default as that default, found by asking the decoder and encoder
  which candidate the canonical form omits.
- **0.97.0 → 0.99.1** (Phase 2399) — the same release, by package. `Fuaran.Core.*`
  moved 0.38.1 → 0.40.2 and `Fuaran.Program.Runtime` 0.10.0 → 0.13.0 (points 2
  and 3); the restore also brings `Fuaran.UI.Renderer.Core`, `Fuaran.UI.Charts`
  and `Fuaran.UI.Telemetry.Abstractions` in transitively. The F# view
  (`app/Projection.fs`) was taught `MetricSpec.Comparisons`, the figure members
  of `CellFormat` and `Format.Currency`'s fraction digits, which turned the F#
  conformance arm green against the corpus at main.
- **0.99.1 → 0.104.0 → 0.108.0** (Phases 2647 and 2756) — the same releases, by
  package. At 0.104.0 `Fuaran.Core.*` moved 0.40.2 → 0.42.0 with
  `Fuaran.Program.Runtime` held at 0.13.0; at 0.108.0, read from the 0.108.0
  nuspecs on the registry, `Fuaran.Core.*` moved 0.42.0 → 0.45.0 (point 2) and
  `Fuaran.Program.Runtime` 0.13.0 → 0.17.0, the floor `Fuaran.UI.Program` 0.108.0
  declares (point 3). The tier's own `Fuaran.Compute.*` dependency is 0.47.0,
  the version `FuaranComputeVersion` already pinned for the geometry page, so
  that property did not move. No `fable_modules` path but the version moved
  (point 4), no declared tier lag closed (point 5), and the registry-evidence
  block was re-checked against the flat-container index (point 6).
- **0.108.0 → 0.109.0** (Phase 2868) — the same release, by package. Read from
  the 0.109.0 nuspecs on the registry, every floor is unchanged (Core 0.45.0,
  Program 0.17.0, Compute 0.47.0), so only `FuaranUIVersion` moved (point 1);
  the four `fable_modules` paths moved with the version (point 4), no declared
  tier lag closed (point 5), and the registry-evidence block was re-checked
  against the flat-container index (point 6).
- **0.109.0 → 0.109.1** (Phase 2759) — the same release, by package, and the
  first to admit a new family member: `Fuaran.UI.Fragments`, which carries its
  `fable/` sources from this release (Phase 2874). It joins the showcase's
  references at `FuaranUIVersion` and the restore-graph lock's id set. Read
  from the 0.109.1 nuspecs on the registry, every floor is unchanged (Core
  0.45.0, Program 0.17.0, Compute 0.47.0), so only `FuaranUIVersion` moved
  (point 1); the `fable_modules` paths moved with the version (point 4), no
  declared tier lag closed (point 5), and the registry-evidence block was
  re-checked against the flat-container index (point 6).
- **0.109.1 → 0.110.0** (Phase 2903) — the same release, by package, and the
  second to admit a new family member: `Fuaran.UI.Renderer.Feliz`, new at this
  release (Phase 2514), which carries its `fable/` sources. It joins all three
  Fable projects at `FuaranUIVersion` and the restore-graph lock's id set, and
  its nuspec declares Feliz 3.3.3, the version `FelizVersion` already pins.
  Read from the 0.110.0 nuspecs on the registry, the Core floor is the 0.46.0
  already pinned, and Program 0.17.0 and Compute 0.47.0 are unchanged, so only
  `FuaranUIVersion` moved (point 1). The `fable_modules` paths moved with the
  version (point 4), no declared tier lag closed (point 5), and the
  registry-evidence block was re-checked against the flat-container index
  (point 6).
- **0.110.0 → 0.111.0** (Phase 2761) — the same release, by package, and no new
  family member. Read from the 0.111.0 nuspecs on the registry, the Core floor
  is the 0.46.0 already pinned and Program 0.17.0 is unchanged; the tier's
  Compute dependency moved to 0.50.1, and `FuaranComputeVersion` moved with it
  (the history entry above has why). So `FuaranUIVersion` and
  `FuaranComputeVersion` moved (point 1). The `fable_modules` paths moved with
  the version (point 4), no declared tier lag closed (point 5), and the
  registry-evidence block was re-checked against the flat-container index
  (point 6).
- **0.111.0 → 0.112.0** (Phase 2918) — the same release, by package, and no new
  family member. Only `FuaranUIVersion` moved (point 1): the Core floor, Program
  0.17.0 and Compute 0.50.1 are what the 0.112.0 nuspecs declare. The
  `fable_modules` paths moved with the version (point 4), no declared tier lag
  closed (point 5), and the registry-evidence block was re-checked against the
  flat-container index (point 6).
- **0.112.0 → 0.114.0** (Phase 3092) — the same release, by package, plus one
  new pin: `Fuaran.UI.ThemeManifest` in the showcase, added to the restore
  lock's exact-id set after the flat-container index served it with its `fable/`
  sources. Only `FuaranUIVersion` moved (point 1): the Core floor, Program
  0.17.0 and Compute 0.50.1 are what the 0.114.0 nuspecs declare. The
  `fable_modules` paths moved with the version (point 4), no declared tier lag
  closed (point 5), and the registry-evidence block was re-checked (point 6).
  The optional `Fuaran.UI.Drawing3D`, new at 0.114.0, is not taken.
- **0.114.0 → 0.115.1** (Phase 3157) — the same release, by package (skipping
  0.115.0 because `ThemeBridge.fs` XML doc comments carried literal `*/`), plus
  one new pin: `Fuaran.UI.ColourDesigner` in the showcase, added to the restore
  lock's exact-id set after the flat-container index served it with its `fable/`
  sources. `FuaranUIVersion` moves to `0.115.1` (point 1), and
  `FuaranProgramVersion` moves `0.17.0 → 0.20.0` because `Fuaran.UI.Program`
  0.115.1 floors `Fuaran.Program.Runtime` at `0.20.0` (point 3). Core (`0.46.0`)
  and Compute (`0.50.1`) stay unchanged. The `fable_modules` paths moved with
  the version (point 4), no declared tier lag closed (point 5), and the
  registry-evidence block was re-checked (point 6).
- **0.115.1 → 0.118.0** (Phase 3183) — moves `FuaranUIVersion` to `0.118.0`
  and raises the `FuaranCoreVersion` floor to `0.47.1` to match the `0.118.0`
  nuspecs (point 2). Adds `Fuaran.UI.MVU` (`FuaranUIVersion`) and the new
  `FuaranMvuVersion` family (`0.4.0`: `Fuaran.MVU`, `Fuaran.MVU.React`,
  `Fuaran.MVU.Browser`) in `app/showcase/Showcase.fsproj`. `FuaranProgramVersion`
  (`0.20.0`) and `FuaranComputeVersion` (`0.50.1`) stay unchanged. The four
  playground workflow `ref:`s, `scripts/fable-app.mjs`, `test/tierOutput.ts`,
  and the registry-evidence block in `test/restoreGraphPublic.test.ts` move in
  lockstep.
- **0.118.0 → 0.119.0** (Phase 3186) — moves `FuaranUIVersion` to `0.119.0`
  and `FuaranComputeVersion` to `0.52.0`, the compute version the `0.119.0`
  nuspecs declare (point 2); the `FuaranCoreVersion` floor (`0.47.1`) and
  `FuaranProgramVersion` (`0.20.0`) are what those nuspecs declare, so neither
  moves. The four playground workflow `ref:`s, `scripts/fable-app.mjs`,
  `test/tierOutput.ts` and the registry-evidence block move in lockstep, and
  `test/permalinkGallery.test.ts` needed nothing (point 5). Every `Agg` record
  literal gains `Weight = None`. A compile straight after the raise can read the
  playground's cached project options and report the OLD compute types; restore
  `app/FuaranLive.fsproj`, or compile once with `--noCache`, before reading its
  errors.
- **0.119.0 → 0.120.0** (Phase 3208) — moves `FuaranUIVersion` to `0.120.0`,
  the `FuaranCoreVersion` floor to `0.48.0` and `FuaranComputeVersion` to
  `0.53.0`, the Core and Compute versions the `0.120.0` nuspecs declare (point
  2), and `FuaranMvuVersion` to `0.5.1`, whose nuspecs floor Core at the same
  `0.48.0` (point 7); `FuaranProgramVersion` (`0.20.0`) is what
  `Fuaran.UI.Program` 0.120.0 declares, so it stays. The four playground
  workflow `ref:`s, `scripts/fable-app.mjs`, `test/tierOutput.ts` and the
  registry-evidence block move in lockstep; `test/permalinkGallery.test.ts`
  needed nothing (point 5). The `Int64` cell reaches three matches (see the
  `v0.120.0` entry above). The first compile after the raise again read the
  cached project options and skipped, reporting only the missing `0.120.0`
  paths; a `--noCache` compile reported the two showcase matches, which is why
  point 7 now says so.
- **0.120.0 → 0.121.0** (Phase 3207) — moves `FuaranUIVersion` to `0.121.0`
  and nothing else on the F# side: the Core, Program and Compute floors the
  `0.121.0` nuspecs declare are the ones already pinned. On the npm side
  `@fuaran-ui/renderer` moves `^0.31.4` → `^0.32.0` and `@fuaran-ui/charts`
  `^0.17.0` → `^0.17.1` (the renderer's peer), through `pnpm install`. The four
  playground workflow `ref:`s, `scripts/fable-app.mjs`, `test/tierOutput.ts`
  and the registry-evidence block move in lockstep. No source change: the first
  compile after the raise again skipped on cached options, and a `--noCache`
  compile of both projects was clean.
- **0.122.0 → 0.125.0** (Phase 3131) — moves `FuaranUIVersion` to `0.125.0`,
  `FuaranComputeVersion` `0.54.0 → 0.55.0`, and `FuaranComputeMathVersion`
  `0.55.0 → 0.57.0` to match the `0.125.0` nuspecs (`FuaranCoreVersion` `0.48.0`,
  `FuaranProgramVersion` `0.20.0`, `FuaranMvuVersion` `0.5.1` and
  `FuaranComputeGeometricAlgebraVersion` `0.55.0` hold). Adds `Fuaran.UI.Charts3D`
  (`FuaranUIVersion`) to `app/showcase/Showcase.fsproj` and `ALLOWED_PACKAGE_IDS`.
  Moves `@fuaran-ui/*` to v0.38.0 (`renderer` `^0.33.1`, `charts` `^0.18.1`,
  `ops` `^0.35.3`, `schema` `^0.32.0`, `ui` `^0.30.3`, `op-stream` `^0.12.6`,
  `ai-tools` `^0.14.7`) and the CI Python conformance pin to `fuaran-ui==0.15.1`.
  The four playground workflow `ref:`s, `scripts/fable-app.mjs`,
  `test/tierOutput.ts`, `test/byokWire.test.ts` and the registry-evidence block
  move in lockstep.
- **The ceiling that twice held the family back is gone.** Before the loop's
  0.6.0 split, the tier widened a member of `Action` and the loop — a separate
  producer — still constructed the narrower form in its own Fable-packed
  sources, a compile error this repo could not spell around: first over
  `Action.WriteToClipboard` (held at 0.46.0 for a cycle, lifted at the loop's
  0.2.0), then over `Action.Navigate` (widened at 0.78.0, lifted at the loop's
  0.4.0). Since the adapter is a family member, built and released with it,
  that ceiling cannot arise between them.
- **`Fuaran.UI.AiWire` joins the family number** (Phase 2079). It was adopted as
  a package by Phase 1698, replacing four vendored files, and was pinned on its
  own number — 0.81.0 in the showcase and 0.85.0 in the playground — on the
  reading that it moves on its own line. It does not: the language tier releases
  it with every other member, at one version, and its source is byte-identical
  from v0.81.0 to v0.91.0, so unifying it at 0.91.0 changed no compiled code.
  The modules the playground does not use stay absent from the package for the
  reasons Phase 1676 recorded: the transport already classifies a rate limit
  itself, retrying automatically spends the READER'S OWN key, and an unused SSE
  parser is prompt-security surface nothing runs.
- **Why the playground pins `Fuaran.Core.*` at all.** Phase 379 linked
  `Fuaran.UI.Ops/Apply.fs` into the project, and the linked file needed the Core
  skeleton packages its own project carries. The link went when the project
  moved to packages; the direct Core pins stayed because the app's own sources
  open `Fuaran.Core` (the Pattern Bank's signature search and the op-stream
  chain among them) — and being direct, they must match the tier's declared
  Core version (point 2).

### Why Core is a floor, and is not derived (Phase 2184)

`FuaranCoreVersion` is carried as its own property, not computed from the tier
checkout, and it is a floor rather than an equality. Evidence: the six workflows
all check the tier out at `v0.91.0`, whose `Directory.Packages.props` declares
Core 0.34.0, and the packaged tier is the same release; yet the pin has stood at
0.35.2 and CI stayed green, because a direct pin ABOVE what a tier declares only
raises it. The pin must never be below any tier the repository compiles, and the
repository compiles two: CI builds the showcase against the sibling at the `ref:`,
while a local `pnpm run fable:app` builds it against whatever the sibling
checkout holds (the language tier's main, Core 0.36.0), where a lower pin is
NU1605. So it tracks the highest, and 0.36.0 (published) was verified green
against both the main sources and a `v0.91.0` source archive.

Deriving it from the sibling's sources was rejected: the playground and the
parity host restore published packages with no checkout beside them, so a derived
value would give them a different answer from the showcase, and in CI it would
read the `ref:` tier's number, which is the lower bound rather than the one a
local build needs. Making the workflows pass it in is a workflow change, which
is an operator act, and would buy nothing the floor does not already guarantee.

Since Phase 2140 the second tier above is gone: the showcase compiles the
packaged release like everything else, so a local build and CI compile one tier,
and the floor is measured against that release's declared Core version alone
(read from its nuspec, point 2). The floor rule itself is unchanged.
