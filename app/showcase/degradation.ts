// Helpers for the Degradation Ladder.
//
// The ladder shows the SAME tree at two fidelity rungs. Rung 1 gets a
// client-only "rich" enhancement (dependency-free syntax highlighting – exactly
// the post-hydration layer the CodeBlock fidelity contract declares). Rung 2 is
// the clean source render's markup handed to a sealed inline-document frame
// (`sandbox=""`: no scripts, an opaque origin), so no client enhancement can
// run there – and the page cannot read the frame back either. What the page
// reports is therefore counted on the source render whose markup IS the
// document, before it is handed over. That source render is captured the
// moment the renderer draws it: the page's client math layer (KaTeX) replaces
// native MathML in place a few milliseconds later, and the frame must hold the
// renderer's own no-JS output, not the client layer's. These helpers read the
// live DOM; they never fabricate the difference. All run from the page's
// declared commands, never from its view.

// Keyword sets for the exhibit languages – the highlighter is illustrative,
// not a full lexer (it is the rich tier, declared outside the parity gate).
const KEYWORDS = new Set([
  'let',
  'module',
  'open',
  'match',
  'with',
  'type',
  'fun',
  'rec',
  'and',
  'in',
  'def',
  'return',
  'import',
  'class',
  'if',
  'else',
  'elif',
  'for',
  'while',
]);

/** The rung-1 stage the rich layer enhances (its node id). */
const RUNG1 = "[data-fuaran-node-id='dl-rung1-stage']";

/** The clean source render whose markup becomes the frame's document. */
const SOURCE = "[data-fuaran-node-id='dl-source']";

// Wait until `selector` is in the DOM, then one more frame so it has painted;
// gives up (null) after `frames` animation frames.
function whenPainted(selector: string, onReady: (el: Element | null) => void, frames = 120): void {
  const tick = (left: number) => {
    const el = document.querySelector(selector);
    if (el) {
      requestAnimationFrame(() => onReady(el));
    } else if (left <= 0) {
      onReady(null);
    } else {
      requestAnimationFrame(() => tick(left - 1));
    }
  };
  requestAnimationFrame(() => tick(frames));
}

// The source render as the renderer drew it, cloned before any client layer
// touched it, and whoever is waiting for it.
let captured: Element | null = null;
let waiting: ((el: Element | null) => void) | null = null;

/** Arm the capture, BEFORE the page draws the source render: a mutation
 *  observer clones it in the same task the renderer inserts it, which is ahead
 *  of the shell's debounced math upgrade. Gives up after five seconds. */
export function armSourceCapture(onArmed: (armed: boolean) => void): void {
  captured = null;
  waiting = null;
  const settle = (el: Element | null) => {
    observer.disconnect();
    clearTimeout(timer);
    captured = el;
    const w = waiting;
    waiting = null;
    if (w) w(el);
  };
  const observer = new MutationObserver(() => {
    const el = document.querySelector(SOURCE);
    if (el) settle(el.cloneNode(true) as Element);
  });
  const timer = setTimeout(() => settle(null), 5000);
  observer.observe(document.body, { childList: true, subtree: true });
  onArmed(true);
}

function whenCaptured(onReady: (el: Element | null) => void): void {
  if (captured) onReady(captured);
  else waiting = onReady;
}

// Rebuild one code element's text as keyword spans, through `createElement` and
// `textContent` only – the site's Trusted Types policy refuses an HTML string.
function highlightOne(el: Element): void {
  const text = el.textContent || '';
  const parts: Node[] = [];
  let last = 0;
  for (const m of text.matchAll(/[A-Za-z_]+/g)) {
    const at = m.index ?? 0;
    if (!KEYWORDS.has(m[0])) continue;
    if (at > last) parts.push(document.createTextNode(text.slice(last, at)));
    const span = document.createElement('span');
    span.className = 'dl-kw';
    span.textContent = m[0];
    parts.push(span);
    last = at + m[0].length;
  }
  if (last < text.length) parts.push(document.createTextNode(text.slice(last)));
  el.replaceChildren(...parts);
  el.setAttribute('data-dl-hl', '1');
}

/** Apply keyword highlighting to every code element in rung 1, once painted.
 *  Idempotent; reports how many blocks in rung 1 carry the rich layer now. */
