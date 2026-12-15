import type { Locator } from '@playwright/test';

// Text contrast as a reader meets it, shared by the gallery and playground gates.
//
// The reading runs in the page: each visible leaf text's colour against the
// first opaque background behind it, as the WCAG contrast ratio.

interface Reading {
  ratio: number;
  text: string;
}

/** Every visible leaf text among `elements`, with its contrast ratio. Runs in the page. */
function read(elements: Element[]): Reading[] {
  const rgba = (c: string) => (c.match(/[\d.]+/g) ?? []).map(Number);
  const luminance = ([r = 0, g = 0, b = 0]: number[]) => {
    const f = (v: number) =>
      v / 255 <= 0.03928 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4;
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
  };
  const background = (el: Element | null): number[] => {
    for (let e = el; e; e = e.parentElement) {
      const c = rgba(getComputedStyle(e).backgroundColor);
      if (c.length === 3 || c[3] === 1) return c;
    }
    return [255, 255, 255];
  };
  return elements
    .filter((e) => (e.textContent ?? '').trim() !== '' && e.children.length === 0)
    .filter((e) => e.checkVisibility())
    .map((e) => {
      const [a, b] = [luminance(rgba(getComputedStyle(e).color)), luminance(background(e))];
      return {
        ratio: (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05),
        text: (e.textContent ?? '').trim().slice(0, 48),
      };
    });
}

/**
 * The lowest text contrast among the elements `locator` matches. A match with no
 * visible text reads 0, so a selector that found nothing fails its floor rather
 * than passing it.
 */
export async function worstContrast(locator: Locator): Promise<number> {
  const readings = await locator.evaluateAll(read);
  return readings.length === 0 ? 0 : Math.min(...readings.map((r) => r.ratio));
}

/** Every visible text below 4.5 among the elements `locator` matches, for a printed report. */
export async function lowContrastTexts(locator: Locator): Promise<string[]> {
  const readings = await locator.evaluateAll(read);
  return readings.filter((r) => r.ratio < 4.5).map((r) => `${r.ratio.toFixed(2)}  ${r.text}`);
}
