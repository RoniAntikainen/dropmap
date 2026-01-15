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
/// Valitsee parhaat deploy+landing -tapahtumat suhteessa target (X,Y).
/// Tukee:
/// - drop_summary.json (yhdestä replaystä) => root.results[]
/// - dataset JSONL (export-drops) => yksi objekti per rivi
///
/// Oletus-score (pienempi parempi): land->target2D.
/// Voit painottaa myös deploy-etäisyyttä ja glidea:
///   score = wLand*land->T + wDep*dep->T + wGlide*glide
///
/// Suodattimet:
///   --minGlide <meters>  (deploy->landing 2D)
///   --minDropZ  <units>
/// </summary>
public static class BestDropCommand
{
    public static int Run(string[] args)
    {
        var inFile = ReflectionUtil.GetArg(args, "--in")
            ?? throw new ArgumentException("Puuttuu: --in <drop_summary.json | drops_dataset.jsonl>");

        if (!File.Exists(inFile))
            throw new FileNotFoundException("Tiedostoa ei löydy: " + inFile);

        var targetXStr = ReflectionUtil.GetArg(args, "--targetX") ?? throw new ArgumentException("Puuttuu: --targetX");
        var targetYStr = ReflectionUtil.GetArg(args, "--targetY") ?? throw new ArgumentException("Puuttuu: --targetY");

        var targetX = double.Parse(targetXStr, CultureInfo.InvariantCulture);
        var targetY = double.Parse(targetYStr, CultureInfo.InvariantCulture);

        int top = int.TryParse(ReflectionUtil.GetArg(args, "--top"), out var t) ? Math.Clamp(t, 1, 200) : 15;
        int topK = int.TryParse(ReflectionUtil.GetArg(args, "--topK"), out var k) ? Math.Clamp(k, 1, 50) : Math.Min(8, top);

        double minGlide = TryParseDouble(ReflectionUtil.GetArg(args, "--minGlide")) ?? double.NegativeInfinity;
        double minDropZ = TryParseDouble(ReflectionUtil.GetArg(args, "--minDropZ")) ?? double.NegativeInfinity;

        // weights: score = wLand*land->T + wDep*dep->T + wGlide*glide
        double wLand = TryParseDouble(ReflectionUtil.GetArg(args, "--wLand")) ?? 1.0;
        double wDep = TryParseDouble(ReflectionUtil.GetArg(args, "--wDep")) ?? 0.0;
        double wGlide = TryParseDouble(ReflectionUtil.GetArg(args, "--wGlide")) ?? 0.0;

        var rows = ReadRows(inFile);

        var scored = new List<ScoredRow>();
        foreach (var r in rows)
        {
            if (r.Deploy == null || r.Landing == null) continue;

            var landToT = Dist2D(r.Landing, targetX, targetY);
            var depToT = Dist2D(r.Deploy, targetX, targetY);
            var glide = Dist2D(r.Deploy, r.Landing);

            if (glide < minGlide) continue;
            if (r.DropZ < minDropZ) continue;

            var score = (wLand * landToT) + (wDep * depToT) + (wGlide * glide);
            scored.Add(new ScoredRow(r, score, landToT, depToT, glide));
        }

        scored = scored.OrderBy(x => x.Score).Take(top).ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"BEST DROP TOP {top} — {Path.GetFullPath(inFile)}");
        sb.AppendLine($"Target: ({Fmt(targetX)},{Fmt(targetY)})");

        if (!double.IsNegativeInfinity(minGlide) || !double.IsNegativeInfinity(minDropZ))
            sb.AppendLine($"Filters: minGlide={Fmt(minGlide)}  minDropZ={Fmt(minDropZ)}");

        sb.AppendLine($"Weights: wLand={Fmt(wLand)}  wDep={Fmt(wDep)}  wGlide={Fmt(wGlide)}");
        sb.AppendLine(new string('=', 120));
        sb.AppendLine("rk | player | score  | land->T | dep->T  | glide  | dropZ  | depIdx->landIdx | deploy(x,y,z) -> landing(x,y,z)");
        sb.AppendLine(new string('-', 120));

        for (int i = 0; i < scored.Count; i++)
        {
            var s = scored[i];
            var r = s.Row;
            sb.AppendLine($"{i + 1,2} | {r.PlayerIndex,6} | {Fmt(s.Score),6} | {Fmt(s.LandToTarget),6} | {Fmt(s.DepToTarget),6} | {Fmt(s.Glide2D),5} | {Fmt(r.DropZ),5} | {r.DeployIndex,6} -> {r.LandingIndex,7} | {FmtVec(r.Deploy)} -> {FmtVec(r.Landing)}");
        }

        // Median recommendation from best topK
        var topRows = scored.Take(Math.Min(topK, scored.Count)).ToList();
        if (topRows.Count > 0)
        {
            var medDeploy = MedianVec(topRows.Select(x => x.Row.Deploy!).ToList());
            var medLanding = MedianVec(topRows.Select(x => x.Row.Landing!).ToList());

            var depToT = Dist2D(medDeploy, targetX, targetY);
            var landToT = Dist2D(medLanding, targetX, targetY);
            var glide = Dist2D(medDeploy, medLanding);

            sb.AppendLine();
            sb.AppendLine($"RECOMMENDATION (median of top {topRows.Count})");
            sb.AppendLine($"  deploy : {FmtVec(medDeploy)}  (dep->target2D={Fmt(depToT)})");
            sb.AppendLine($"  landing: {FmtVec(medLanding)}  (land->target2D={Fmt(landToT)})");
            sb.AppendLine($"  glide2D: {Fmt(glide)}");
        }

