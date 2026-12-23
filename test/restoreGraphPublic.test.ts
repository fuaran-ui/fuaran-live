// =============================================================================
//  NuGet restore-graph lock — every id this repo pins must be publicly
//  obtainable (Phase 1753).
//
//  WHY THIS FILE EXISTS. This repo is OSS-public and its whole posture is
//  "restores anonymously, exactly as a public consumer would" — which is why
//  `nuget.config` declares the public registry FIRST, against the usual
//  local-feed-first convention, and says so beside the order. That posture has
//  one failure mode and it is silent: a pin whose package is not published.
//  Everything keeps building here, because a maintainer's machine has a local
//  feed that serves it; the repo is unbuildable for everyone else, and the
//  first person to discover it is a stranger who cannot fix it.
//
//  WHY AN EXACT ID SET RATHER THAN A PREFIX PATTERN. Publication is a property
//  of the REGISTRY, never of the name: `Fuaran.UI.Something` being pinned here
//  is not evidence that anyone outside this machine can restore it. A prefix
//  allowlist would wave through every future id sharing a prefix, published or
//  not, which is precisely the check nobody would then be performing. An exact
//  set cannot do that — a new id reddens this suite until someone adds it
//  deliberately, and the act of adding it is where the registry gets checked.
//
//  Phase 1753 is the worked example that prompted the lock. It was dispatched
//  to make this repo adopt an agent-loop core "from a published package", and
//  no such package exists — the check found nothing on the registry under any
//  of the plausible ids. A session implementing that instruction faithfully
//  would have pinned a name that merely looked right, and nothing in this repo
//  would have objected. See the `## Dependencies` section of `CLAUDE.md`.
//
//  REGISTRY EVIDENCE (re-checked 2026-12-23, Phase 3131, against the public flat-container
//  index; recorded here rather than fetched by the test, which stays offline
//  and deterministic). Every id+version below was served:
//    Fuaran.UI 0.125.0 · Fuaran.UI.Renderer 0.125.0 · Fuaran.UI.Ops 0.125.0
//    Fuaran.UI.Renderer.Feliz 0.125.0 · Fuaran.UI.MVU 0.125.0
//    Fuaran.UI.OpStream.Abstractions 0.125.0 · Fuaran.UI.OpStream.Replay 0.125.0
//    Fuaran.UI.ServerDriven 0.125.0 · Fuaran.UI.Program 0.125.0
//    Fuaran.UI.AiWire 0.125.0 (one version with the family since Phase 2079)
//    Fuaran.UI.StyleObserver.Abstractions · Fuaran.UI.LayoutObserver.Abstractions
//    · Fuaran.UI.OpStream.Dag.Merge 0.125.0 (each still carries its fable/
//    sources: the showcase's Fable compile reads them from the restore)
//    Fuaran.UI.Fragments 0.125.0 · Fuaran.UI.ThemeManifest 0.125.0
//    Fuaran.UI.Drawing3D 0.125.0 · Fuaran.UI.Charts3D 0.125.0 · Fuaran.UI.ColourDesigner 0.125.0
//    Fuaran.MVU 0.5.1 · Fuaran.MVU.React 0.5.1 · Fuaran.MVU.Browser 0.5.1
//    Fuaran.Core.Tree/Ops/Function/OpStream/Wire 0.48.0 (floor declared by 0.125.0)
//    Fuaran.Program.Runtime 0.20.0 (floor declared by Fuaran.UI.Program 0.125.0)
//    Fuaran.Compute.DataFrame/PipelineTree 0.55.0 (declared by 0.125.0, which
//    takes the mathematics at 0.57.0); Fuaran.Compute.Elementary/Distributions/Solvers 0.57.0 and
//    Fuaran.Compute.GeometricAlgebra/GeometricAlgebraOps 0.55.0 (each from its
//    own repository from 0.55.0, fuaran-core#806)
//  The program loop's UI adapter is a member of the UI family since Phase 2016:
//  it ships from the language tier as `Fuaran.UI.Program` (it was
//  `Fuaran.Program.UI`, published by the program domain up to 0.7.1), so it is
//  pinned with the family and its old id leaves the allowed set.
//  The `Fuaran.Core.*` line moves WITH the tier family and not on its own
//  account: those are direct pins on packages the tier also depends on, and
//  each tier release declares its own Core floor (0.114.0 declares 0.46.0) —
//  a direct pin beats a transitive floor, so leaving them behind downgrades the
//  tier's own dependency (NU1605) rather than holding Core back. The reasoning
//  is at the pins themselves in `app/FuaranLive.fsproj`.
//
//  A PIN MAY STILL SIT BEHIND THE TIER'S HEAD DELIBERATELY — a raise is a
//  deliberate act that moves this property, the playground's prompt-pack
//  checkout ref and the emitted-module paths together (`docs/tier-pin.md`) —
//  so "behind" and "unobtainable" are different questions and only the second
//  one is a defect.
//
//  NO PROJECT REACHES A SOURCE TREE (Phase 2140). The showcase took the tier by
//  project reference into a sibling checkout until the merge engine shipped
//  its Fable sources; every project now takes it as packages, and the two
//  locks after the tier-ref one keep a source binding from creeping back.
//
//  WHAT THIS LOCK DOES NOT CLAIM. It is offline, so it cannot tell you that a
//  version is on the registry TODAY; it tells you that the id set has not moved
//  without someone looking. Raising a pin is still the moment to check the
//  registry, and `.github/workflows/ci.yml` — which restores with no local feed
//  — is what actually proves obtainability on every push.
//
//  MUTATION-VERIFIED: each lock was proven to bite during development against
//  synthetic project text, and those proofs are kept as the self-test block at
//  the end rather than described. A guard that has silently stopped observing
//  passes exactly like a guard with nothing to find.
// =============================================================================

