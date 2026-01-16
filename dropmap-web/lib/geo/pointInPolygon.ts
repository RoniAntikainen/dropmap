export type Vec2 = { x: number; y: number };

/**
 * Ray casting -algoritmi.
 * Palauttaa true jos point on polygonin sisällä.
 * Ring voi olla suljettu tai avoin (ei väliä).
 */
export function pointInPolygon(point: Vec2, ring: Vec2[]): boolean {
  if (ring.length < 3) return false;

  let inside = false;
  for (let i = 0, j = ring.length - 1; i < ring.length; j = i++) {
    const xi = ring[i].x, yi = ring[i].y;
    const xj = ring[j].x, yj = ring[j].y;

    const intersect =
      yi > point.y !== yj > point.y &&
      point.x < ((xj - xi) * (point.y - yi)) / (yj - yi + 0.0) + xi;

    if (intersect) inside = !inside;
  }
  return inside;
}
