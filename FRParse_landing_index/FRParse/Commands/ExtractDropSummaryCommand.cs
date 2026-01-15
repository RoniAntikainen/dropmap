using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using FRParse.Replay;
using FRParse.Utils;

namespace FRParse.Commands;

public static class ExtractDropSummaryCommand
{
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay")
            ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");

        var outFile = ReflectionUtil.GetArg(args, "--out") ?? "drop_summary.json";
        var mode = ReflectionUtil.GetParseMode(args);

        Console.WriteLine("Luetaan replay: " + replayPath);
        Console.WriteLine("ParseMode: " + mode);

        var replay = ReplayLoader.ReadReplayOrThrow(replayPath, mode);
        Console.WriteLine("Replay ladattu.");

        if (!ReflectionUtil.TryGetObjMember(replay, "PlayerData", out var pdObj) || pdObj is not IEnumerable pdEnum)
            throw new Exception("Replaystä ei löytynyt PlayerData (tai se ei ole IEnumerable).");

        var results = new List<object>();

        int playerIndex = 0;
        foreach (var player in pdEnum)
        {
            try
            {
                if (player is null) { playerIndex++; continue; }

                if (!ReflectionUtil.TryGetObjMember(player, "Locations", out var locObj) || locObj is not IEnumerable locEnum)
                {
                    playerIndex++;
                    continue;
                }

                // --- Poimi XYZ-pisteet Locationsista ---
                var pts = new List<Dictionary<string, double>>();
                int i = 0;

                foreach (var item in locEnum)
                {
                    if (item is null || item is string) continue;

                    if (Geometry.TryExtractXYZDeep(item, maxDepth: 4, out var x, out var y, out var z))
                        pts.Add(new Dictionary<string, double> { ["x"] = x, ["y"] = y, ["z"] = z });

                    if (++i >= 20000) break;
                }

                if (pts.Count < 40) { playerIndex++; continue; }

                // 1) Siivoa epärealistiset hypyt (teleport/spectate/streaming)
                pts = TrimByUnrealisticJumps(pts);
                if (pts.Count < 25) { playerIndex++; continue; }

                var stats = Geometry.ComputeStats(pts);

                var start = pts.First();
                var end = pts.Last();

                var startZ = start["z"];
                var endZ = end["z"];
                var dropZ = startZ - endZ;

                if (dropZ < 500) { playerIndex++; continue; }

                // 2) Deploy (autoglider)
                int deployIdx = Geometry.DetectDeployIndex(pts);
                var deploy = (deployIdx >= 0 && deployIdx < pts.Count) ? pts[deployIdx] : null;

                // 3) Landing (aina deployn jälkeen)
                int landingIdx = DetectLandingIndexRobust(pts, deployIdx);

                // Snap: vain eteenpäin, ei ikinä ennen deployta / ennen landingIdx:tä
                if (landingIdx >= 0 && landingIdx < pts.Count)
                    landingIdx = SnapLandingToSettleForwardOnly(pts, landingIdx, minIndex: Math.Max(deployIdx + 1, landingIdx));

                var landing = (landingIdx >= 0 && landingIdx < pts.Count) ? pts[landingIdx] : end;

                double? d2DeployToLand = (deploy != null && landing != null) ? Dist2D(deploy, landing) : null;
                double? d3DeployToLand = (deploy != null && landing != null) ? Dist3D(deploy, landing) : null;

                results.Add(new
                {
                    playerIndex,
                    path = $"$.PlayerData[{playerIndex}].Locations",
                    points = pts.Count,

                    start,
                    end,

                    deployIndex = deployIdx,
                    deploy,

                    landingIndex = landingIdx,
                    landing,

                    startZ,
                    endZ,
                    dropZ,

                    spanX = stats.SpanX,
                    spanY = stats.SpanY,
                    spanZ = stats.SpanZ,
                    avgZ = stats.AvgZ,
                    minZ = stats.MinZ,
                    maxZ = stats.MaxZ,

                    deployToLanding2D = d2DeployToLand,
                    deployToLanding3D = d3DeployToLand
                });

                playerIndex++;
            }
            catch
            {
                playerIndex++;
            }
        }

        var fullOut = Path.GetFullPath(outFile);
        File.WriteAllText(fullOut, JsonSerializer.Serialize(new
        {
            parseMode = mode.ToString(),
            players = results.Count,
            results
        }, JsonOpts));

        Console.WriteLine("Valmis.");
        Console.WriteLine("Players: " + results.Count);
        Console.WriteLine("Tiedosto: " + fullOut);