import { readFileSync, existsSync, readdirSync, statSync } from 'node:fs';
import { dirname, isAbsolute, join, relative, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const repoRoot = resolve(__dirname, '..');

/**
 * Every NuGet package id this repository is allowed to pin.
 *
 * Adding a line here is a deliberate act with one precondition: the public
 * registry must serve the id. Removing a pin means removing its line, so the
 * set stays an inventory rather than a floor.
 */
const ALLOWED_PACKAGE_IDS: readonly string[] = [
  // The Fuaran UI language tier + renderer (public, nuget.org).
  'Fuaran.UI',
  'Fuaran.UI.Renderer',
  // The renderer's Feliz interop (Rendered.toReact): since 0.110.0 the renderer
  // returns its own RenderedElement and carries no Feliz (Phase 2514); the
  // parity host converts at its Feliz boundary (Phase 2903). Neither app project
  // pins it: the showcase since Phase 3186, the playground since Phase 2078
  // (see APP_RETIRED_IDS).
  'Fuaran.UI.Renderer.Feliz',
  'Fuaran.UI.Ops',
  'Fuaran.UI.OpStream.Abstractions',
  'Fuaran.UI.OpStream.Replay',
  'Fuaran.UI.ServerDriven',
  // The program loop's UI adapter, which instantiates the program runtime below
  // over UI trees (a family member since Phase 2016).
  'Fuaran.UI.Program',
  // The portable AI-connector wire substrate this repo's BYOK layer is built
  // on — adopted as a package by Phase 1698, which deleted the vendored copy.
  'Fuaran.UI.AiWire',
  // The showcase's three tier members beyond the playground's set (Phase 2140,
  // which moved the showcase off its source binding): the contrast and
  // overflow derivations, and the structural 3-way merge engine, which ships
  // its fable/ sources since Phase 2139.
  'Fuaran.UI.StyleObserver.Abstractions',
  'Fuaran.UI.LayoutObserver.Abstractions',
  'Fuaran.UI.OpStream.Dag.Merge',
  // The certified fragment library: the Scenario Desk builds its parameter
  // panel, scenario comparison and refinable table from it. Fable-source-packed
  // since 0.109.1 (Phase 2874); a member of the tier release.
  'Fuaran.UI.Fragments',
  // The theme manifest and its stylesheet bridge, whose value floor shipped at
  // 0.114.0 (Phase 3091). Fable-source-packed; a member of the tier release.
  'Fuaran.UI.ThemeManifest',
  // Domain-neutral 3D-to-Drawing lowering engine (Types, Camera, Project) with
  // declarative DrawingManipulation wiring. Fable-source-packed; tier member.
  'Fuaran.UI.Drawing3D',
  // Opt-in three-axis chart lowering (Surface, Points, Slice) onto Drawing3D
  // and 2D chart scales/ramps (Phase 3131). Fable-source-packed; tier member.
  'Fuaran.UI.Charts3D',
  // Perceptual OKLCH colour-math, DesignLanguageSpec compiler, and Studio MVU
  // workbench (Phases 3154-3156). Fable-source-packed; member of the tier
  // release from 0.115.0.
  'Fuaran.UI.ColourDesigner',
  // Pure-Fuaran MVU bridge (Phase 3175/3176): TreeView, Children, Live.treesWith.
  'Fuaran.UI.MVU',
  // Domain-generic MVU runtime + React/Browser hosts (v0.5.1, public, nuget.org).
  'Fuaran.MVU',
  'Fuaran.MVU.React',
  'Fuaran.MVU.Browser',
  // The shared substrate spine (public, nuget.org).
  'Fuaran.Core.Tree',
  'Fuaran.Core.Ops',
  'Fuaran.Core.Function',
  'Fuaran.Core.OpStream',
  'Fuaran.Core.Wire',
  // The program/logic domain runtime (public, nuget.org): the domain-generic
  // core. Its UI adapter is pinned with the UI family above.
  'Fuaran.Program.Runtime',
  // The pinned Compute packages (public, nuget.org), compiled from their fable/
  // sources: DataFrame and PipelineTree at FuaranComputeVersion (0.54.0), the
  // pinned mathematics (Elementary, Distributions, Solvers) at
  // FuaranComputeMathVersion and GeometricAlgebra / Ops at
  // FuaranComputeGeometricAlgebraVersion (both 0.55.0).
  'Fuaran.Compute.DataFrame',
  'Fuaran.Compute.Elementary',
  'Fuaran.Compute.Distributions',
  'Fuaran.Compute.Solvers',
  'Fuaran.Compute.PipelineTree',
  'Fuaran.Compute.GeometricAlgebra',
  'Fuaran.Compute.GeometricAlgebraOps',
  // FSharp.Core, pinned directly at the tier's declared floor so the SDK
  // band's implicit (lower) version cannot downgrade it (NU1605).
  'FSharp.Core',
  // Fable / Feliz toolchain (public, nuget.org). The Elmish and Feliz ids are
  // the parity host's alone; neither app project pins any of them.
  'Fable.Core',
  'Fable.Elmish',
  'Fable.Elmish.React',
  'Feliz',
];

/** Directories that must never reappear: a deleted vendored copy staying deleted. */
const RETIRED_VENDOR_DIRS: readonly string[] = [
  // Phase 1698 replaced four vendored wire files with the published package.
  // Keeping the absence asserted here means it is checked by this repo's own
  // gate, on every run, rather than by anyone remembering to look.
  'app/vendor',
];

/**
 * Recursively collect every `.fsproj` under the repo, skipping build output and
 * the three gitignored scratch directories the projection-conformance F# arm
 * generates its programs and probes into: test output rather than projects of
 * this repository, present only after that suite has run, so walking them made
 * this suite's verdict depend on which suite ran first.
 */
function findProjects(dir: string, acc: string[] = []): string[] {
  const skip = new Set([
    'node_modules',
    'bin',
    'obj',
    'dist',
    'output',
    '.git',
    '.fsharp-exec',
    '.fsharp-probe',
    '.fsharp-i18n-probe',
  ]);
  for (const entry of readdirSync(dir)) {
    if (skip.has(entry)) continue;
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) findProjects(full, acc);
    else if (entry.endsWith('.fsproj')) acc.push(full);
  }
  return acc;
}

