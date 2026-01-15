using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using FRParse.Utils;

namespace FRParse.Commands;

/// <summary>
/// Muuntaa drop_summary.json -> JSONL dataset, jotta voidaan yhdistää useita replaytä.
///
/// Käyttö:
///   dotnet run -- export-drops --in drop_summary.json --out drops_dataset.jsonl --source Tallennettu.replay
///
/// Huom:
/// - lisää (append) oletuksena, jotta voit ajaa tätä monelle replaylle.
/// - jokainen rivi on yksi "drop" (playerIndex, deploy, landing, dropZ, indeksit).
/// </summary>
public static class ExportDropsCommand
{
    public static int Run(string[] args)
    {
        var inFile = ReflectionUtil.GetArg(args, "--in")
            ?? throw new ArgumentException("Puuttuu: --in <drop_summary.json>");
        var outFile = ReflectionUtil.GetArg(args, "--out")
            ?? throw new ArgumentException("Puuttuu: --out <drops_dataset.jsonl>");
        var source = ReflectionUtil.GetArg(args, "--source") ?? Path.GetFileName(inFile);

        if (!File.Exists(inFile))
            throw new FileNotFoundException("Tiedostoa ei löydy: " + inFile);

        using var doc = JsonDocument.Parse(File.ReadAllText(inFile));
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            throw new Exception("drop_summary.json: avainta 'results' ei löydy tai se ei ole array.");

        int written = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)) ?? ".");

        using var fs = new FileStream(outFile, FileMode.Append, FileAccess.Write, FileShare.Read);
        using var sw = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        foreach (var el in results.EnumerateArray())
        {
            var playerIndex = el.TryGetProperty("playerIndex", out var p) ? p.GetInt32() : -1;
            var deployIdx   = el.TryGetProperty("deployIndex", out var di) ? di.GetInt32() : -1;
            var landingIdx  = el.TryGetProperty("landingIndex", out var li) ? li.GetInt32() : -1;
            var dropZ       = el.TryGetProperty("dropZ", out var dz) ? dz.GetDouble() : 0.0;
            var glide2D     = el.TryGetProperty("glide2D", out var g2) ? g2.GetDouble() : 0.0;

            var deploy  = el.TryGetProperty("deploy", out var depEl)  ? ReadVec(depEl)  : null;
            var landing = el.TryGetProperty("landing", out var lanEl) ? ReadVec(lanEl) : null;

            // skip if missing
            if (deploy == null || landing == null) continue;

            var row = new Dictionary<string, object?>
            {
                ["source"] = source,
                ["playerIndex"] = playerIndex,
                ["deployIndex"] = deployIdx,
                ["landingIndex"] = landingIdx,
                ["dropZ"] = dropZ,
                ["glide2D"] = glide2D,
                ["deploy"] = deploy,
                ["landing"] = landing
            };

            sw.WriteLine(JsonSerializer.Serialize(row, new JsonSerializerOptions
            {
                WriteIndented = false
            }));
            written++;
        }

        Console.WriteLine($"export-drops: {written} rows -> {Path.GetFullPath(outFile)}");
        return 0;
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
            ["z"] = z.GetDouble(),
        };
    }
}
