using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FRParse.Models;
using FRParse.Replay;
using FRParse.Utils;

namespace FRParse.Commands;

public static class ExtractDropCommand
{
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay") ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");
        var outFile = ReflectionUtil.GetArg(args, "--out") ?? "drop_candidates.json";
        var mode = ReflectionUtil.GetParseMode(args);

        Console.WriteLine("Luetaan replay: " + replayPath);
        Console.WriteLine("ParseMode: " + mode);

        var replay = ReplayLoader.ReadReplayOrThrow(replayPath, mode);
        Console.WriteLine("Replay ladattu.");

        const int KeepTop = 140;
        const int MaxPts = 15000;

        var best = new List<DropCandidate>();
        int scannedMembers = 0;

        GraphWalker.Walk(
            root: replay,
            maxDepth: 32,
            maxObjects: 1_400_000,
            onObject: (path, obj) =>
            {
                foreach (var (memberName, val) in GraphWalker.EnumerateMembers(obj))
                {
                    if (val is null || val is string) continue;

                    scannedMembers++;

                    if (!Geometry.TryExtractPath(val, out var points, out var kind))
                        continue;

                    if (points.Count < 20) continue;
                    if (points.Count > MaxPts) points = points.Take(MaxPts).ToList();

                    var stats = Geometry.ComputeStats(points);

                    var start = points.First();
                    var end = points.Last();

                    double startZ = start["z"];
                    double endZ = end["z"];
                    double dropZ = startZ - endZ;

                    bool looksLikeDescent =
                        dropZ > 200 &&
                        startZ > endZ + 80 &&
                        (stats.SpanX + stats.SpanY) > 500;

                    if (!looksLikeDescent) continue;
                    if (stats.MaxZ < 50 && dropZ < 500) continue;

                    int deployIdx = Geometry.DetectDeployIndex(points);

                    var cnd = new DropCandidate
                    {
                        Path = $"{path}.{memberName}",
                        ValueType = val.GetType().FullName ?? val.GetType().Name,
                        Kind = kind,
                        PointCount = points.Count,
                        Start = start,
                        End = end,
                        StartZ = startZ,
                        EndZ = endZ,
                        DropZ = dropZ,
                        SpanX = stats.SpanX,
                        SpanY = stats.SpanY,
                        SpanZ = stats.SpanZ,
                        AvgZ = stats.AvgZ,
                        MinZ = stats.MinZ,
                        MaxZ = stats.MaxZ,
                        DeployIndex = deployIdx,
                        Deploy = (deployIdx >= 0 && deployIdx < points.Count) ? points[deployIdx] : null,
                        Points = points
                    };

                    double score =
                        (dropZ / 1000.0) +
                        ((stats.SpanX + stats.SpanY) / 20000.0) +
                        (Math.Min(points.Count, 3000) / 600.0);

                    if (deployIdx > 5 && deployIdx < points.Count - 5) score += 2.0;
                    if (stats.AvgZ > 500) score += 1.0;

                    cnd.Score = score;

                    best.Add(cnd);
                    best = best.OrderByDescending(x => x.Score).Take(KeepTop).ToList();

                    if (best.Count >= 50 && best.Count(x => x.Score > 6) >= 12)
                        return false;
                }

                return true;
            });

        foreach (var c in best)
            if (c.Points.Count > 4000) c.Points = c.Points.Take(4000).ToList();

        var fullOut = Path.GetFullPath(outFile);
        File.WriteAllText(fullOut, JsonSerializer.Serialize(new
        {
            parseMode = mode.ToString(),
            scannedMembers,
            candidates = best.OrderByDescending(x => x.Score).Select(x => x.ToDto()).ToList()
        }, JsonOpts), Encoding.UTF8);

        Console.WriteLine("Valmis.");
        Console.WriteLine("Candidates: " + best.Count);
        Console.WriteLine("Tiedosto: " + fullOut);

        if (best.Count > 0)
        {
            var top = best.OrderByDescending(x => x.Score).First();
            Console.WriteLine("Top candidate:");
            Console.WriteLine("  " + top.Path);
            Console.WriteLine($"  points={top.PointCount} score={top.Score:F2}");
            Console.WriteLine($"  startZ={top.StartZ:F1} endZ={top.EndZ:F1} dropZ={top.DropZ:F1}");
            Console.WriteLine($"  deployIndex={top.DeployIndex}");
        }

        return 0;
    }
}
