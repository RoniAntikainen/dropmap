import MapEditorCanvas from "@/components/map/MapEditorCanvas";
import { downsample, readDropsDatasetPairsJsonl } from "@/lib/dropsDataset";

export default function MapPage() {
  const { pairs } = readDropsDatasetPairsJsonl("lib/data/drops_dataset.jsonl");

  // Suodata nolla/lyhyt glide pois -> vähentää "päällekkäisiä"
  const MIN_GLIDE_2D = 500;
  const filtered = pairs.filter((p) => (p.glide2D ?? 0) >= MIN_GLIDE_2D);

  // Turvaraja (MVP). Säädä tarpeen mukaan.
  const sampledPairs = downsample(filtered, 15000);

  // Placeholder world bounds (vaihdetaan tarkaksi myöhemmin, kun map image tulee).
  const worldBounds = {
    minX: -100000,
    maxX: 100000,
    minY: -100000,
    maxY: 100000,
  };

  return (
    <MapEditorCanvas pairs={sampledPairs} worldBounds={worldBounds} width={1024} height={1024} />
  );
}
