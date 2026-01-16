export type Vec2 = { x: number; y: number };

function dist2(a: Vec2, b: Vec2) {
  const dx = a.x - b.x;
  const dy = a.y - b.y;
  return dx * dx + dy * dy;
}

function perpendicularDist2(p: Vec2, a: Vec2, b: Vec2) {
  // segment a-b, distance of p to segment
  const l2 = dist2(a, b);
  if (l2 === 0) return dist2(p, a);

  const t = ((p.x - a.x) * (b.x - a.x) + (p.y - a.y) * (b.y - a.y)) / l2;
  const tt = Math.max(0, Math.min(1, t));

  const proj = { x: a.x + tt * (b.x - a.x), y: a.y + tt * (b.y - a.y) };
  return dist2(p, proj);
}

/**
 * Ramer–Douglas–Peucker.
 * epsilon on world-yksiköissä.
 */
export function simplifyRDP(points: Vec2[], epsilon: number): Vec2[] {
  if (points.length < 3) return points;

  const eps2 = epsilon * epsilon;

  const first = 0;
  const last = points.length - 1;

  let index = -1;
  let maxDist2 = 0;

  for (let i = first + 1; i < last; i++) {
    const d2 = perpendicularDist2(points[i], points[first], points[last]);
    if (d2 > maxDist2) {
      index = i;
      maxDist2 = d2;
    }
  }

  if (maxDist2 > eps2 && index !== -1) {
    const left = simplifyRDP(points.slice(0, index + 1), epsilon);
    const right = simplifyRDP(points.slice(index), epsilon);
    return left.slice(0, -1).concat(right);
  }

  return [points[first], points[last]];
}

/**
 * Poistaa peräkkäiset pisteet jotka ovat liian lähellä toisiaan.
 */
export function decimateByDistance(points: Vec2[], minDist: number): Vec2[] {
  if (points.length === 0) return [];
  const min2 = minDist * minDist;

  const out: Vec2[] = [points[0]];
  let last = points[0];

  for (let i = 1; i < points.length; i++) {
    const p = points[i];
    if (dist2(p, last) >= min2) {
      out.push(p);
      last = p;
    }
  }
  return out;
}
