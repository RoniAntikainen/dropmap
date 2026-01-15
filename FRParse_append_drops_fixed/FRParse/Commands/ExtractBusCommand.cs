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

public static class ExtractBusCommand
{
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay") ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");
        var outFile = ReflectionUtil.GetArg(args, "--out") ?? "bus_candidates_points.json";
        var mode = ReflectionUtil.GetParseMode(args);

        Console.WriteLine("Luetaan replay: " + replayPath);
        Console.WriteLine("ParseMode: " + mode);

        var replay = ReplayLoader.ReadReplayOrThrow(replayPath, mode);
        Console.WriteLine("Replay ladattu.");

        const int KeepTop = 40;
        var best = new List<Candidate>();
        int scannedMembers = 0;

        GraphWalker.Walk(
            root: replay,
            maxDepth: 26,
            maxObjects: 950_000,
            onObject: (path, obj) =>
            {
                foreach (var (memberName, val) in GraphWalker.EnumerateMembers(obj))
                {
                    if (val is null || val is string) continue;
                    scannedMembers++;

                    if (!Geometry.TryExtractPath(val, out var points, out var kind))
                        continue;

                    var stats = Geometry.ComputeStats(points);

                    bool looksLikeFlight =
                        (stats.SpanX + stats.SpanY) > 80_000 &&
                        stats.AvgZ > 1_500;

                    double score =
                        (stats.SpanX + stats.SpanY) / 1000.0 +
                        stats.AvgZ / 1000.0 +
                        Math.Min(points.Count, 2000) / 200.0;

                    if (!looksLikeFlight) score *= 0.35;

                    var cnd = new Candidate
                    {
                        Path = $"{path}.{memberName}",
                        ValueType = val.GetType().FullName ?? val.GetType().Name,
                        Kind = kind,
                        PointCount = points.Count,
                        Score = score,
                        SpanX = stats.SpanX,
                        SpanY = stats.SpanY,
                        SpanZ = stats.SpanZ,
                        AvgZ = stats.AvgZ,
                        MinZ = stats.MinZ,
                        MaxZ = stats.MaxZ,
                        FirstPoints = points.Take(8).ToList(),
                        Points = points
                    };

                    best.Add(cnd);
                    best = best.OrderByDescending(x => x.Score).Take(KeepTop).ToList();

                    if (best.Count >= 15 && best.Count(x => x.Score > 150) >= 5)
                        return false;
                }

                return true;
            });

        foreach (var c in best)
            if (c.Points.Count > 5000) c.Points = c.Points.Take(5000).ToList();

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
        return 0;
    }
}
