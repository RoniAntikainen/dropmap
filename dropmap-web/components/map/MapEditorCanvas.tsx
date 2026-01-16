"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import type { DropPair } from "@/lib/dropsDataset";
import type { Painting, PolygonPiece, Vec2 } from "@/lib/painting/types";
import { loadPaintings, savePaintings } from "@/lib/painting/store";
import { pointInPolygon } from "@/lib/geo/pointInPolygon";
import { decimateByDistance, simplifyRDP } from "@/lib/geo/simplify";
import { distanceAlongLineToPoint } from "@/lib/geo/polyline";

import styles from "@/styles/pages/MapEditorCanvas.module.css";

type WorldBounds = { minX: number; maxX: number; minY: number; maxY: number };

function uid(prefix = "id") {
  return `${prefix}-${Math.random().toString(16).slice(2)}-${Date.now().toString(16)}`;
}

function dist(a: Vec2, b: Vec2) {
  const dx = a.x - b.x;
  const dy = a.y - b.y;
  return Math.hypot(dx, dy);
}

function ensureClosedRing(ring: Vec2[]): Vec2[] {
  if (ring.length < 3) return ring;
  const first = ring[0];
  const last = ring[ring.length - 1];
  if (first.x === last.x && first.y === last.y) return ring;
  return ring.concat([first]);
}

function landingInPainting(landing: Vec2, painting: Painting): boolean {
  for (const piece of painting.pieces) {
    if (pointInPolygon(landing, piece.ring)) return true;
  }
  return false;
}

type View = {
  scale: number; // zoom
  ox: number; // offset px
  oy: number; // offset px
};