interface Pin {
  readonly id: string;
  readonly version: string | null;
  readonly project: string;
}

/**
 * Read every `PackageReference` out of project text.
 *
 * Both spellings are handled: the attribute form MSBuild writes, and a
 * `Version` supplied centrally (absent attribute), which reads as `null` here
 * rather than as an error — this repo does not use central pin management
 * today, and a lock that crashed on a shape it merely has not met yet would be
 * a worse guard than one that reports it.
 */
function parsePins(text: string, project: string): Pin[] {
  const pins: Pin[] = [];
  const re = /<PackageReference\s+Include="([^"]+)"([^/>]*)/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(text)) !== null) {
    const id = m[1];
    if (id === undefined) continue; // unreachable: group 1 is not optional
    const version = /Version="([^"]+)"/.exec(m[2] ?? '');
    pins.push({ id, version: version?.[1] ?? null, project });
  }
  return pins;
}

/**
 * The version properties `Directory.Build.props` declares (Phase 2079): the
 * ONE place this repo binds what it consumes, one property per producer.
 */
function parseVersionProps(text: string): Map<string, string> {
  const props = new Map<string, string>();
  const re = /<([A-Za-z][A-Za-z0-9]*Version)>([^<]+)<\/\1>/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(text)) !== null) props.set(m[1]!, m[2]!.trim());
  return props;
}