export function applyRichLayer(onDone: (enhanced: number) => void): void {
  whenPainted(RUNG1, (stage) => {
    stage?.querySelectorAll('.fuaran-codeblock-code').forEach((el) => {
      if (el.getAttribute('data-dl-hl')) return;
      // Phase 1854 — the renderer already tokenised this block deterministically
      // (F*, F#); the rich layer skips it, exactly as the `data-highlighted`
      // marker exists to let an enhancer do.
      if (el.getAttribute('data-highlighted') === 'deterministic') return;
      highlightOne(el);
    });
    onDone(stage ? stage.querySelectorAll('[data-dl-hl]').length : 0);
  });
}

// The page's theme marker. The stylesheets choose the light or the dark values by
// it, and a sealed document has its own root element, so it has to carry a copy.
function rootTheme(): string {
  const root = document.documentElement;
  const attr = (name: string) => {
    const value = root.getAttribute(name);
    return value && /^[\w -]+$/.test(value) ? ` ${name}="${value}"` : '';
  };
  return attr('data-theme') + attr('class');
}

// Concatenate every readable stylesheet's rules – the real CSS, so the sealed
// frame styles the fallback markup exactly as the parent does. Cross-origin
// sheets that throw on `cssRules` are skipped (there are none same-origin here),
// and so are `@font-face` rules: a frame with an opaque origin cannot fetch the
// site's fonts (the request is refused by CORS), and the no-JS tier needs none.
function collectCss(): string {
  let out = '';
  for (const sheet of Array.from(document.styleSheets)) {
    try {
      for (const rule of Array.from(sheet.cssRules)) {
        if (rule instanceof CSSFontFaceRule) continue;
        out += rule.cssText + '\n';
      }
    } catch {
      /* cross-origin sheet – skip */
    }
  }
  return out;
}

/** The document handed to the frame, and what it holds, counted before it is
 *  handed over (`-1` everywhere when the source render never painted). */
export interface SourceRead {
  doc: string;
  math: number;
  msup: number;
  code: number;
  modal: number;
  scroll: number;
  scripts: number;
  highlightSpans: number;
  formal: number;
  tokKw: number;
  highlighted: number;
  plainTok: number;
  plainBlock: number;
}

/** Read the captured source render: build the frame's document from its markup
 *  and the live CSS, and count what that markup holds. */
export function readSourceDocument(onRead: (read: SourceRead) => void): void {
  whenCaptured((el) => {
    const q = (sel: string) => (el ? el.querySelectorAll(sel).length : -1);
    // Phase 1853 — the formal-statement exemplar typesets on the no-JS rung: how
    // many of the three operators ∀ / ⇒ / ≤ are present as genuine MathML <mo>
    // elements (3 = all of them; the raw-source fallback would give 0).
    const mos = el ? Array.from(el.querySelectorAll('mo'), (m) => m.textContent ?? '') : null;
    const formal = mos ? ['∀', '⇒', '≤'].filter((op) => mos.includes(op)).length : -1;
    const doc = el
      ? `<!doctype html><html${rootTheme()}><head><style>` +
        collectCss() +
        '\nbody{margin:0;padding:12px;background:var(--fuaran-color-surface,#fff)}</style></head><body>' +
        el.innerHTML +
        '</body></html>'
      : '';
    onRead({
      doc,
      formal,
      math: q('.fuaran-math'),
      // Phase 658 — the no-JS MathML tier: real <msup> superscripts, laid out by
      // the browser with zero scripts. Proves the equation is genuinely typeset,
      // not shown as raw source.
      msup: q('msup'),
      code: q('.fuaran-codeblock'),
      modal: q('.fuaran-modal-dialog'),
      scroll: q('.fuaran-scrollarea'),
      scripts: q('script'),
      highlightSpans: q('.dl-kw'),
      // Phase 1854 — the deterministic highlighting tier: the F* and F# blocks
      // carry renderer-emitted `tok-kw` spans (no script ran to make them), and
      // the Python block beside them — no grammar — carries no token span at all
      // and no `data-highlighted` marker.
      tokKw: q('.tok-kw'),
      highlighted: q('code[data-highlighted="deterministic"]'),
      plainTok: q('.fuaran-codeblock[data-language="python"] [class^="tok-"]'),
      plainBlock: q('.fuaran-codeblock[data-language="python"] code:not([data-highlighted])'),
    });
  });
}
