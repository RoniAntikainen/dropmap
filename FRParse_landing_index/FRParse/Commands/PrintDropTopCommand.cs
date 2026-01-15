using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FRParse.Utils;

namespace FRParse.Commands;

public static class PrintDropTopCommand
{
    public static int Run(string[] args)
    {
        var inFile = ReflectionUtil.GetArg(args, "--in") ?? "drop_summary.json";
        var topStr = ReflectionUtil.GetArg(args, "--top") ?? "15";

        if (!int.TryParse(topStr, out var topN) || topN <= 0) topN = 15;

        var full = Path.GetFullPath(inFile);
        if (!File.Exists(full))
            throw new FileNotFoundException("Input tiedostoa ei löydy: " + full);

        using var doc = JsonDocument.Parse(File.ReadAllText(full));
        var root = doc.RootElement;

        if (!root.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            throw new Exception("drop_summary.json ei sisällä 'results' arrayta.");

        var rows = new List<Row>();

        foreach (var r in results.EnumerateArray())
        {
            int playerIndex = r.GetProperty("playerIndex").GetInt32();

            double? d2 = null;
            if (r.TryGetProperty("deployToLanding2D", out var d2el) && d2el.ValueKind == JsonValueKind.Number)
                d2 = d2el.GetDouble();

            if (d2 is null) continue;

            var deploy = TryGetPoint(r, "deploy");
            var landing = TryGetPoint(r, "landing");
            var end = TryGetPoint(r, "end");

            int deployIndex =
                r.TryGetProperty("deployIndex", out var di) && di.ValueKind == JsonValueKind.Number
                    ? di.GetInt32()
                    : -1;

            int landingIndex =
                r.TryGetProperty("landingIndex", out var li) && li.ValueKind == JsonValueKind.Number
                    ? li.GetInt32()
                    : -1;

            double dropZ =
                r.TryGetProperty("dropZ", out var dz) && dz.ValueKind == JsonValueKind.Number
                    ? dz.GetDouble()
                    : 0;

            rows.Add(new Row
            {
                PlayerIndex = playerIndex,
                DeployIndex = deployIndex,
                LandingIndex = landingIndex,
                DropZ = dropZ,
                Dist2D = d2.Value,
                Deploy = deploy,
                Landing = landing ?? end
            });
        }

        // TÄRKEÄ: ToList() kutsutaan (ei ToList ilman sulkeita -> method group -virhe)
        var top = rows
            .OrderByDescending(x => x.Dist2D)
            .Take(topN)
            .ToList();

        Console.WriteLine();
        Console.WriteLine($"TOP {top.Count} deploy->landing (2D) — {full}");
        Console.WriteLine("=========================================================");
        Console.WriteLine("rk | player | d2     | dropZ   | deployIdx -> landIdx | deploy(x,y,z) -> landing(x,y,z)");
        Console.WriteLine("---------------------------------------------------------");

        int rank = 1;
        foreach (var row in top)
        {
            string deployStr = row.Deploy.HasValue
                ? $"{row.Deploy.Value.x:0},{row.Deploy.Value.y:0},{row.Deploy.Value.z:0}"
                : "null";

            string landStr = row.Landing.HasValue
                ? $"{row.Landing.Value.x:0},{row.Landing.Value.y:0},{row.Landing.Value.z:0}"
                : "null";

            Console.WriteLine(
                $"{rank,2} | {row.PlayerIndex,6} | {row.Dist2D,6:0} | {row.DropZ,6:0} | " +
                $"{row.DeployIndex,8} -> {row.LandingIndex,7} | {deployStr} -> {landStr}"
            );

            rank++;
        }

        Console.WriteLine();
        return 0;
    }

    static (double x, double y, double z)? TryGetPoint(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var p)) return null;
        if (p.ValueKind != JsonValueKind.Object) return null;

        if (!p.TryGetProperty("x", out var xel) || xel.ValueKind != JsonValueKind.Number) return null;
        if (!p.TryGetProperty("y", out var yel) || yel.ValueKind != JsonValueKind.Number) return null;
        if (!p.TryGetProperty("z", out var zel) || zel.ValueKind != JsonValueKind.Number) return null;

        return (xel.GetDouble(), yel.GetDouble(), zel.GetDouble());
    }

    sealed class Row
    {
        public int PlayerIndex;
        public int DeployIndex;
        public int LandingIndex;
        public double DropZ;
        public double Dist2D;
        public (double x, double y, double z)? Deploy;
        public (double x, double y, double z)? Landing;
    }
}
