// Reads the rows `app/showcase/testing/DrawnLabels.fs` returns: a drawing's viewBox and every label it
// draws, each with the box its glyphs occupy (anchor, font size and the language tier's TextMetrics
// advance estimate, one line high, standing on the baseline). Shared by the suites that assert what a
// reader sees of a figure's text: inside the drawing, and never one label over another.

export type ViewBox = { minX: number; minY: number; width: number; height: number };

export type DrawnLabel = {
  text: string;
  x: number;
  y: number;
  anchor: 'start' | 'middle' | 'end';
  fontSize: number;
  rotation: number;
  left: number;
  top: number;
  right: number;
  bottom: number;
};

export type Drawn = { viewBox: ViewBox; labels: DrawnLabel[] };

export function readDrawn(rows: string[]): Drawn {
  const [head, ...rest] = Array.from(rows);
  if (head === undefined || !head.startsWith('viewBox\t')) {
    throw new Error(`not a drawing: ${head ?? '(no rows)'}`);
  }
  const [minX = NaN, minY = NaN, width = NaN, height = NaN] = head.split('\t').slice(1).map(Number);
  const labels = rest.map((row): DrawnLabel => {
    const [text = '', x, y, anchor = 'start', fontSize, rotation, left, top, right, bottom] =
      row.split('\t');
    return {
      text,
      x: Number(x),
      y: Number(y),
      anchor: anchor as DrawnLabel['anchor'],
      fontSize: Number(fontSize),
      rotation: Number(rotation),
      left: Number(left),
      top: Number(top),
      right: Number(right),
      bottom: Number(bottom),
    };
  });
  return { viewBox: { minX, minY, width, height }, labels };
}

/** The one label whose text is `text`; fails when there is none or more than one. */
export function labelNamed(drawn: Drawn, text: string): DrawnLabel {
  const [found, ...others] = drawn.labels.filter((l) => l.text === text);
  if (found === undefined || others.length > 0) {
    throw new Error(`expected one label "${text}", found ${others.length + (found ? 1 : 0)}`);
  }
  return found;
}

/** Whether a label's whole box lies inside the drawing. */
export function insideViewBox(label: DrawnLabel, vb: ViewBox): boolean {
  return (
    label.left >= vb.minX &&
    label.right <= vb.minX + vb.width &&
    label.top >= vb.minY &&
    label.bottom <= vb.minY + vb.height
  );
}

/** Every pair of labels whose boxes overlap, as `"a" / "b"` strings (empty = none overlap). */
export function overlappingPairs(labels: DrawnLabel[]): string[] {
  return labels.flatMap((a, i) =>
    labels
      .slice(i + 1)
      .filter((b) => a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom)
      .map((b) => `"${a.text}" / "${b.text}"`),
  );
}