/** `$(Name)` when the whole version is one property reference, else null. */
function propertyName(version: string | null): string | null {
  const m = /^\$\(([A-Za-z][A-Za-z0-9]*)\)$/.exec(version ?? '');
  return m?.[1] ?? null;
}

const versionProps = parseVersionProps(
  readFileSync(join(repoRoot, 'Directory.Build.props'), 'utf8'),
);
const projects = findProjects(repoRoot);
const pins = projects.flatMap((p) => parsePins(readFileSync(p, 'utf8'), p));

/**
 * Every project-file reference that names a path (`ProjectReference`, and the
 * `Compile` / `None` / `Content` items that link a file), resolved against the
 * project's own directory. Windows separators are normalised first, so the
 * check reads the same on a Linux runner as on a maintainer's machine.
 */
function pathReferences(text: string, project: string): { item: string; path: string }[] {
  const dir = dirname(project);
  const re = /<(ProjectReference|Compile|None|Content)\s+Include="([^"]+)"/g;
  return [...text.matchAll(re)].map((m) => ({
    item: m[1]!,
    path: resolve(dir, m[2]!.replace(/\\/g, '/')),
  }));
}

/** True when `path` lies inside `root` (or is `root`). */
function inside(root: string, path: string): boolean {
  const rel = relative(root, path);
  return rel === '' || (!rel.startsWith('..') && !isAbsolute(rel));
}

/** The workflows' language-tier checkout refs, file by file. */
const workflowDir = join(repoRoot, '.github', 'workflows');
const workflowText = new Map(
  readdirSync(workflowDir)
    .filter((f) => f.endsWith('.yml'))
    .map((f) => [f, readFileSync(join(workflowDir, f), 'utf8')] as const),
);
const tierRefs = [...workflowText].flatMap(([f, text]) => {
  const re = /repository:\s*fuaran-ui\/fuaran-dotnet\s*\n\s*ref:\s*(\S+)/g;
  return [...text.matchAll(re)].map((m) => ({ file: f, ref: m[1]! }));
});

/**
 * The workflows that build only the showcase or the projector, never the
 * playground bundle: no step of theirs reads the language tier's source, so
 * none may check it out (Phase 2140). The other four keep the checkout for one
 * input alone, the playground's `?raw` import of the tier's prompt pack
 * (`app/SystemPrompt.fs`, `test/promptPack.test.ts`).
 */
/**
 * Ids neither app project pins any more: the showcase since Phase 3186 (every
 * page a pure-Fuaran MVU child drawn by the renderer), the playground since
 * Phase 2078 (one MVU component whose view is one tree). The React-element
 * bridge, Elmish and Feliz left both restore graphs. A pin reappearing in
 * either is a page reaching past the tree, which is review-worthy rather than
 * incidental. The parity host (`fable-host/`) keeps its own.
 */
