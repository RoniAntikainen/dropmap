export type Vec2 = { x: number; y: number };

function dist(a: Vec2, b: Vec2) {
  const dx = a.x - b.x;
  const dy = a.y - b.y;
  return Math.hypot(dx, dy);
}

/**
 * Project point P to segment AB.
 * Returns:
 * - nearest: closest point on segment
 * - t: [0..1] along AB
 * - d: distance P -> nearest
 */
export function projectPointToSegment(p: Vec2, a: Vec2, b: Vec2) {
  const abx = b.x - a.x;
  const aby = b.y - a.y;
  const apx = p.x - a.x;
  const apy = p.y - a.y;

  const ab2 = abx * abx + aby * aby;
  const tRaw = ab2 === 0 ? 0 : (apx * abx + apy * aby) / ab2;
  const t = Math.max(0, Math.min(1, tRaw));

  const nearest = { x: a.x + t * abx, y: a.y + t * aby };
  const d = dist(p, nearest);

  return { nearest, t, d };
}

/**
 * MVP polyline: two points A->B.
 * Returns:
 * - distanceAlong: distance along bus from A to projected point
 * - distanceToRoute: distance from p to the bus line (perpendicular)
 * - total: total length A->B
 * - projected: nearest point on segment
 * - t: [0..1]
 */
export function distanceAlongLineToPoint(lineA: Vec2, lineB: Vec2, p: Vec2) {
  const { nearest, t, d } = projectPointToSegment(p, lineA, lineB);
  const total = dist(lineA, lineB);
  const distanceAlong = t * total;
  return { distanceAlong, distanceToRoute: d, total, projected: nearest, t };
}
