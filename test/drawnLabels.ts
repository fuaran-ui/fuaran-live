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
  const all = Array.from(rows);
  if (all.length === 0 || !all[0].startsWith('viewBox\t')) {
    throw new Error(`not a drawing: ${all[0] ?? '(no rows)'}`);
  }
  const [, minX, minY, width, height] = all[0].split('\t').map(Number);
  const labels = all.slice(1).map((row) => {
    const [text, x, y, anchor, fontSize, rotation, left, top, right, bottom] = row.split('\t');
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
  const found = drawn.labels.filter((l) => l.text === text);
  if (found.length !== 1) {
    throw new Error(`expected one label "${text}", found ${found.length}`);
  }
  return found[0];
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
  const pairs: string[] = [];
  for (let i = 0; i < labels.length; i++) {
    for (let j = i + 1; j < labels.length; j++) {
      const a = labels[i];
      const b = labels[j];
      if (a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom) {
        pairs.push(`"${a.text}" / "${b.text}"`);
      }
    }
  }
  return pairs;
}
