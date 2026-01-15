using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using FRParse.Utils;

namespace FRParse.Commands;

/// <summary>
/// Hakee landing_index.json -indeksistä targetin lähellä olevat landing-solut ja
/// tulostaa niihin liittyvät parhaat deploy-solut ("missä autoglider").
///
/// Käyttö:
///   dotnet run -- query-landing --index landing_index.json --targetX <x> --targetY <y>
///              [--radius 1000] [--top 15] [--topDeploy 6]
///
/// Aliakset:
///   --in == --index
///   --topLand == --top
///   --topDep == --topDeploy
/// </summary>
public static class QueryLandingCommand
{
    public static int Run(string[] args)
    {
        // Aliakset
        var indexFile = ReflectionUtil.GetArg(args, "--index")
            ?? ReflectionUtil.GetArg(args, "--in")
            ?? throw new ArgumentException("Puuttuu: --index <landing_index.json>");

        if (!File.Exists(indexFile))
            throw new FileNotFoundException("Tiedostoa ei löydy: " + indexFile);

        var targetXStr = ReflectionUtil.GetArg(args, "--targetX") ?? throw new ArgumentException("Puuttuu: --targetX");
        var targetYStr = ReflectionUtil.GetArg(args, "--targetY") ?? throw new ArgumentException("Puuttuu: --targetY");

        var targetX = double.Parse(targetXStr, CultureInfo.InvariantCulture);
        var targetY = double.Parse(targetYStr, CultureInfo.InvariantCulture);

        double radius = TryParseDouble(ReflectionUtil.GetArg(args, "--radius")) ?? 1000.0;

        int top = int.TryParse(ReflectionUtil.GetArg(args, "--top") ?? ReflectionUtil.GetArg(args, "--topLand"), out var t)
            ? Math.Clamp(t, 1, 200)
            : 15;

        int topDeploy = int.TryParse(ReflectionUtil.GetArg(args, "--topDeploy") ?? ReflectionUtil.GetArg(args, "--topDep"), out var td)
            ? Math.Clamp(td, 1, 50)
            : 6;

        using var doc = JsonDocument.Parse(File.ReadAllText(indexFile));
        var root = doc.RootElement;

        // Schema: kind, cell, cellDeploy, landingCells{ "cx:cy": {...} }
        var cell = root.TryGetProperty("cell", out var cellEl) ? cellEl.GetDouble() : 500.0;

        // TUE molemmat: landingCells (oikea) tai cells (vanha nimi)
        JsonElement cellsEl;
        if (root.TryGetProperty("landingCells", out var lcEl) && lcEl.ValueKind == JsonValueKind.Object)
            cellsEl = lcEl;
        else if (root.TryGetProperty("cells", out var cEl) && cEl.ValueKind == JsonValueKind.Object)
            cellsEl = cEl;
        else
            throw new Exception("landing_index.json: avainta 'landingCells' (tai 'cells') ei löydy tai se ei ole object.");

        int tcx = CellOf(targetX, cell);
        int tcy = CellOf(targetY, cell);
        int cr = (int)Math.Ceiling(radius / cell);

        var found = new List<(LandingCell cell, double dist)>(256);

        double nearest = double.PositiveInfinity;
        LandingCell? nearestCell = null;

        foreach (var prop in cellsEl.EnumerateObject())
        {
            // key = "cx:cy"
            if (!TryParseKey(prop.Name, out var cx, out var cy))
                continue;

            // nopea bounding-box suodatus cell-koordinaateilla
            if (Math.Abs(cx - tcx) > cr || Math.Abs(cy - tcy) > cr)
                continue;

            var lc = LandingCell.FromJsonKeyed(prop.Name, prop.Value);
            var d = Dist2D(lc.LandAvgX, lc.LandAvgY, targetX, targetY);

            if (d < nearest) { nearest = d; nearestCell = lc; }

            if (d > radius) continue;
            found.Add((lc, d));
        }

        found = found
            .OrderBy(x => x.dist)
            .ThenByDescending(x => x.cell.Count)
            .Take(top)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"LANDING QUERY TOP {top} — {Path.GetFullPath(indexFile)}");
        sb.AppendLine($"Target: ({Fmt(targetX)},{Fmt(targetY)})  radius={Fmt(radius)}  cell={Fmt(cell)}");
        sb.AppendLine(new string('=', 140));
        sb.AppendLine("rk | landDist | landCount | landingKey | landingAvg(x,y,z) -> topDeploy(avg x,y,z ; count)");
        sb.AppendLine(new string('-', 140));

