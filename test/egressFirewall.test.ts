// The Egress Firewall showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/EgressFirewallProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type VerdictRow = [
  id: string,
  className: string,
  allowed: boolean,
  category: string,
  emittedUrl: string,
  marker: string,
  reason: string,
];

type CustomVerdict = [
  allowed: boolean,
  category: string,
  emittedUrl: string,
  marker: string,
  reason: string,
];

function matrixById(presetId: string): Map<string, VerdictRow> {
  const rows = Array.from(P.efEvaluateMatrix(presetId) as VerdictRow[]);
  return new Map(rows.map((r) => [r[0], r]));
}

function rowOf(map: Map<string, VerdictRow>, id: string): VerdictRow {
  const r = map.get(id);
  if (r === undefined) throw new Error(`missing destination case '${id}'`);
  return r;
}

describe('The Egress Firewall – Sanitize.EgressPolicy default-deny and allowlists', () => {
  it('exposes the four policy presets and local-only vs non-local postures', () => {
    expect(Array.from(P.efPolicyPresets() as string[])).toEqual([
      'deny-non-local',
      'allow-docs',
      'allow-non-network',
      'permissive',
    ]);
    expect(P.efHasNonLocalEgress('deny-non-local')).toBe(false);
    expect(P.efHasNonLocalEgress('allow-docs')).toBe(true);
    expect(P.efHasNonLocalEgress('allow-non-network')).toBe(true);
    expect(P.efHasNonLocalEgress('permissive')).toBe(true);
  });

  it('denies every off-origin and non-network destination under denyNonLocalEgress without leaking queries', () => {
    const m = matrixById('deny-non-local');

    const local = rowOf(m, 'same-origin');
    expect(local[2]).toBe(true);
    expect(local[3]).toBe('Allowed');
    expect(local[4]).toBe('/guide/egress');
    expect(local[5]).toBe('—');

    const tracker = rowOf(m, 'tracker-pixel');
    expect(tracker[1]).toBe('media');
    expect(tracker[2]).toBe(false);
    expect(tracker[3]).toBe('Refused (Policy)');
    expect(tracker[4]).toBe('about:blank#fuaran-egress-refused');
    expect(tracker[5]).toBe('data-fuaran-egress-refused="media:tracker.invalid"');
    expect(tracker[5]).not.toContain('secret-session');
    expect(tracker[6]).not.toContain('secret-session');

    const docsLink = rowOf(m, 'docs-link');
    expect(docsLink[2]).toBe(false);
    expect(docsLink[3]).toBe('Refused (Policy)');
    expect(docsLink[5]).toBe('data-fuaran-egress-refused="hyperlink:docs.example.org"');

    const docsImg = rowOf(m, 'docs-image');
    expect(docsImg[2]).toBe(false);
    expect(docsImg[5]).toBe('data-fuaran-egress-refused="media:docs.example.org"');

    const mailto = rowOf(m, 'mailto-contact');
    expect(mailto[2]).toBe(false);
    expect(mailto[5]).toBe('data-fuaran-egress-refused="hyperlink:mailto"');

    const tel = rowOf(m, 'tel-contact');
    expect(tel[2]).toBe(false);
    expect(tel[5]).toBe('data-fuaran-egress-refused="hyperlink:tel"');

    const spoof = rowOf(m, 'cred-spoof');
    expect(spoof[2]).toBe(false);
    expect(spoof[5]).toBe('data-fuaran-egress-refused="hyperlink:evil.example"');

    const js = rowOf(m, 'js-scheme');
    expect(js[2]).toBe(false);
    expect(js[3]).toBe('Refused (Floor)');
    expect(js[5]).toBe('data-fuaran-egress-refused="unsafe-url"');

    const protoRel = rowOf(m, 'proto-relative');
    expect(protoRel[2]).toBe(false);
    expect(protoRel[3]).toBe('Refused (Floor)');
    expect(protoRel[5]).toBe('data-fuaran-egress-refused="unsafe-url"');
  });

  it('admits only Hyperlink on docs.example.org under Allow docs.example.org and blocks Media and credential spoofing', () => {
    const m = matrixById('allow-docs');

    const docsLink = rowOf(m, 'docs-link');
    expect(docsLink[2]).toBe(true);
    expect(docsLink[3]).toBe('Allowed');
    expect(docsLink[4]).toBe('https://docs.example.org/guide');
    expect(docsLink[5]).toBe('—');

    // Same host under Media stays refused because the rule only grants Hyperlink.
    const docsImg = rowOf(m, 'docs-image');
    expect(docsImg[2]).toBe(false);
    expect(docsImg[3]).toBe('Refused (Policy)');
    expect(docsImg[5]).toBe('data-fuaran-egress-refused="media:docs.example.org"');

    // Credential confusion resolves evil.example via LastIndexOf '@'.
    const spoof = rowOf(m, 'cred-spoof');
    expect(spoof[2]).toBe(false);
    expect(spoof[5]).toBe('data-fuaran-egress-refused="hyperlink:evil.example"');

    // Tracker and mailto stay refused.
    expect(rowOf(m, 'tracker-pixel')[2]).toBe(false);
    expect(rowOf(m, 'mailto-contact')[2]).toBe(false);

    // Trailing root dot normalizes to docs.example.org; lookalike host stays refused.
    const dotted = P.efEvaluateCustom(
      'allow-docs',
      'hyperlink',
      'https://docs.example.org./guide',
    ) as CustomVerdict;
    expect(dotted[0]).toBe(true);

    const lookalike = P.efEvaluateCustom(
      'allow-docs',
      'hyperlink',
      'https://notdocs.example.org/guide',
    ) as CustomVerdict;
    expect(lookalike[0]).toBe(false);
    expect(lookalike[3]).toBe('data-fuaran-egress-refused="hyperlink:notdocs.example.org"');
  });

  it('admits mailto: and tel: under AllowNonNetwork while keeping external origins denied', () => {
    const m = matrixById('allow-non-network');
    expect(rowOf(m, 'mailto-contact')[2]).toBe(true);
    expect(rowOf(m, 'tel-contact')[2]).toBe(true);
    expect(rowOf(m, 'same-origin')[2]).toBe(true);
    expect(rowOf(m, 'docs-link')[2]).toBe(false);
    expect(rowOf(m, 'tracker-pixel')[2]).toBe(false);
    expect(rowOf(m, 'js-scheme')[2]).toBe(false);
  });

  it('keeps the scheme floor active even under permissiveEgress', () => {
    const m = matrixById('permissive');
    expect(rowOf(m, 'same-origin')[2]).toBe(true);
    expect(rowOf(m, 'docs-link')[2]).toBe(true);
    expect(rowOf(m, 'tracker-pixel')[2]).toBe(true);
    expect(rowOf(m, 'mailto-contact')[2]).toBe(true);

    expect(rowOf(m, 'js-scheme')[2]).toBe(false);
    expect(rowOf(m, 'js-scheme')[3]).toBe('Refused (Floor)');
    expect(rowOf(m, 'proto-relative')[2]).toBe(false);
    expect(rowOf(m, 'proto-relative')[3]).toBe('Refused (Floor)');

    const obfuscated = [
      'java\tscript:alert(1)',
      'vbscript:msgbox(1)',
      'data:text/html,<script>alert(1)</script>',
      '/\\evil.example/exfil',
    ];
    for (const url of obfuscated) {
      const [allowed, category, emittedUrl, marker] = P.efEvaluateCustom(
        'permissive',
        'hyperlink',
        url,
      ) as CustomVerdict;
      expect(allowed, url).toBe(false);
      expect(category, url).toBe('Refused (Floor)');
      expect(emittedUrl, url).toBe('about:blank#fuaran-egress-refused');
      expect(marker, url).toBe('data-fuaran-egress-refused="unsafe-url"');
    }
  });
});

