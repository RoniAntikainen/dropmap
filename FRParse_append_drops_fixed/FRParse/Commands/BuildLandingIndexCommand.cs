using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using FRParse.Utils;

namespace FRParse.Commands;

/// <summary>
/// Rakentaa kevyen tilastoindeksin JSONL-datasetistä.
///
/// Indeksi binnaa landing-koordinaatit soluihin (cell), ja jokaisen landing-solun
/// sisällä binnaa deploy-koordinaatit soluihin (cellDeploy, oletus = cell).
///
/// Tämä mahdollistaa myöhemmin:
/// - "Haluan laskeutua tähän" -> hae lähimmät landing-solut
/// - katso mitkä deploy-solut ovat yleisimpiä kyseiselle landing-solulle
/// - tulosta "360"-tyyppisesti useita vaihtoehtoisia autoglider-pisteitä.
///
/// Huom: tämä tallentaa vain aggregaatit (count + keskiarvot). Jos haluat
/// todella tarkan (mm. mediaanit, hajonnat), tee jatkoversio joka tallentaa
/// esim. t-digest / histogrambucketteja.
/// </summary>
public static class BuildLandingIndexCommand
{
    public static int Run(string[] args)
    {
        var inFile = ReflectionUtil.GetArg(args, "--in")
            ?? throw new ArgumentException("Puuttuu: --in <drops_dataset.jsonl>");
        var outFile = ReflectionUtil.GetArg(args, "--out")
            ?? throw new ArgumentException("Puuttuu: --out <landing_index.json>");

        if (!File.Exists(inFile))
            throw new FileNotFoundException("Tiedostoa ei löydy: " + inFile);

        int cell = ParseInt(ReflectionUtil.GetArg(args, "--cell"), 500);
        int cellDeploy = ParseInt(ReflectionUtil.GetArg(args, "--cellDeploy"), cell);
        int minCount = ParseInt(ReflectionUtil.GetArg(args, "--minCount"), 1);

        // landingCellKey -> LandingBucket
        var landing = new Dictionary<string, LandingBucket>(StringComparer.Ordinal);

        long lines = 0;
        foreach (var line in File.ReadLines(inFile))
        {
            var s = line.Trim();
            if (string.IsNullOrWhiteSpace(s)) continue;

            lines++;
            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;

            if (!root.TryGetProperty("landing", out var landingEl) || landingEl.ValueKind != JsonValueKind.Object) continue;
            if (!root.TryGetProperty("deploy", out var deployEl) || deployEl.ValueKind != JsonValueKind.Object) continue;

            if (!TryReadVec(landingEl, out var lx, out var ly, out var lz)) continue;
            if (!TryReadVec(deployEl, out var dx, out var dy, out var dz)) continue;

            var lKey = CellKey(lx, ly, cell);
            var dKey = CellKey(dx, dy, cellDeploy);

            if (!landing.TryGetValue(lKey, out var lb))
            {
                lb = new LandingBucket();
                landing[lKey] = lb;
            }

            lb.Count++;
            lb.SumX += lx;
            lb.SumY += ly;
            lb.SumZ += lz;

            if (!lb.Deploy.TryGetValue(dKey, out var db))
            {
                db = new DeployBucket();
                lb.Deploy[dKey] = db;
            }

            db.Count++;
            db.SumX += dx;
            db.SumY += dy;
            db.SumZ += dz;

            // progress (kevyt)
            if (lines % 500000 == 0)
                Console.WriteLine($"  build-landing-index: lines={lines:n0} landingCells={landing.Count:n0}");
        }

        // kirjoita JSON
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)) ?? ".");

        using var fs = File.Create(outFile);
        using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });

        w.WriteStartObject();
        w.WriteString("kind", "landing_index_v1");
        w.WriteNumber("cell", cell);
        w.WriteNumber("cellDeploy", cellDeploy);
        w.WriteNumber("sourceLines", lines);

        w.WritePropertyName("landingCells");
        w.WriteStartObject();

        foreach (var (key, lb) in landing.OrderByDescending(kv => kv.Value.Count))
        {
            if (lb.Count < minCount) continue;

            w.WritePropertyName(key);
            w.WriteStartObject();
            w.WriteNumber("count", lb.Count);
            w.WriteNumber("avgX", lb.AvgX);
            w.WriteNumber("avgY", lb.AvgY);
            w.WriteNumber("avgZ", lb.AvgZ);

            w.WritePropertyName("deployCells");
            w.WriteStartArray();

            foreach (var (dKey, db) in lb.Deploy.OrderByDescending(kv => kv.Value.Count))
            {
                w.WriteStartObject();
                w.WriteString("key", dKey);
                w.WriteNumber("count", db.Count);
                w.WriteNumber("avgX", db.AvgX);
                w.WriteNumber("avgY", db.AvgY);
                w.WriteNumber("avgZ", db.AvgZ);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndObject();
        w.WriteEndObject();
        w.Flush();

        Console.WriteLine("Valmis.");
        Console.WriteLine($"  input : {Path.GetFullPath(inFile)}");
        Console.WriteLine($"  lines : {lines:n0}");
        Console.WriteLine($"  out   : {Path.GetFullPath(outFile)}");
        Console.WriteLine($"  landingCells: {landing.Count:n0}");

        return 0;
    }

    private static string CellKey(double x, double y, int cell)
    {
        int cx = (int)Math.Floor(x / cell);
        int cy = (int)Math.Floor(y / cell);
        return $"{cx}:{cy}";
    }

    private static bool TryReadVec(JsonElement el, out double x, out double y, out double z)
    {
        x = y = z = 0;
        if (!el.TryGetProperty("x", out var xEl)) return false;
        if (!el.TryGetProperty("y", out var yEl)) return false;
        if (!el.TryGetProperty("z", out var zEl)) return false;
        x = xEl.GetDouble();
        y = yEl.GetDouble();
        z = zEl.GetDouble();
        return true;
    }

    private static int ParseInt(string? s, int fallback)
        => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;

    private sealed class LandingBucket
    {
        public long Count;
        public double SumX, SumY, SumZ;
        public readonly Dictionary<string, DeployBucket> Deploy = new(StringComparer.Ordinal);

        public double AvgX => Count == 0 ? 0 : SumX / Count;
        public double AvgY => Count == 0 ? 0 : SumY / Count;
        public double AvgZ => Count == 0 ? 0 : SumZ / Count;
    }

    private sealed class DeployBucket
    {
        public long Count;
        public double SumX, SumY, SumZ;

        public double AvgX => Count == 0 ? 0 : SumX / Count;
        public double AvgY => Count == 0 ? 0 : SumY / Count;
        public double AvgZ => Count == 0 ? 0 : SumZ / Count;
    }
}