        Console.WriteLine(sb.ToString());
        return 0;
    }

    private static List<DropRow> ReadRows(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".jsonl") return ReadJsonl(path);
        return ReadDropSummaryJson(path);
    }

    private static List<DropRow> ReadDropSummaryJson(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));

        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            throw new Exception("drop_summary.json: avainta 'results' ei löydy tai se ei ole array.");

        var list = new List<DropRow>();
        foreach (var el in results.EnumerateArray())
        {
            var playerIndex = el.TryGetProperty("playerIndex", out var p) ? p.GetInt32() : -1;
            var deployIdx = el.TryGetProperty("deployIndex", out var di) ? di.GetInt32() : -1;
            var landingIdx = el.TryGetProperty("landingIndex", out var li) ? li.GetInt32() : -1;
            var dropZ = el.TryGetProperty("dropZ", out var dz) ? dz.GetDouble() : 0.0;

            var deploy = el.TryGetProperty("deploy", out var depEl) ? ReadVec(depEl) : null;
            var landing = el.TryGetProperty("landing", out var lanEl) ? ReadVec(lanEl) : null;

            list.Add(new DropRow
            {
                Source = Path.GetFileName(path),
                PlayerIndex = playerIndex,
                DeployIndex = deployIdx,
                LandingIndex = landingIdx,
                DropZ = dropZ,
                Deploy = deploy,
                Landing = landing
            });
        }
        return list;
    }

    private static List<DropRow> ReadJsonl(string path)
    {
        var list = new List<DropRow>();
        foreach (var line in File.ReadLines(path))
        {
            var s = line.Trim();
            if (string.IsNullOrWhiteSpace(s)) continue;

            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;

            var playerIndex = root.TryGetProperty("playerIndex", out var p) ? p.GetInt32() : -1;
            var deployIdx = root.TryGetProperty("deployIndex", out var di) ? di.GetInt32() : -1;
            var landingIdx = root.TryGetProperty("landingIndex", out var li) ? li.GetInt32() : -1;
            var dropZ = root.TryGetProperty("dropZ", out var dz) ? dz.GetDouble() : 0.0;
            var source = root.TryGetProperty("source", out var src) ? src.GetString() : Path.GetFileName(path);

            var deploy = root.TryGetProperty("deploy", out var depEl) ? ReadVec(depEl) : null;
            var landing = root.TryGetProperty("landing", out var lanEl) ? ReadVec(lanEl) : null;

            list.Add(new DropRow
            {
                Source = source ?? "",
                PlayerIndex = playerIndex,
                DeployIndex = deployIdx,
                LandingIndex = landingIdx,
                DropZ = dropZ,
                Deploy = deploy,
                Landing = landing
            });
        }
        return list;
    }

    private static Dictionary<string, double>? ReadVec(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        if (!el.TryGetProperty("x", out var x) || !el.TryGetProperty("y", out var y) || !el.TryGetProperty("z", out var z))
            return null;
        return new Dictionary<string, double>
        {
            ["x"] = x.GetDouble(),
            ["y"] = y.GetDouble(),
            ["z"] = z.GetDouble()
        };
    }

    private static double Dist2D(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        var dx = a["x"] - b["x"]; 
        var dy = a["y"] - b["y"]; 
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double Dist2D(Dictionary<string, double> a, double tx, double ty)
    {
        var dx = a["x"] - tx;
        var dy = a["y"] - ty;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static Dictionary<string, double> MedianVec(List<Dictionary<string, double>> vs)
    {
        static double Med(IEnumerable<double> xs)
        {
            var arr = xs.OrderBy(x => x).ToArray();
            if (arr.Length == 0) return 0;
            int mid = arr.Length / 2;
            return (arr.Length % 2 == 1) ? arr[mid] : (arr[mid - 1] + arr[mid]) / 2.0;
        }

        return new Dictionary<string, double>
        {
            ["x"] = Med(vs.Select(v => v["x"])),
            ["y"] = Med(vs.Select(v => v["y"])),
            ["z"] = Med(vs.Select(v => v["z"]))
        };
    }

    private static string Fmt(double d)
        => double.IsFinite(d) ? Math.Round(d).ToString(CultureInfo.InvariantCulture) : d.ToString(CultureInfo.InvariantCulture);

    private static string FmtVec(Dictionary<string, double>? v)
        => v == null ? "(null)" : $"{Fmt(v["x"])},{Fmt(v["y"])},{Fmt(v["z"])}";

    private static double? TryParseDouble(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private sealed record ScoredRow(DropRow Row, double Score, double LandToTarget, double DepToTarget, double Glide2D);
}

public sealed class DropRow
{
    public string Source { get; set; } = "";
    public int PlayerIndex { get; set; }
    public int DeployIndex { get; set; }
    public int LandingIndex { get; set; }
    public double DropZ { get; set; }
    public Dictionary<string, double>? Deploy { get; set; }
    public Dictionary<string, double>? Landing { get; set; }
}