describe('The Egress Firewall – Markdown.toHtmlWithEgress and encodeEgressPolicy', () => {
  it('rewrites policy refusals to about:blank#fuaran-egress-refused with markers, and scheme-floor hits to bare about:blank', () => {
    const html = P.efMarkdownHtml('deny-non-local') as string;

    // Same-origin link survives untouched.
    expect(html).toContain('<a href="/guide/egress">same-origin guide</a>');

    // Policy refusals carry the refusal fragment + host-only marker, never the query string.
    expect(html).toContain(
      '<a href="about:blank#fuaran-egress-refused" data-fuaran-egress-refused="hyperlink:docs.example.org">external docs</a>',
    );
    expect(html).toContain(
      '<a href="about:blank#fuaran-egress-refused" data-fuaran-egress-refused="hyperlink:mailto">security@example.org</a>',
    );
    expect(html).toContain(
      '<img src="about:blank#fuaran-egress-refused" alt="External tracker pixel" data-fuaran-egress-refused="media:tracker.invalid" />',
    );
    expect(html).not.toContain('secret-session');

    // Scheme-floor rejections emit bare about:blank with no policy marker.
    expect(html).toContain('<a href="about:blank">run script</a>');
    expect(html).toContain('<a href="about:blank">protocol-relative</a>');
  });

  it('reflects policy switches live in Markdown.toHtmlWithEgress output', () => {
    const docsHtml = P.efMarkdownHtml('allow-docs') as string;
    expect(docsHtml).toContain('<a href="https://docs.example.org/guide">external docs</a>');
    expect(docsHtml).toContain('data-fuaran-egress-refused="media:tracker.invalid"');
    expect(docsHtml).toContain('data-fuaran-egress-refused="hyperlink:mailto"');

    const mailHtml = P.efMarkdownHtml('allow-non-network') as string;
    expect(mailHtml).toContain(
      '<a href="mailto:security@example.org?subject=audit">security@example.org</a>',
    );
    expect(mailHtml).toContain('data-fuaran-egress-refused="hyperlink:docs.example.org"');

    const permHtml = P.efMarkdownHtml('permissive') as string;
    expect(permHtml).toContain('<a href="https://docs.example.org/guide">external docs</a>');
    expect(permHtml).toContain(
      '<img src="https://tracker.invalid/pixel.gif?token=secret-session" alt="External tracker pixel" />',
    );
    // Scheme floor remains enforced even under permissiveEgress.
    expect(permHtml).toContain('<a href="about:blank">run script</a>');
    expect(permHtml).toContain('<a href="about:blank">protocol-relative</a>');
  });

  it('emits deterministic encode-only manifest JSON for every preset', () => {
    expect(P.efEncodedPolicy('deny-non-local')).toBe(
      '{"allowAnyOrigin":false,"allowLocal":true,"allowNonNetwork":false,"rules":[]}',
    );
    expect(P.efEncodedPolicy('allow-docs')).toBe(
      '{"allowAnyOrigin":false,"allowLocal":true,"allowNonNetwork":false,"rules":[{"classes":["hyperlink"],"match":"exact","origin":"docs.example.org"}]}',
    );
    expect(P.efEncodedPolicy('allow-non-network')).toBe(
      '{"allowAnyOrigin":false,"allowLocal":true,"allowNonNetwork":true,"rules":[]}',
    );
    expect(P.efEncodedPolicy('permissive')).toBe(
      '{"allowAnyOrigin":true,"allowLocal":true,"allowNonNetwork":true,"rules":[]}',
    );
  });
});

