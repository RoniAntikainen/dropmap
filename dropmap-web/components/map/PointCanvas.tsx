"use client";

import { useEffect, useMemo, useRef } from "react";

type LandingPoint = {
  key: string;
  count: number;
  x: number;
  y: number;
};

export default function PointCanvas({
  points,
  width = 900,
  height = 700,
}: {
  points: LandingPoint[];
  width?: number;
  height?: number;
}) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  const bounds = useMemo(() => {
    let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
    for (const p of points) {
      if (p.x < minX) minX = p.x;
      if (p.x > maxX) maxX = p.x;
      if (p.y < minY) minY = p.y;
      if (p.y > maxY) maxY = p.y;
    }
    if (!Number.isFinite(minX)) {
      minX = 0; maxX = 1; minY = 0; maxY = 1;
    }
    return { minX, maxX, minY, maxY };
  }, [points]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;

    const dpr = window.devicePixelRatio || 1;
    canvas.width = Math.floor(width * dpr);
    canvas.height = Math.floor(height * dpr);
    canvas.style.width = `${width}px`;
    canvas.style.height = `${height}px`;

    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    // Clear
    ctx.clearRect(0, 0, width, height);

    // Background (very subtle)
    ctx.fillStyle = "#0b0b0c";
    ctx.fillRect(0, 0, width, height);

    const pad = 24;
    const plotW = width - pad * 2;
    const plotH = height - pad * 2;

    // Axes frame
    ctx.strokeStyle = "rgba(255,255,255,0.12)";
    ctx.lineWidth = 1;
    ctx.strokeRect(pad, pad, plotW, plotH);

    const { minX, maxX, minY, maxY } = bounds;
    const dx = maxX - minX || 1;
    const dy = maxY - minY || 1;

    const toCanvasX = (x: number) => pad + ((x - minX) / dx) * plotW;
    // Y-akseli yleensä ylös, canvas alas -> käännetään
    const toCanvasY = (y: number) => pad + (1 - (y - minY) / dy) * plotH;

    // Draw points
    for (const p of points) {
      const cx = toCanvasX(p.x);
      const cy = toCanvasY(p.y);

      // radius by count (min 2, max 8)
      const r = Math.max(2, Math.min(8, 2 + p.count * 1.5));

      ctx.beginPath();
      ctx.arc(cx, cy, r, 0, Math.PI * 2);
      ctx.fillStyle = "rgba(255, 64, 64, 0.85)";
      ctx.fill();

      ctx.strokeStyle = "rgba(255,255,255,0.15)";
      ctx.stroke();
    }
  }, [points, width, height, bounds]);

  return <canvas ref={canvasRef} aria-label="Landing points canvas" role="img" />;
}