const APP_RETIRED_IDS: readonly string[] = [
  'Fuaran.UI.Renderer.Feliz',
  'Fable.Elmish',
  'Fable.Elmish.React',
  'Feliz',
];

const showcaseProject = join(repoRoot, 'app', 'showcase', 'Showcase.fsproj');
const playgroundProject = join(repoRoot, 'app', 'FuaranLive.fsproj');

const SHOWCASE_ONLY_WORKFLOWS: readonly string[] = [
  'azure-static-web-apps-showcase.yml',
  'conformance.yml',
];

describe('NuGet restore-graph lock', () => {
  it('finds the repo projects at all (the guard is observing something)', () => {
    // If this ever reports zero, every assertion below is vacuously green.
    expect(projects.length).toBeGreaterThan(0);
    expect(pins.length).toBeGreaterThan(0);
  });

  it('pins no package id outside the approved public set', () => {
    const unknown = pins.filter((p) => !ALLOWED_PACKAGE_IDS.includes(p.id));
    expect(
      unknown.map((p) => `${p.id}  (in ${p.project.slice(repoRoot.length + 1)})`),
      'A package id appears that this repo has not approved. Confirm the public ' +
        'registry actually serves it, then add it to ALLOWED_PACKAGE_IDS in this ' +
        'file. A familiar-looking prefix is not evidence of publication: the ' +
        'registry is, and a pin it cannot serve makes this repo unbuildable for ' +
        'everyone who is not the person who added it.',
    ).toEqual([]);
  });

  it('carries no approved id that nothing pins any more (the set is an inventory)', () => {
    const pinned = new Set(pins.map((p) => p.id));
    const stale = ALLOWED_PACKAGE_IDS.filter((id) => !pinned.has(id));
    expect(
      stale,
      'These ids are approved but no project pins them. Drop the lines — an ' +
        'approval list that outlives its pins stops being a record of what this ' +
        'repo actually restores.',
    ).toEqual([]);
  });

  it('keeps the Feliz / Elmish bridge out of the showcase project (Phase 3186)', () => {
    const showcasePins = pins.filter((p) => p.project === showcaseProject);
    // Observing: the showcase is found and pins the tier.
    expect(showcasePins.map((p) => p.id)).toContain('Fuaran.UI.MVU');
    expect(
      showcasePins.filter((p) => APP_RETIRED_IDS.includes(p.id)).map((p) => p.id),
      'The showcase pins a React-element bridge package again. Every showcase page ' +
        'is a pure-Fuaran MVU child; draw the page as a tree instead.',
    ).toEqual([]);
  });

  it('keeps the Feliz / Elmish bridge out of the playground project (Phase 2078)', () => {
    const playgroundPins = pins.filter((p) => p.project === playgroundProject);
    // Observing: the playground is found and pins the tree mount.
    expect(playgroundPins.map((p) => p.id)).toContain('Fuaran.UI.MVU');
    expect(
      playgroundPins.filter((p) => APP_RETIRED_IDS.includes(p.id)).map((p) => p.id),
      'The playground pins a React-element bridge package again. The page is one ' +
        'Fuaran.MVU component whose view is a tree; draw it as one instead.',
    ).toEqual([]);
  });

  it('gives every pin a concrete version', () => {
    const floating = pins.filter((p) => p.version === null || p.version.trim() === '');
    expect(floating.map((p) => `${p.id} (${p.project.slice(repoRoot.length + 1)})`)).toEqual([]);
  });

  it('binds every pin through a Directory.Build.props property that resolves (Phase 2079)', () => {
    // One property per producer, read by every project: a literal number in a
    // project file is a second binding able to drift from the first, and a
    // property the file does not declare restores as an empty version.
    const unbound = pins.filter((p) => {
      const name = propertyName(p.version);
      return name === null || !versionProps.has(name);
    });
    expect(
      unbound.map((p) => `${p.id} = ${p.version} (${p.project.slice(repoRoot.length + 1)})`),
      'Every PackageReference reads its version from a property Directory.Build.props declares.',
    ).toEqual([]);
  });

  it('binds each producer family to ONE property', () => {
    // The pinned mathematics and the geometric algebra keep their
    // Fuaran.Compute.* ids but ship from producers of their own from 0.55.0
    // (fuaran-core#806), so each family is named before the compute prefix.
    const math = new Set([
      'Fuaran.Compute.LinearAlgebra',
      'Fuaran.Compute.Elementary',
      'Fuaran.Compute.Regression',
      'Fuaran.Compute.Solvers',
      'Fuaran.Compute.Distributions',
    ]);
    const family = (id: string): string | null => {
      if (math.has(id)) return 'FuaranComputeMathVersion';
      if (id.startsWith('Fuaran.Compute.GeometricAlgebra'))
        return 'FuaranComputeGeometricAlgebraVersion';
      if (id.startsWith('Fuaran.UI')) return 'FuaranUIVersion';
      if (id.startsWith('Fuaran.MVU')) return 'FuaranMvuVersion';
      if (id.startsWith('Fuaran.Core.')) return 'FuaranCoreVersion';
      if (id.startsWith('Fuaran.Program.')) return 'FuaranProgramVersion';
      if (id.startsWith('Fuaran.Compute.')) return 'FuaranComputeVersion';
      return null;
    };
    const crossed = pins.filter((p) => {
      const want = family(p.id);
      return want !== null && propertyName(p.version) !== want;
    });
    expect(crossed.map((p) => `${p.id} = ${p.version}`)).toEqual([]);
  });

  it('holds the CI tier checkout ref equal to the packaged tier version', () => {
    // No project compiles the tier from this checkout any more (Phase 2140).
    // What still reads it is the playground's prompt pack, the teaching for the
    // tier the playground compiles as packages at FuaranUIVersion, so the two
    // must name one tier version — see docs/tier-pin.md.
    expect(
      tierRefs.length,
      'no workflow checks the tier out; the probe saw nothing',
    ).toBeGreaterThan(0);
    const want = `v${versionProps.get('FuaranUIVersion')}`;
    expect(tierRefs.filter((r) => r.ref !== want)).toEqual([]);
  });

  it('lets no project reference reach a source tree outside this repository (Phase 2140)', () => {
    // The language tier arrives as packages and nothing else: a ProjectReference
    // or a linked source file outside the repo root is a second binding that a
    // stranger's clone cannot satisfy, and the showcase carried six of them
    // until the merge engine shipped its Fable sources.
    const escaping = projects.flatMap((p) =>
      pathReferences(readFileSync(p, 'utf8'), p)
        .filter((r) => !inside(repoRoot, r.path))
        .map((r) => `${r.item} ${r.path}  (in ${p.slice(repoRoot.length + 1)})`),
    );
    expect(
      escaping,
      'A project reaches outside the repository. Take the code as a published ' +
        'package (and add its id above once the registry serves it).',
    ).toEqual([]);
    // The probe is observing: the showcase links repo-local shared sources.
    expect(projects.some((p) => pathReferences(readFileSync(p, 'utf8'), p).length > 0)).toBe(true);
  });

  it('checks the tier source out in no workflow that builds only the showcase (Phase 2140)', () => {
    const missing = SHOWCASE_ONLY_WORKFLOWS.filter((f) => !workflowText.has(f));
    expect(missing, 'a named showcase-only workflow no longer exists').toEqual([]);
    const checkingOut = SHOWCASE_ONLY_WORKFLOWS.filter((f) =>
      /repository:\s*fuaran-ui\/fuaran-dotnet\b/.test(workflowText.get(f) ?? ''),
    );
    expect(
      checkingOut,
      'The showcase builds from published packages alone; a fuaran-dotnet ' +
        'checkout here would let a source binding creep back unnoticed.',
    ).toEqual([]);
  });

  it('keeps the retired vendored wire copy deleted', () => {
    const back = RETIRED_VENDOR_DIRS.filter((d) => existsSync(join(repoRoot, d)));
    expect(
      back,
      'A vendored copy of the shared wire substrate has reappeared. It was ' +
        'deleted in favour of the published package (Phase 1698); re-vendoring ' +
        'it takes back a security-port obligation on a parser of untrusted ' +
        'provider responses, so it is a decision rather than a convenience.',
    ).toEqual([]);
  });

  it('declares the public registry ahead of any local feed, as the posture requires', () => {
    const config = readFileSync(join(repoRoot, 'nuget.config'), 'utf8');
    const sources = [...config.matchAll(/<add\s+key="([^"]+)"/g)].map((m) => m[1]);
    expect(sources).toContain('nuget.org');
    // Declaring a local feed first would let a maintainer's unpublished pack
    // shadow the registry, and the whole point of this repo's order is that a
    // maintainer's build resolves what a stranger's build resolves.
    const local = sources.findIndex((s) => s !== 'nuget.org');
    if (local !== -1) expect(sources.indexOf('nuget.org')).toBeLessThan(local);
  });
});

