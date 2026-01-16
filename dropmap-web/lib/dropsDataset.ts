import fs from "node:fs";
import path from "node:path";

export type DropPoint = { x: number; y: number; z?: number };

export type DropPair = {
  deploy: DropPoint;
  landing: DropPoint;
  glide2D?: number | null;
};

type DropsDatasetRow = {
  deploy?: DropPoint | null;
  landing?: DropPoint | null;
  glide2D?: number | null;
};

function safeParseJson(line: string): DropsDatasetRow | null {
  try {
    return JSON.parse(line) as DropsDatasetRow;
  } catch {
    return null;
  }
}

export function readDropsDatasetPairsJsonl(relPathFromProjectRoot: string) {
  const full = path.join(process.cwd(), relPathFromProjectRoot);
  const text = fs.readFileSync(full, "utf8");

  const pairs: DropPair[] = [];

  for (const rawLine of text.split(/\r?\n/)) {
    const line = rawLine.trim();
    if (!line) continue;

    const row = safeParseJson(line);
    if (!row) continue;

    const d = row.deploy;
    const l = row.landing;

    if (
      d &&
      l &&
      Number.isFinite(d.x) &&
      Number.isFinite(d.y) &&
      Number.isFinite(l.x) &&
      Number.isFinite(l.y)
    ) {
      pairs.push({
        deploy: { x: d.x, y: d.y, z: d.z },
        landing: { x: l.x, y: l.y, z: l.z },
        glide2D: row.glide2D ?? null,
      });
    }
  }

  return { pairs };
}

export function downsample<T>(items: T[], max: number): T[] {
  if (items.length <= max) return items;
  const step = items.length / max;
  const out: T[] = [];
  for (let i = 0; i < max; i++) out.push(items[Math.floor(i * step)]);
  return out;
}