export default function MapEditorCanvas({
  pairs,
  worldBounds,
}: {
  pairs: DropPair[];
  worldBounds: WorldBounds;
}) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const wrapRef = useRef<HTMLDivElement | null>(null);

  // responsive size from container
  const [size, setSize] = useState<{ w: number; h: number }>({ w: 800, h: 800 });

  // persisted paintings
  const [paintings, setPaintings] = useState<Painting[]>([]);
  const [activePaintingId, setActivePaintingId] = useState<string | null>(null);

  // tools
  const [tool, setTool] = useState<"polygon" | "brush" | "bus">("polygon");

  // bus route (2-click)
  const [busA, setBusA] = useState<Vec2 | null>(null);
  const [busB, setBusB] = useState<Vec2 | null>(null);

  // movement params
  const [vBus, setVBus] = useState<number>(120);
  const [vDrop, setVDrop] = useState<number>(90); // jump -> deploy
  const [vGlide, setVGlide] = useState<number>(65);

  /**
   * IMPORTANT: 0 = no filter.
   * Jos tämä oli aiemmin liian pieni, se saattoi pudottaa kaikki kandidaatit pois -> bestForBus null -> ei piirry mitään.
   */
  const [maxRouteOffset, setMaxRouteOffset] = useState<number>(0);

  // in-progress polygon
  const [draftPolygon, setDraftPolygon] = useState<Vec2[]>([]);

  // in-progress brush stroke
  const [isBrushing, setIsBrushing] = useState(false);
  const brushPointsRef = useRef<Vec2[]>([]);

  // view toggles
  const [showDeploy, setShowDeploy] = useState(true);
  const [showLanding, setShowLanding] = useState(true);
  const [showDeployMarkersFromPaint, setShowDeployMarkersFromPaint] = useState(true);

  // zoom / pan view
  const [view, setView] = useState<View>({ scale: 1, ox: 0, oy: 0 });
  const viewRef = useRef<View>(view);
  useEffect(() => {
    viewRef.current = view;
  }, [view]);

  // keyboard (space = pan helper)
  const [spaceDown, setSpaceDown] = useState(false);
  useEffect(() => {
    const onDown = (e: KeyboardEvent) => {
      if (e.code === "Space") setSpaceDown(true);
    };
    const onUp = (e: KeyboardEvent) => {
      if (e.code === "Space") setSpaceDown(false);
    };
    window.addEventListener("keydown", onDown);
    window.addEventListener("keyup", onUp);
    return () => {
      window.removeEventListener("keydown", onDown);
      window.removeEventListener("keyup", onUp);
    };
  }, []);

  // observe container size
  useEffect(() => {
    const el = wrapRef.current;
    if (!el) return;

    const ro = new ResizeObserver(() => {
      const r = el.getBoundingClientRect();
      setSize({ w: Math.max(320, Math.floor(r.width)), h: Math.max(320, Math.floor(r.height)) });
    });

    ro.observe(el);
    return () => ro.disconnect();
  }, []);

  useEffect(() => {
    const loaded = loadPaintings();
    setPaintings(loaded);
    if (loaded.length > 0) setActivePaintingId(loaded[0].id);
  }, []);

  useEffect(() => {
    savePaintings(paintings);
  }, [paintings]);

  const activePainting = useMemo(
    () => paintings.find((p) => p.id === activePaintingId) ?? null,
    [paintings, activePaintingId]
  );

  /**
   * Base mapping world -> canvas (without zoom/pan).
   * FIX: baseToWorld no longer clamps to [0..1], so pointer mapping stays correct when zoom/pan.
   */
  const { baseToCanvas, baseToWorld, pad, plotW, plotH } = useMemo(() => {
    const pad = 24;

    const plotW = Math.max(1, size.w - pad * 2);
    const plotH = Math.max(1, size.h - pad * 2);

    const dx = worldBounds.maxX - worldBounds.minX || 1;
    const dy = worldBounds.maxY - worldBounds.minY || 1;

    const baseToCanvas = (w: Vec2) => {
      const x = pad + ((w.x - worldBounds.minX) / dx) * plotW;
      const y = pad + (1 - (w.y - worldBounds.minY) / dy) * plotH;
      return { x, y };
    };

    const baseToWorld = (c: Vec2) => {
      const nx = (c.x - pad) / plotW;
      const ny = 1 - (c.y - pad) / plotH;

      return {
        x: worldBounds.minX + nx * dx,
        y: worldBounds.minY + ny * dy,
      };
    };

    return { baseToCanvas, baseToWorld, pad, plotW, plotH };
  }, [size.w, size.h, worldBounds]);

  // apply view transform
  const toCanvas = useMemo(() => {
    return (w: Vec2) => {
      const b = baseToCanvas(w);
      const v = viewRef.current;
      return { x: b.x * v.scale + v.ox, y: b.y * v.scale + v.oy };
    };
  }, [baseToCanvas]);

  const toWorld = useMemo(() => {
    return (c: Vec2) => {
      const v = viewRef.current;
      const bx = (c.x - v.ox) / v.scale;
      const by = (c.y - v.oy) / v.scale;
      return baseToWorld({ x: bx, y: by });
    };
  }, [baseToWorld]);

  // Restrict drawing to plot rect (in BASE canvas space)
  function isInsidePlotCanvasPoint(c: Vec2): boolean {
    const v = viewRef.current;
    const bx = (c.x - v.ox) / v.scale;
    const by = (c.y - v.oy) / v.scale;

    return bx >= pad && bx <= pad + plotW && by >= pad && by <= pad + plotH;
  }

  // Deploy markers: landing inside active painting -> show deploy
  const deployMarkers = useMemo(() => {
    if (!activePainting) return [];
    const markers: Vec2[] = [];
    for (const pair of pairs) {
      const landing = { x: pair.landing.x, y: pair.landing.y };
      if (landingInPainting(landing, activePainting)) {
        markers.push({ x: pair.deploy.x, y: pair.deploy.y });
      }
    }
    return markers;
  }, [pairs, activePainting]);

  /**
   * bestForBus (fixed):
   * - Includes jump->deploy time (previously missing)
   * - Optional filter distance-to-route (0 disables filter)
   */
  const bestForBus = useMemo(() => {
    if (!activePainting) return null;
    if (!busA || !busB) return null;

    const safeVBus = Math.max(1, vBus);
    const safeVDrop = Math.max(1, vDrop);
    const safeVGlide = Math.max(1, vGlide);

    let best:
      | {
          etaSec: number;
          timeBusSec: number;
          timeDropSec: number;
          timeGlideSec: number;
          distanceAlong: number;
          distanceToRoute: number;
          jumpPoint: Vec2;
          deploy: Vec2;
          landing: Vec2;
        }
      | null = null;

    for (const pair of pairs) {
      const landing = { x: pair.landing.x, y: pair.landing.y };
      if (!landingInPainting(landing, activePainting)) continue;

      const deploy = { x: pair.deploy.x, y: pair.deploy.y };

      const proj = distanceAlongLineToPoint(busA, busB, deploy);

      // 0 = no filter; otherwise filter by maxRouteOffset
      if (maxRouteOffset > 0 && proj.distanceToRoute > maxRouteOffset) continue;

      const jumpPoint = proj.projected;

      const jumpToDeploy = dist(jumpPoint, deploy);
      const glideDistance = pair.glide2D ?? dist(deploy, landing);

      const timeBusSec = proj.distanceAlong / safeVBus;
      const timeDropSec = jumpToDeploy / safeVDrop;
      const timeGlideSec = glideDistance / safeVGlide;

      const etaSec = timeBusSec + timeDropSec + timeGlideSec;

      if (!best || etaSec < best.etaSec) {
        best = {
          etaSec,
          timeBusSec,
          timeDropSec,
          timeGlideSec,
          distanceAlong: proj.distanceAlong,
          distanceToRoute: proj.distanceToRoute,
          jumpPoint,
          deploy,
          landing,
        };
      }
    }

    return best;
  }, [pairs, activePainting, busA, busB, vBus, vDrop, vGlide, maxRouteOffset]);

  function updatePaintings(updater: (prev: Painting[]) => Painting[]) {
    setPaintings((prev) => updater(prev));
  }

  function ensureActivePainting(): Painting {
    if (activePainting) return activePainting;

    const now = Date.now();
    const p: Painting = {
      id: uid("painting"),
      name: "Painting 1",
      pieces: [],
      createdAt: now,
      updatedAt: now,
    };
    updatePaintings(() => [p]);
    setActivePaintingId(p.id);
    return p;
  }

  function addPieceToActive(piece: PolygonPiece) {
    const p = ensureActivePainting();
    updatePaintings((prev) =>
      prev.map((x) => (x.id === p.id ? { ...x, pieces: x.pieces.concat(piece), updatedAt: Date.now() } : x))
    );
  }

  function clearActivePieces() {
    if (!activePainting) return;
    updatePaintings((prev) =>
      prev.map((p) => (p.id === activePainting.id ? { ...p, pieces: [], updatedAt: Date.now() } : p))
    );
    setDraftPolygon([]);
  }

  function newPainting() {
    const now = Date.now();
    const n = paintings.length + 1;
    const p: Painting = {
      id: uid("painting"),
      name: `Painting ${n}`,
      pieces: [],
      createdAt: now,
      updatedAt: now,
    };
    updatePaintings((prev) => prev.concat(p));
    setActivePaintingId(p.id);
    setDraftPolygon([]);
  }

  function resetView() {
    setView({ scale: 1, ox: 0, oy: 0 });
  }

  function canvasPointFromEvent(e: PointerEvent | WheelEvent): Vec2 | null {
    const canvas = canvasRef.current;
    if (!canvas) return null;
    const rect = canvas.getBoundingClientRect();
    return { x: e.clientX - rect.left, y: e.clientY - rect.top };
  }

  // --- Polygon tool
  function onPolygonClick(world: Vec2) {
    ensureActivePainting();
    setDraftPolygon((prev) => prev.concat(world));
  }

  function polygonUndo() {
    setDraftPolygon((prev) => prev.slice(0, -1));
  }

  function polygonClose() {
    const ring = ensureClosedRing(draftPolygon);
    if (ring.length < 4) return;

    addPieceToActive({ id: uid("piece"), source: "polygon", ring });
    setDraftPolygon([]);
  }

  // --- Brush tool
  function brushStart(world: Vec2) {
    ensureActivePainting();
    brushPointsRef.current = [world];
    setIsBrushing(true);
  }

  function brushMove(world: Vec2) {
    const pts = brushPointsRef.current;
    if (pts.length === 0) {
      brushPointsRef.current = [world];
      return;
    }

    const last = pts[pts.length - 1];
    const dx = world.x - last.x;
    const dy = world.y - last.y;
    const d2 = dx * dx + dy * dy;

    if (d2 >= 250 * 250) {
      pts.push(world);
      brushPointsRef.current = pts;
    }
  }

  function brushEnd() {
    setIsBrushing(false);

    let pts = brushPointsRef.current;
    brushPointsRef.current = [];

    if (pts.length < 8) return;

    pts = decimateByDistance(pts, 300);
    pts = ensureClosedRing(pts);
    pts = simplifyRDP(pts, 400);
    pts = ensureClosedRing(pts);

    if (pts.length < 4) return;

    addPieceToActive({ id: uid("piece"), source: "brush", ring: pts });
  }

  function drawDashedLine(ctx: CanvasRenderingContext2D, a: Vec2, b: Vec2) {
    const prev = ctx.getLineDash();
    ctx.setLineDash([6, 6]);
    ctx.beginPath();
    ctx.moveTo(a.x, a.y);
    ctx.lineTo(b.x, b.y);
    ctx.stroke();
    ctx.setLineDash(prev);
  }

  // pointer + wheel events (including pan)
  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;

    let panning = false;
    let panStart: { x: number; y: number } | null = null;
    let viewStart: View | null = null;

    const isPanIntent = (e: PointerEvent) => {
      if (e.button === 1) return true; // middle
      if (e.button === 2) return true; // right
      if (spaceDown && e.button === 0) return true; // space+left
      return false;
    };

    const onPointerDown = (e: PointerEvent) => {
      canvas.setPointerCapture(e.pointerId);
      if (e.button === 2) e.preventDefault();

      const c = canvasPointFromEvent(e);
      if (!c) return;

      // pan overrides all tools
      if (isPanIntent(e)) {
        panning = true;
        panStart = { x: c.x, y: c.y };
        viewStart = { ...viewRef.current };
        return;
      }

      // must click inside plot area
      if (!isInsidePlotCanvasPoint(c)) return;

      const w = toWorld(c);

      if (tool === "bus") {
        // 2-click: A then B, then reset for next route
        if (!busA) {
          setBusA(w);
          setBusB(null);
        } else if (!busB) {
          setBusB(w);
        } else {
          setBusA(w);
          setBusB(null);
        }
        return;
      }

      if (tool === "brush") {
        brushStart(w);
      } else {
        onPolygonClick(w);
      }
    };

    const onPointerMove = (e: PointerEvent) => {
      const c = canvasPointFromEvent(e);
      if (!c) return;

      if (panning && panStart && viewStart) {
        const dx = c.x - panStart.x;
        const dy = c.y - panStart.y;
        setView({ scale: viewStart.scale, ox: viewStart.ox + dx, oy: viewStart.oy + dy });
        return;
      }

      if (tool !== "brush" || !isBrushing) return;
      if (!isInsidePlotCanvasPoint(c)) return;

      const w = toWorld(c);
      brushMove(w);
    };

    const onPointerUp = (e: PointerEvent) => {
      if (panning) {
        panning = false;
        panStart = null;
        viewStart = null;
      }

      if (tool === "brush" && isBrushing) {
        brushEnd();
      }

      try {
        canvas.releasePointerCapture(e.pointerId);
      } catch {
        // ignore
      }
    };

    const onWheel = (e: WheelEvent) => {
      e.preventDefault();

      const c = canvasPointFromEvent(e);
      if (!c) return;

      const v0 = viewRef.current;

      const delta = -e.deltaY;
      const zoomFactor = Math.exp(delta * 0.0012);
      const nextScale = Math.max(0.35, Math.min(8, v0.scale * zoomFactor));

      // keep cursor stable in BASE canvas space
      const bx0 = (c.x - v0.ox) / v0.scale;
      const by0 = (c.y - v0.oy) / v0.scale;

      const ox1 = c.x - bx0 * nextScale;
      const oy1 = c.y - by0 * nextScale;

      setView({ scale: nextScale, ox: ox1, oy: oy1 });
    };

    const onContextMenu = (e: MouseEvent) => {
      e.preventDefault();
    };

    canvas.addEventListener("pointerdown", onPointerDown);
    canvas.addEventListener("pointermove", onPointerMove);
    canvas.addEventListener("pointerup", onPointerUp);
    canvas.addEventListener("pointercancel", onPointerUp);
    canvas.addEventListener("wheel", onWheel, { passive: false });
    canvas.addEventListener("contextmenu", onContextMenu);

    return () => {
      canvas.removeEventListener("pointerdown", onPointerDown);
      canvas.removeEventListener("pointermove", onPointerMove);
      canvas.removeEventListener("pointerup", onPointerUp);
      canvas.removeEventListener("pointercancel", onPointerUp);
      canvas.removeEventListener("wheel", onWheel as any);
      canvas.removeEventListener("contextmenu", onContextMenu);
    };
  }, [tool, isBrushing, busA, busB, spaceDown, pad, plotW, plotH, toWorld]);

  // keyboard shortcuts for polygon tool
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (tool !== "polygon") return;

      if (e.key === "Enter") {
        e.preventDefault();
        polygonClose();
      } else if (e.key === "Backspace") {
        e.preventDefault();
        polygonUndo();
      } else if (e.key === "Escape") {
        e.preventDefault();
        setDraftPolygon([]);
      }
    };

    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [tool, draftPolygon]);

  // draw
  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;

    const dpr = window.devicePixelRatio || 1;
    canvas.width = Math.floor(size.w * dpr);
    canvas.height = Math.floor(size.h * dpr);
    canvas.style.width = `${size.w}px`;
    canvas.style.height = `${size.h}px`;

    const ctx = canvas.getContext("2d");
    if (!ctx) return;

    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    const W = size.w;
    const H = size.h;

    ctx.clearRect(0, 0, W, H);
    ctx.fillStyle = "#0b0b0c";
    ctx.fillRect(0, 0, W, H);

    // plot frame in VIEW space
    const v = viewRef.current;
    const x0 = pad * v.scale + v.ox;
    const y0 = pad * v.scale + v.oy;
    const w0 = plotW * v.scale;
    const h0 = plotH * v.scale;

    ctx.strokeStyle = "rgba(255,255,255,0.12)";
    ctx.lineWidth = 1;
    ctx.strokeRect(x0, y0, w0, h0);

    // base points
    if (showDeploy) {
      ctx.fillStyle = "rgba(64,200,255,0.55)";
      ctx.strokeStyle = "rgba(255,255,255,0.08)";
      for (const pair of pairs) {
        const c = toCanvas({ x: pair.deploy.x, y: pair.deploy.y });
        ctx.beginPath();
        ctx.arc(c.x, c.y, 2.0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    }

    if (showLanding) {
      ctx.fillStyle = "rgba(255,64,64,0.55)";
      ctx.strokeStyle = "rgba(255,255,255,0.08)";
      for (const pair of pairs) {
        const c = toCanvas({ x: pair.landing.x, y: pair.landing.y });
        ctx.beginPath();
        ctx.arc(c.x, c.y, 2.0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    }

    // paintings (active)
    if (activePainting) {
      for (const piece of activePainting.pieces) {
        const ring = piece.ring;
        if (ring.length < 3) continue;

        ctx.beginPath();
        const c0 = toCanvas(ring[0]);
        ctx.moveTo(c0.x, c0.y);
        for (let i = 1; i < ring.length; i++) {
          const ci = toCanvas(ring[i]);
          ctx.lineTo(ci.x, ci.y);
        }
        ctx.closePath();

        ctx.fillStyle = "rgba(255,255,255,0.06)";
        ctx.strokeStyle = "rgba(255,255,255,0.22)";
        ctx.lineWidth = 1.25;
        ctx.fill();
        ctx.stroke();
      }
    }

    // draft polygon
    if (tool === "polygon" && draftPolygon.length > 0) {
      ctx.beginPath();
      const c0 = toCanvas(draftPolygon[0]);
      ctx.moveTo(c0.x, c0.y);
      for (let i = 1; i < draftPolygon.length; i++) {
        const ci = toCanvas(draftPolygon[i]);
        ctx.lineTo(ci.x, ci.y);
      }
      ctx.strokeStyle = "rgba(255,255,255,0.55)";
      ctx.lineWidth = 2;
      ctx.stroke();

      ctx.fillStyle = "rgba(255,255,255,0.8)";
      for (const vtx of draftPolygon) {
        const c = toCanvas(vtx);
        ctx.beginPath();
        ctx.arc(c.x, c.y, 3.5, 0, Math.PI * 2);
        ctx.fill();
      }
    }

    // brush preview
    if (tool === "brush" && isBrushing && brushPointsRef.current.length > 1) {
      const pts = brushPointsRef.current;
      ctx.beginPath();
      const c0 = toCanvas(pts[0]);
      ctx.moveTo(c0.x, c0.y);
      for (let i = 1; i < pts.length; i++) {
        const ci = toCanvas(pts[i]);
        ctx.lineTo(ci.x, ci.y);
      }
      ctx.strokeStyle = "rgba(255,255,255,0.45)";
      ctx.lineWidth = 2;
      ctx.stroke();
    }

    // bus route overlay (A->B)
    if (busA) {
      const a = toCanvas(busA);
      ctx.fillStyle = "rgba(255,255,255,0.9)";
      ctx.beginPath();
      ctx.arc(a.x, a.y, 5, 0, Math.PI * 2);
      ctx.fill();
    }
    if (busA && busB) {
      const a = toCanvas(busA);
      const b = toCanvas(busB);

      ctx.strokeStyle = "rgba(255,255,255,0.35)";
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(b.x, b.y);
      ctx.stroke();

      ctx.fillStyle = "rgba(255,255,255,0.9)";
      ctx.beginPath();
      ctx.arc(b.x, b.y, 5, 0, Math.PI * 2);
      ctx.fill();
    }

    // deploy markers from landing-in-painting
    if (activePainting && showDeployMarkersFromPaint) {
      ctx.fillStyle = "rgba(64,200,255,0.95)";
      ctx.strokeStyle = "rgba(0,0,0,0.35)";
      ctx.lineWidth = 1;

      for (const m of deployMarkers) {
        const c = toCanvas(m);
        ctx.beginPath();
        ctx.arc(c.x, c.y, 4.0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      }
    }

    // best path overlay
    if (bestForBus && busA && busB) {
      const a = toCanvas(busA);
      const jump = toCanvas(bestForBus.jumpPoint);
      const dep = toCanvas(bestForBus.deploy);
      const lan = toCanvas(bestForBus.landing);

      // bus path from A to jump
      ctx.strokeStyle = "rgba(255,255,255,0.75)";
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.moveTo(a.x, a.y);
      ctx.lineTo(jump.x, jump.y);
      ctx.stroke();

      // jump marker
      ctx.fillStyle = "rgba(255,255,255,0.98)";
      ctx.strokeStyle = "rgba(0,0,0,0.35)";
      ctx.lineWidth = 1.25;
      ctx.beginPath();
      ctx.arc(jump.x, jump.y, 6.5, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();

      // jump -> deploy (dashed)
      ctx.strokeStyle = "rgba(200,200,200,0.55)";
      ctx.lineWidth = 2;
      drawDashedLine(ctx, jump, dep);

      // deploy -> landing (solid)
      ctx.strokeStyle = "rgba(64,200,255,0.80)";
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.moveTo(dep.x, dep.y);
      ctx.lineTo(lan.x, lan.y);
      ctx.stroke();

      // highlight deploy
      ctx.fillStyle = "rgba(255, 230, 120, 0.95)";
      ctx.strokeStyle = "rgba(0,0,0,0.35)";
      ctx.lineWidth = 1.25;
      ctx.beginPath();
      ctx.arc(dep.x, dep.y, 7.5, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();

      // landing highlight
      ctx.fillStyle = "rgba(255, 80, 80, 0.92)";
      ctx.beginPath();
      ctx.arc(lan.x, lan.y, 6.0, 0, Math.PI * 2);
      ctx.fill();
    }
  }, [
    pairs,
    activePainting,
    deployMarkers,
    draftPolygon,
    tool,
    isBrushing,
    showDeploy,
    showLanding,
    showDeployMarkersFromPaint,
    size.w,
    size.h,
    pad,
    plotW,
    plotH,
    busA,
    busB,
    bestForBus,
    view,
    toCanvas,
  ]);

  const activeDeployCount = activePainting ? deployMarkers.length : 0;

  return (
    <div className={styles.shell}>
      <aside className={styles.sidebar} aria-label="Map controls">
        <div className={styles.sidebarHeader}>
          <div>
            <h1 className={styles.title}>Map</h1>
            <p className={styles.subtitle}>Zoom: wheel. Pan: Space + drag / middle-mouse. Right-drag pans.</p>
          </div>

          <div className={styles.kpi}>
            <span className={styles.kpiLabel}>Active deploy markers</span>
            <span className={styles.kpiValue}>{activeDeployCount}</span>
          </div>
        </div>

        <div className={styles.group}>
          <button className={styles.btn} type="button" onClick={newPainting}>
            New painting
          </button>

          <label className={styles.field}>
            <span className={styles.label}>Painting</span>
            <select
              className={styles.select}
              value={activePaintingId ?? ""}
              onChange={(e) => setActivePaintingId(e.target.value || null)}
              aria-label="Valitse maalaus"
            >
              {paintings.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          </label>

          <div className={styles.row}>
            <button className={styles.btnSecondary} type="button" onClick={clearActivePieces} disabled={!activePainting}>
              Clear painting
            </button>
            <button
              className={styles.btnSecondary}
              type="button"
              onClick={() => {
                setBusA(null);
                setBusB(null);
              }}
            >
              Clear bus
            </button>
          </div>

          <div className={styles.row}>
            <button className={styles.btnSecondary} type="button" onClick={resetView}>
              Reset view
            </button>
            <div className={styles.badge} title="Current zoom">
              {view.scale.toFixed(2)}x
            </div>
          </div>
        </div>

        <div className={styles.group}>
          <div className={styles.groupTitle}>Tool</div>
          <div className={styles.row}>
            <button
              className={styles.btnToggle}
              type="button"
              onClick={() => setTool("polygon")}
              aria-pressed={tool === "polygon"}
            >
              Polygon
            </button>
            <button
              className={styles.btnToggle}
              type="button"
              onClick={() => setTool("brush")}
              aria-pressed={tool === "brush"}
            >
              Brush
            </button>
            <button className={styles.btnToggle} type="button" onClick={() => setTool("bus")} aria-pressed={tool === "bus"}>
              Bus
            </button>
          </div>

          {tool === "polygon" ? (
            <div className={styles.rowWrap}>
              <button className={styles.btnSecondary} type="button" onClick={polygonUndo} disabled={draftPolygon.length === 0}>
                Undo (Backspace)
              </button>
              <button className={styles.btn} type="button" onClick={polygonClose} disabled={draftPolygon.length < 3}>
                Close (Enter)
              </button>
              <button
                className={styles.btnSecondary}
                type="button"
                onClick={() => setDraftPolygon([])}
                disabled={draftPolygon.length === 0}
              >
                Cancel (Esc)
              </button>
            </div>
          ) : tool === "brush" ? (
            <p className={styles.help}>Brush: hold mouse down and draw. Release to commit piece.</p>
          ) : (
            <p className={styles.help}>Bus: click start then end. Overlay shows jump point + best route.</p>
          )}

          {bestForBus ? (
            <div className={styles.kpiInline}>
              <div>
                <span className={styles.kpiLabel}>ETA</span>
                <span className={styles.kpiValue}>{bestForBus.etaSec.toFixed(2)}s</span>
              </div>
              <div className={styles.kpiFine}>
                bus {bestForBus.timeBusSec.toFixed(2)}s + drop {bestForBus.timeDropSec.toFixed(2)}s + glide{" "}
                {bestForBus.timeGlideSec.toFixed(2)}s
              </div>
              <div className={styles.kpiFine}>route offset: {bestForBus.distanceToRoute.toFixed(0)} units</div>
            </div>
          ) : (
            <p className={styles.help}>
              No best path found. Check:
              <br />• Active deploy markers &gt; 0 (paint must include landing points)
              <br />• Bus A and B set (two left-clicks inside the plot)
              <br />• If using route filter, set maxRouteOffset = 0 to disable
            </p>
          )}
        </div>

        <div className={styles.group}>
          <div className={styles.groupTitle}>Visibility</div>

          <label className={styles.check}>
            <input type="checkbox" checked={showDeploy} onChange={(e) => setShowDeploy(e.target.checked)} />
            <span>Show deploy</span>
          </label>

          <label className={styles.check}>
            <input type="checkbox" checked={showLanding} onChange={(e) => setShowLanding(e.target.checked)} />
            <span>Show landing</span>
          </label>

          <label className={styles.check}>
            <input
              type="checkbox"
              checked={showDeployMarkersFromPaint}
              onChange={(e) => setShowDeployMarkersFromPaint(e.target.checked)}
            />
            <span>Show deploy markers (landing in painting)</span>
          </label>
        </div>

        <div className={styles.group}>
          <div className={styles.groupTitle}>Movement params</div>

          <label className={styles.field}>
            <span className={styles.label}>vBus (units/s)</span>
            <input
              className={styles.input}
              type="number"
              value={vBus}
              onChange={(e) => setVBus(Number(e.target.value))}
              step={1}
              min={1}
            />
          </label>

          <label className={styles.field}>
            <span className={styles.label}>vDrop (units/s) — jump → deploy</span>
            <input
              className={styles.input}
              type="number"
              value={vDrop}
              onChange={(e) => setVDrop(Number(e.target.value))}
              step={1}
              min={1}
            />
          </label>

          <label className={styles.field}>
            <span className={styles.label}>vGlide (units/s)</span>
            <input
              className={styles.input}
              type="number"
              value={vGlide}
              onChange={(e) => setVGlide(Number(e.target.value))}
              step={1}
              min={1}
            />
          </label>

          <label className={styles.field}>
            <span className={styles.label}>maxRouteOffset (units) — 0 disables filter</span>
            <input
              className={styles.input}
              type="number"
              value={maxRouteOffset}
              onChange={(e) => setMaxRouteOffset(Number(e.target.value))}
              step={50}
              min={0}
            />
          </label>
        </div>

        <div className={styles.footerHint}>
          Polygon: click points → Enter closes. Backspace undo. Esc cancel.
          <br />
          Bus: Tool=Bus, left click start & end inside plot.
        </div>
      </aside>

      <section className={styles.stage} aria-label="Map canvas area">
        <div ref={wrapRef} className={styles.canvasWrap}>
          <canvas ref={canvasRef} className={styles.canvas} role="img" aria-label="Map editor canvas" />
        </div>
      </section>
    </div>
  );
}
