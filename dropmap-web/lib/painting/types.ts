export type Vec2 = { x: number; y: number };

export type PolygonPiece = {
  id: string;
  source: "polygon" | "brush";
  ring: Vec2[]; // world-coordinates
};

export type Painting = {
  id: string;
  name: string;
  pieces: PolygonPiece[];
  createdAt: number;
  updatedAt: number;
};