// ─── Self-test: prove each lock bites ────────────────────────────────────────
//
// Run against synthetic project text, so the assertions above are known to be
// capable of failing rather than merely observed passing.

describe('NuGet restore-graph lock — go-red self-test', () => {
  const approved = '<PackageReference Include="Fuaran.UI" Version="0.79.0" />';

  it('the parser reads an ordinary pin', () => {
    const got = parsePins(approved, 'synthetic.fsproj');
    expect(got).toEqual([{ id: 'Fuaran.UI', version: '0.79.0', project: 'synthetic.fsproj' }]);
  });

  it('an unapproved id is caught — including one wearing a public-looking prefix', () => {
    // The id below is a placeholder, deliberately naming nothing real: the
    // lock's job is to refuse an id it does not know, whatever it is called.
    const intruder = '<PackageReference Include="Fuaran.UI.SomeUnpublishedTier" Version="1.0.0" />';
    const got = parsePins(intruder, 'synthetic.fsproj');
    expect(got).toHaveLength(1);
    expect(ALLOWED_PACKAGE_IDS.includes(got[0]!.id)).toBe(false);
  });

  it('a property-bound pin resolves, and an undeclared or literal one does not', () => {
    const props = parseVersionProps(
      '<PropertyGroup><FooVersion>1.2.3</FooVersion></PropertyGroup>',
    );
    expect(props.get('FooVersion')).toBe('1.2.3');
    expect(propertyName('$(FooVersion)')).toBe('FooVersion');
    expect(propertyName('1.2.3')).toBeNull();
    expect(props.has(propertyName('$(BarVersion)')!)).toBe(false);
  });

  it('a version-less pin is caught', () => {
    const got = parsePins('<PackageReference Include="Fuaran.UI" />', 'synthetic.fsproj');
    expect(got[0]!.version).toBeNull();
  });

  it('the multi-pin and self-closing forms both parse', () => {
    const text = `
      <ItemGroup>
        <PackageReference Include="Fuaran.UI" Version="0.79.0" />
        <PackageReference Include="Feliz" Version="2.9.0"></PackageReference>
      </ItemGroup>`;
    expect(parsePins(text, 'synthetic.fsproj').map((p) => p.id)).toEqual(['Fuaran.UI', 'Feliz']);
  });

  it('an out-of-repo reference is caught, and a repo-local link is not', () => {
    const project = join(repoRoot, 'app', 'showcase', 'Synthetic.fsproj');
    const text = `
      <Compile Include="..\\shared\\Brand.fs" />
      <ProjectReference Include="..\\..\\..\\some-sibling\\src\\Tier.fsproj" />`;
    const refs = pathReferences(text, project);
    expect(refs.map((r) => r.item)).toEqual(['Compile', 'ProjectReference']);
    expect(inside(repoRoot, refs[0]!.path)).toBe(true);
    expect(inside(repoRoot, refs[1]!.path)).toBe(false);
  });

  it('the retired-directory check resolves against the repo root, both ways', () => {
    // Both polarities of the mechanism, using paths this block controls — NOT a
    // restatement of the production assertion, which would make the self-test
    // pass and fail with the very thing it is supposed to be independent of.
    expect(existsSync(join(repoRoot, 'app'))).toBe(true);
    expect(existsSync(join(repoRoot, 'no-such-directory-1753'))).toBe(false);
  });
});