describe('The Egress Firewall – pure Fuaran-UI, canonical wire, and zero-egress invariants', () => {
  it('renders all controls, tables, code blocks, and verdicts as Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/EgressFirewall.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toMatch(/\bHtml\./);
    expect(pageSrc).toContain('Render.renderWithSourcesAndEgress');
    expect(pageSrc).toContain('Sanitize.denyNonLocalEgress');
    expect(pageSrc).toContain('Md.toHtmlWithEgress');
  });

  it('encodes the live preview tree as canonical wire JSON carrying Markdown and Link nodes', () => {
    const wire = P.efPreviewWire() as string;
    const parsed = JSON.parse(wire) as { id: string; kind: { $type: string } };
    expect(parsed.id).toBe('ef-preview-root');
    expect(parsed.kind.$type).toBe('Box');
    expect(wire).toContain('"$type":"Markdown"');
    expect(wire).toContain('"$type":"Link"');
  });

  it('opens no network connection, leaks no OS paths, and neutralizes all external destinations under default-deny', () => {
    const fsFiles = [
      'app/showcase/EgressFirewall.fs',
      'app/showcase/testing/EgressFirewallProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/egressFirewall.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);

    // Real zero-egress invariant on default-deny emitted HTML: zero live external
    // href/src attributes and zero javascript: attributes survive rendering.
    const defaultHtml = P.efMarkdownHtml('deny-non-local') as string;
    expect(defaultHtml).not.toMatch(/(?:href|src)="https?:\/\//i);
    expect(defaultHtml).not.toMatch(/href="mailto:/i);
    expect(defaultHtml).not.toMatch(/(?:href|src)="javascript:/i);
    expect(defaultHtml).toContain('about:blank#fuaran-egress-refused');
    expect(defaultHtml).toContain('data-fuaran-egress-refused=');
  });
});
