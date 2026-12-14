// QR interop and window/fragment helpers for the Teleport page.
//
// The teleported app is a self-contained string (the Fuaran teleport bundle
// rides the URL FRAGMENT, never the query string — the fragment is the half a
// browser does not send to the server, which is what makes "nothing was
// uploaded" checkable rather than promised); `qrMatrix` emits run-length
// encoded dark rectangles so Teleport.fs renders the scannable QR code purely
// as a Fuaran Drawing node (`Shape.Rectangle` over themed `--fuaran-*` surfaces)
// with zero HTML `<img>` elements.
//
// Error-correction level "L" maximises data capacity (matching the F# codec's
// QR budget, which is sized against version-40-L). `typeNumber` 0 auto-selects
// the smallest QR version that fits; if the text exceeds even version 40, `qrMatrix`
// returns `count = 0` so the page falls back to a copyable link.

import qrcode from 'qrcode-generator';

/**
 * A GIF data-URL for `text` rendered as a QR code, or "" if the text is too
 * large for a single QR (the caller then shows the link instead).
 * `cellSize` is the pixel size of one QR module.
 */
export function qrDataUrl(text: string, cellSize: number): string {
  try {
    const qr = qrcode(0, 'L');
    qr.addData(text);
    qr.make();
    return qr.createDataURL(cellSize, 4);
  } catch {
    return '';
  }
}

export interface QrMatrix {
  count: number;
  /** Flat row-major horizontal dark runs `[x0, y0, width0, x1, y1, width1, ...]`. */
  runs: number[];
}

/**
 * Compute run-length horizontal dark modules of a QR code for pure `Fuaran.UI`
 * `Shape.Rectangle` rendering inside a `Drawing` node. Returns `count = 0` when
 * `text` overflows version 40-L.
 */
export function qrMatrix(text: string): QrMatrix {
  try {
    const qr = qrcode(0, 'L');
    qr.addData(text);
    qr.make();
    const count = qr.getModuleCount();
    const runs: number[] = [];
    for (let y = 0; y < count; y++) {
      let x = 0;
      while (x < count) {
        if (qr.isDark(y, x)) {
          const start = x;
          while (x < count && qr.isDark(y, x)) x++;
          runs.push(start, y, x - start);
        } else {
          x++;
        }
      }
    }
    return { count, runs };
  } catch {
    return { count: 0, runs: [] };
  }
}

// ─── The receiver origin (two-origin mode) ──────────────────────────────────

export function receiverOrigin(): string {
  try {
    const o = window.localStorage.getItem('fuaran-receiver-origin');
    if (o) return o.replace(/\/+$/, '');
  } catch {
    /* storage unavailable – fall through */
  }
  const env = (import.meta as any).env?.VITE_RECEIVER_ORIGIN as string | undefined;
  return env ? env.replace(/\/+$/, '') : window.location.origin;
}

// ─── Round-trip hop & DOM helpers ───────────────────────────────────────────

/** True when a live opener window exists to hop back to (any origin –
 *  `closed` is on the cross-origin-safe property allowlist). */
export function hasOpener(): boolean {
  try {
    return !!(window.opener && !window.opener.closed);
  } catch {
    return false;
  }
}

/** Send the app back to the opener window: fragment rewrite when same-origin,
 *  postMessage when not. */
export function hopBack(hash: string, encoded: string): boolean {
  try {
    if (!window.opener || window.opener.closed) return false;
  } catch {
    return false;
  }
  try {
    window.opener.location.hash = hash;
    window.opener.focus();
    return true;
  } catch {
    try {
      window.opener.postMessage({ type: 'fuaran-teleport-bundle', encoded }, '*');
      window.opener.focus();
      return true;
    } catch {
      return false;
    }
  }
}

export function currentHash(): string {
  return typeof window !== 'undefined' ? window.location.hash : '';
}

export function replaceUrlHash(hash: string): void {
  if (
    typeof window !== 'undefined' &&
    window.history &&
    typeof window.history.replaceState === 'function'
  ) {
    window.history.replaceState(null, '', hash);
  }
}

export function openHopWindow(url: string, target: string): void {
  if (typeof window !== 'undefined') {
    window.open(url, target);
  }
}

export function closeWindow(): void {
  if (typeof window !== 'undefined') {
    window.close();
  }
}

export function listenTeleportMessage(onEncoded: (encoded: string) => void): () => void {
  if (typeof window === 'undefined') return () => {};
  const handler = (e: MessageEvent) => {
    const data = e?.data as { type?: unknown; encoded?: unknown } | null | undefined;
    if (
      data &&
      data.type === 'fuaran-teleport-bundle' &&
      typeof data.encoded === 'string' &&
      data.encoded !== ''
    ) {
      onEncoded(data.encoded);
    }
  };
  window.addEventListener('message', handler);
  return () => window.removeEventListener('message', handler);
}
