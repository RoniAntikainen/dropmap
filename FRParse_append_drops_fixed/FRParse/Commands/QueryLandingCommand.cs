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
///   dotnet run -- query-landing --index landing_index.json --targetX <x> --targetY <y> [--radius 1000] [--top 15]
///
/// Huom: Tämä on "indeksi-haku" isoille dataseteille. Tuloste on aggregoitu (keskiarvot + count),
/// ei yksittäisiä reittejä.
/// </summary>
public static class QueryLandingCommand
{
    public static int Run(string[] args)
    {
        // hyväksy sekä --index että --in (user-friendly)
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
        // hyväksy myös --topLand / --topDep (vanha CLI)
        var topArg = ReflectionUtil.GetArg(args, "--top") ?? ReflectionUtil.GetArg(args, "--topLand");
        var topDeployArg = ReflectionUtil.GetArg(args, "--topDeploy") ?? ReflectionUtil.GetArg(args, "--topDep");

        int top = int.TryParse(topArg, out var t) ? Math.Clamp(t, 1, 200) : 15;
        int topDeploy = int.TryParse(topDeployArg, out var td) ? Math.Clamp(td, 1, 50) : 6;

        using var doc = JsonDocument.Parse(File.ReadAllText(indexFile));
        var root = doc.RootElement;

        var cell = root.GetProperty("cell").GetDouble();

        // v1 kirjoittaa 'landingCells'. Joissain protoversioissa nimi oli 'cells'.
        if (!root.TryGetProperty("landingCells", out var cellsEl))
            root.TryGetProperty("cells", out cellsEl);

        if (cellsEl.ValueKind != JsonValueKind.Object)
            throw new Exception("landing_index.json: avainta 'landingCells' ei löydy tai se ei ole object.");

        int tcx = CellOf(targetX, cell);
        int tcy = CellOf(targetY, cell);
        int cr = (int)Math.Ceiling(radius / cell);

        var found = new List<(LandingCell cell, double dist)>(256);

        foreach (var prop in cellsEl.EnumerateObject())
        {
            if (!TryParseKey(prop.Name, out var cx, out var cy))
                continue;

            if (Math.Abs(cx - tcx) > cr || Math.Abs(cy - tcy) > cr)
                continue;

            var lc = LandingCell.FromJson(prop.Name, prop.Value);
            var d = Dist2D(lc.LandAvgX, lc.LandAvgY, targetX, targetY);
            if (d > radius) continue;

            found.Add((lc, d));
        }

        found = found.OrderBy(x => x.dist).ThenByDescending(x => x.cell.Count).Take(top).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"LANDING QUERY TOP {top} — {Path.GetFullPath(indexFile)}");
        sb.AppendLine($"Target: ({Fmt(targetX)},{Fmt(targetY)})  radius={Fmt(radius)}  cell={Fmt(cell)}");
        sb.AppendLine(new string('=', 120));
        sb.AppendLine("rk | landDist | landCount | landingAvg(x,y,z) -> topDeploy(avg x,y,z ; count)");
        sb.AppendLine(new string('-', 120));

        for (int i = 0; i < found.Count; i++)
        {
            var lc = found[i].cell;
            var landDist = found[i].dist;

            var deploys = lc.DeployCells
                .Select(d => new
                {
                    d.Cx,
                    d.Cy,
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

            var deployStr = string.Join(" | ", deploys.Select(d => $"{Fmt(d.AvgX)},{Fmt(d.AvgY)},{Fmt(d.AvgZ)} ; {d.Count}"));

            sb.AppendLine($"{i + 1,2} | {Fmt(landDist),8} | {lc.Count,9} | {Fmt(lc.LandAvgX)},{Fmt(lc.LandAvgY)},{Fmt(lc.LandAvgZ)} -> {deployStr}");
        }

        Console.WriteLine(sb.ToString());
        return 0;
    }

    private static int CellOf(double v, double cell)
        => (int)Math.Floor(v / cell);

    private static bool TryParseKey(string key, out int cx, out int cy)
    {
        // "cx:cy"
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
        public int Cx { get; init; }
        public int Cy { get; init; }
        public int Count { get; init; }
        public double LandAvgX { get; init; }
        public double LandAvgY { get; init; }
        public double LandAvgZ { get; init; }
        public List<DeployCell> DeployCells { get; init; } = new();

        public static LandingCell FromJson(string key, JsonElement el)
        {
            // v1: key="cx:cy" ja kentät: count, avgX, avgY, avgZ
            // proto: saattoi sisältää cx/cy/landing{avgX..}
            TryParseKey(key, out var cx, out var cy);
            var count = el.TryGetProperty("count", out var cEl) ? cEl.GetInt32() : 0;

            double lx = 0, ly = 0, lz = 0;
            if (el.TryGetProperty("avgX", out var ax) && el.TryGetProperty("avgY", out var ay) && el.TryGetProperty("avgZ", out var az))
            {
                lx = ax.GetDouble();
                ly = ay.GetDouble();
                lz = az.GetDouble();
            }
            else if (el.TryGetProperty("landing", out var land) && land.ValueKind == JsonValueKind.Object)
            {
                lx = land.TryGetProperty("avgX", out var lax) ? lax.GetDouble() : 0;
                ly = land.TryGetProperty("avgY", out var lay) ? lay.GetDouble() : 0;
                lz = land.TryGetProperty("avgZ", out var laz) ? laz.GetDouble() : 0;
            }

            var deployCells = new List<DeployCell>();
            if (el.TryGetProperty("deployCells", out var dc) && dc.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in dc.EnumerateArray())
                {
                    // v1: { key: "cx:cy", count, avgX, avgY, avgZ }
                    var dKey = d.TryGetProperty("key", out var kEl) ? kEl.GetString() : null;
                    int dcx = 0, dcy = 0;
                    if (!string.IsNullOrWhiteSpace(dKey)) TryParseKey(dKey!, out dcx, out dcy);

                    deployCells.Add(new DeployCell
                    {
                        Cx = d.TryGetProperty("cx", out var cxEl) ? cxEl.GetInt32() : dcx,
                        Cy = d.TryGetProperty("cy", out var cyEl) ? cyEl.GetInt32() : dcy,
                        Count = d.TryGetProperty("count", out var cntEl) ? cntEl.GetInt32() : 0,
                        AvgX = d.TryGetProperty("avgX", out var dax) ? dax.GetDouble() : 0,
                        AvgY = d.TryGetProperty("avgY", out var day) ? day.GetDouble() : 0,
                        AvgZ = d.TryGetProperty("avgZ", out var daz) ? daz.GetDouble() : 0,
                    });
                }
            }

            return new LandingCell
            {
                Cx = cx,
                Cy = cy,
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
        public int Cx { get; init; }
        public int Cy { get; init; }
        public int Count { get; init; }
        public double AvgX { get; init; }
        public double AvgY { get; init; }
        public double AvgZ { get; init; }
    }
}
