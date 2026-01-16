export type LandingPoint = {
  key: string;
  count: number;
  x: number; // avgX
  y: number; // avgY
};

type LandingIndexJson = {
  kind: string;
  landingCells: Record<
    string,
    {
      count: number;
      avgX: number;
      avgY: number;
      avgZ: number;
    }
  >;
};

export function extractLandingPoints(data: LandingIndexJson): LandingPoint[] {
  return Object.entries(data.landingCells).map(([key, cell]) => ({
    key,
    count: cell.count,
    x: cell.avgX,
    y: cell.avgY,
  }));
}
