using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using FRParse.Utils;

namespace FRParse.Commands;

/// <summary>
/// Replay -> drops_dataset.jsonl (append).
///
/// Käyttö:
///   dotnet run -- append-drops --replay <file.replay> --out drops_dataset.jsonl [--mode Full]
///
/// Optiot:
///   --source <string>   Kirjoitetaan JSONL-riville. Oletus = replay-tiedoston nimi.
/// </summary>
public static class AppendDropsCommand
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay")
            ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");

        var outFile = ReflectionUtil.GetArg(args, "--out")
            ?? throw new ArgumentException("Puuttuu: --out <drops_dataset.jsonl>");

        var modeStr = ReflectionUtil.GetArg(args, "--mode") ?? "Full";
        var source = ReflectionUtil.GetArg(args, "--source") ?? Path.GetFileName(replayPath);

        // 1) Tee väliaikainen drop_summary.json (käyttää samaa heuristiikkaa kuin muut komennot)
        var tmp = Path.Combine(Path.GetTempPath(), $"drop_summary_{Guid.NewGuid():N}.json");
        try
        {
            var rc = ExtractDropSummaryCommand.Run(new[]
            {
                "--replay", replayPath,
                "--mode", modeStr,
                "--out", tmp
            });

            if (rc != 0)
                return rc;

            // 2) Lue results ja appendaa JSONL
            using var doc = JsonDocument.Parse(File.ReadAllText(tmp));

            if (!doc.RootElement.TryGetProperty("results", out var resultsEl) || resultsEl.ValueKind != JsonValueKind.Array)
                throw new Exception("drop_summary.json: avainta 'results' ei löydy tai se ei ole array.");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile)) ?? ".");

            using var fs = new FileStream(outFile, FileMode.Append, FileAccess.Write, FileShare.Read);
            using var sw = new StreamWriter(fs);

            int written = 0;
            foreach (var el in resultsEl.EnumerateArray())
            {
                var playerIndex = el.TryGetProperty("playerIndex", out var p) ? p.GetInt32() : -1;
                var deployIndex = el.TryGetProperty("deployIndex", out var di) ? di.GetInt32() : -1;
                var landingIndex = el.TryGetProperty("landingIndex", out var li) ? li.GetInt32() : -1;
                var dropZ = el.TryGetProperty("dropZ", out var dz) ? dz.GetDouble() : 0.0;

                var deploy = el.TryGetProperty("deploy", out var depEl) ? ReadVec(depEl) : null;
                var landing = el.TryGetProperty("landing", out var lanEl) ? ReadVec(lanEl) : null;

                if (deploy == null || landing == null)
                    continue;

                var glide2D = Dist2D(deploy.Value.X, deploy.Value.Y, landing.Value.X, landing.Value.Y);

                var row = new
                {
                    source,
                    playerIndex,
                    deployIndex,
                    landingIndex,
                    dropZ,
                    glide2D,
                    deploy = new { x = deploy.Value.X, y = deploy.Value.Y, z = deploy.Value.Z },
                    landing = new { x = landing.Value.X, y = landing.Value.Y, z = landing.Value.Z }
                };

                sw.WriteLine(JsonSerializer.Serialize(row, JsonOpts));
                written++;
            }

            Console.WriteLine("Valmis.");
            Console.WriteLine("  replay : " + Path.GetFullPath(replayPath));
            Console.WriteLine("  out    : " + Path.GetFullPath(outFile));
            Console.WriteLine("  rows   : " + written);

            return 0;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* ignore */ }
        }
    }

    private static (double X, double Y, double Z)? ReadVec(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object) return null;
        if (!el.TryGetProperty("x", out var x) || !el.TryGetProperty("y", out var y) || !el.TryGetProperty("z", out var z))
            return null;
        return (x.GetDouble(), y.GetDouble(), z.GetDouble());
    }

    private static double Dist2D(double ax, double ay, double bx, double by)
    {
        var dx = ax - bx;
        var dy = ay - by;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