        if (found.Count == 0)
        {
            sb.AppendLine("(Ei osumia annetulla radiuksella.)");
            if (double.IsFinite(nearest) && nearestCell != null)
            {
                sb.AppendLine($"Lähin landing-solun keskipiste targetiin: {Fmt(nearest)} (key={nearestCell.Key}, avg={Fmt(nearestCell.LandAvgX)},{Fmt(nearestCell.LandAvgY)},{Fmt(nearestCell.LandAvgZ)})");
                sb.AppendLine("Vinkki: kasvata --radius (esim 50000) varmistaaksesi että indeksissä on mitään lähellä targetia yhdellä replayllä.");
            }

            Console.WriteLine(sb.ToString());
            return 0;
        }

        for (int i = 0; i < found.Count; i++)
        {
            var lc = found[i].cell;
            var landDist = found[i].dist;

            var deploys = lc.DeployCells
                .Select(d => new
                {
                    d.Key,
                    d.Count,
                    d.AvgX,
                    d.AvgY,
                    d.AvgZ,
                    DeployDist = Dist2D(d.AvgX, d.AvgY, lc.LandAvgX, lc.LandAvgY)
                })
                .OrderByDescending(d => d.Count)
                .ThenBy(d => d.DeployDist)
                .Take(topDeploy)
                .ToList();

            var deployStr = deploys.Count == 0
                ? "(ei deployCells)"
                : string.Join(" | ", deploys.Select(d => $"{Fmt(d.AvgX)},{Fmt(d.AvgY)},{Fmt(d.AvgZ)} ; {d.Count}"));

            sb.AppendLine($"{i + 1,2} | {Fmt(landDist),8} | {lc.Count,9} | {lc.Key,10} | {Fmt(lc.LandAvgX)},{Fmt(lc.LandAvgY)},{Fmt(lc.LandAvgZ)} -> {deployStr}");
        }

        Console.WriteLine(sb.ToString());
        return 0;
    }

    private static int CellOf(double v, double cell)
        => (int)Math.Floor(v / cell);

    private static bool TryParseKey(string key, out int cx, out int cy)
    {
        cx = 0;
        cy = 0;
        var parts = key.Split(':');
        if (parts.Length != 2) return false;
        return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out cx)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cy);
    }

    private static double Dist2D(double ax, double ay, double bx, double by)
    {
        var dx = ax - bx;
        var dy = ay - by;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static string Fmt(double d) => double.IsFinite(d)
        ? Math.Round(d).ToString(CultureInfo.InvariantCulture)
        : d.ToString(CultureInfo.InvariantCulture);

    private static double? TryParseDouble(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private sealed class LandingCell
    {
        public string Key { get; init; } = "";
        public int Count { get; init; }
        public double LandAvgX { get; init; }
        public double LandAvgY { get; init; }
        public double LandAvgZ { get; init; }
        public List<DeployCell> DeployCells { get; init; } = new();

        public static LandingCell FromJsonKeyed(string key, JsonElement el)
        {
            var count = el.TryGetProperty("count", out var c) ? c.GetInt32() : 0;

            // Schema v1: avgX/avgY/avgZ suoraan landing-cellissä
            var lx = el.TryGetProperty("avgX", out var ax) ? ax.GetDouble() : 0.0;
            var ly = el.TryGetProperty("avgY", out var ay) ? ay.GetDouble() : 0.0;
            var lz = el.TryGetProperty("avgZ", out var az) ? az.GetDouble() : 0.0;

            var deployCells = new List<DeployCell>();
            if (el.TryGetProperty("deployCells", out var dc) && dc.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in dc.EnumerateArray())
                {
                    deployCells.Add(new DeployCell
                    {
                        Key = d.TryGetProperty("key", out var k) ? (k.GetString() ?? "") : "",
                        Count = d.TryGetProperty("count", out var cc) ? cc.GetInt32() : 0,
                        AvgX = d.TryGetProperty("avgX", out var dx) ? dx.GetDouble() : 0.0,
                        AvgY = d.TryGetProperty("avgY", out var dy) ? dy.GetDouble() : 0.0,
                        AvgZ = d.TryGetProperty("avgZ", out var dz) ? dz.GetDouble() : 0.0,
                    });
                }
            }

            return new LandingCell
            {
                Key = key,
                Count = count,
                LandAvgX = lx,
                LandAvgY = ly,
                LandAvgZ = lz,
                DeployCells = deployCells
            };
        }
    }

    private sealed class DeployCell
    {
        public string Key { get; init; } = "";
        public int Count { get; init; }
        public double AvgX { get; init; }
        public double AvgY { get; init; }
        public double AvgZ { get; init; }
    }
}