        return 0;
    }

    // ---------- distances ----------
    static double Dist2D(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        var dx = a["x"] - b["x"];
        var dy = a["y"] - b["y"];
        return Math.Sqrt(dx * dx + dy * dy);
    }

    static double Dist3D(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        var dx = a["x"] - b["x"];
        var dy = a["y"] - b["y"];
        var dz = a["z"] - b["z"];
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    // ---------- anti-teleport / anti-spectate ----------
    static List<Dictionary<string, double>> TrimByUnrealisticJumps(List<Dictionary<string, double>> pts)
    {
        const double maxStep2D = 9000.0;
        const double maxStep3D = 12000.0;

        int cut = -1;

        for (int i = 1; i < pts.Count; i++)
        {
            var a = pts[i - 1];
            var b = pts[i];

            var dx = b["x"] - a["x"];
            var dy = b["y"] - a["y"];
            var dz = b["z"] - a["z"];

            var d2 = Math.Sqrt(dx * dx + dy * dy);
            var d3 = Math.Sqrt(dx * dx + dy * dy + dz * dz);

            if (d2 > maxStep2D || d3 > maxStep3D)
            {
                cut = i;
                break;
            }
        }

        if (cut >= 20)
            return pts.Take(cut).ToList();

        return pts;
    }

    // ---------- landing detection ----------
    static int DetectLandingIndexRobust(List<Dictionary<string, double>> pts, int deployIdx)
    {
        if (pts.Count < 15) return -1;

        int start = deployIdx >= 0 ? deployIdx : (int)(pts.Count * 0.2);
        start = Math.Clamp(start, 0, pts.Count - 2);

        // pakota ettei landing==deploy; landingin pitää olla deployn jälkeen
        int minLanding = Math.Min(start + 8, pts.Count - 2);
        if (minLanding >= pts.Count - 1)
            minLanding = Math.Min(start + 1, pts.Count - 2);

        // (A) stabiili ikkuna
        int a = DetectLandingStableWindow(pts, minLanding);
        if (a >= 0) return a;

        // (B) putoamisen loppu
        int b = DetectLandingByEndOfDescent(pts, minLanding);
        if (b >= 0) return b;

        // (C) fallback: paikallinen minZ deployn jälkeen (aina palauttaa indeksin)
        return DetectLandingByLocalMinZ(pts, minLanding);
    }

    static int DetectLandingStableWindow(List<Dictionary<string, double>> pts, int start)
    {
        const int window = 16;
        const double dzAbsMax = 12.0;
        const double step2DMax = 260.0;
        const int minStableHits = 11;

        if (pts.Count < start + window + 2) return -1;

        int end = Math.Min(pts.Count - window - 2, start + 6000);
        if (end <= start) return -1;

        for (int i = start; i <= end; i++)
        {
            int stable = 0;

            for (int k = 0; k < window; k++)
            {
                var a = pts[i + k];
                var b = pts[i + k + 1];

                var dz = b["z"] - a["z"];
                if (Math.Abs(dz) > dzAbsMax) continue;

                var dx = b["x"] - a["x"];
                var dy = b["y"] - a["y"];
                var d2 = Math.Sqrt(dx * dx + dy * dy);

                if (d2 > step2DMax) continue;

                stable++;
            }

            if (stable >= minStableHits)
                return i;
        }

        return -1;
    }

    static int DetectLandingByEndOfDescent(List<Dictionary<string, double>> pts, int start)
    {
        const int window = 16;
        const double fallingDzMax = -25.0;
        const int maxFallingAllowed = 3;

        if (pts.Count < start + window + 2) return -1;

        int end = Math.Min(pts.Count - window - 2, start + 8000);
        if (end <= start) return -1;

        for (int i = start; i <= end; i++)
        {
            int falling = 0;

            for (int k = 0; k < window; k++)
            {
                var z0 = pts[i + k]["z"];
                var z1 = pts[i + k + 1]["z"];
                var dz = z1 - z0;

                if (dz < fallingDzMax) falling++;
                if (falling > maxFallingAllowed) break;
            }

            if (falling <= maxFallingAllowed)
                return i;
        }

        return -1;
    }

    static int DetectLandingByLocalMinZ(List<Dictionary<string, double>> pts, int start)
    {
        start = Math.Clamp(start, 0, pts.Count - 1);

        int end = Math.Min(pts.Count - 1, start + 9000);
        if (end <= start) return start;

        int bestIdx = start;
        double bestZ = pts[start]["z"];

        for (int i = start + 1; i <= end; i++)
        {
            var z = pts[i]["z"];
            if (z < bestZ)
            {
                bestZ = z;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    // ---------- landing snap (FORWARD ONLY, never before deploy/landing) ----------
    static int SnapLandingToSettleForwardOnly(List<Dictionary<string, double>> pts, int idx, int minIndex)
    {
        const int radius = 35;
        const double step2DMax = 180.0;
        const double dzAbsMax = 20.0;

        idx = Math.Clamp(idx, 0, pts.Count - 2);
        minIndex = Math.Clamp(minIndex, 0, pts.Count - 2);

        int start = Math.Max(idx, minIndex);
        int end = Math.Min(pts.Count - 2, start + radius);

        for (int i = start; i <= end; i++)
        {
            var a = pts[i];
            var b = pts[i + 1];

            var dx = b["x"] - a["x"];
            var dy = b["y"] - a["y"];
            var dz = b["z"] - a["z"];

            var d2 = Math.Sqrt(dx * dx + dy * dy);

            if (d2 <= step2DMax && Math.Abs(dz) <= dzAbsMax)
                return i;
        }

        // jos ei löytynyt, älä riko indeksejä
        return idx;
    }
}
