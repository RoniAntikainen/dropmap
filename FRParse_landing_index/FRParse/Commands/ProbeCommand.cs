using System;
using System.IO;
using System.Text;
using FRParse.Replay;
using FRParse.Utils;

namespace FRParse.Commands;

public static class ProbeCommand
{
    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay") ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");
        var outFile = ReflectionUtil.GetArg(args, "--out") ?? "probe_hits.txt";
        var mode = ReflectionUtil.GetParseMode(args);

        Console.WriteLine("Luetaan replay: " + replayPath);
        Console.WriteLine("ParseMode: " + mode);

        var replay = ReplayLoader.ReadReplayOrThrow(replayPath, mode);

        Console.WriteLine("Replay ladattu.");
        Console.WriteLine("Skannataan avainsanoilla...");

        var keywords = new[]
        {
            "glider","autoglider","parachute","skydiv","deploy","deployed","land","landing","touchdown",
            "playerdata","locations",
            "pawn","player","athena","movement","replicatedmovement","rootcomponent","updatedcomponent",
            "location","relativelocation","transform","translation","vector","velocity","linearvelocity","z"
        };

        var hits = KeywordProbe.FindKeywordHits(replay, keywords, maxDepth: 18, maxObjects: 450_000, maxHits: 1200);

        var sb = new StringBuilder();
        sb.AppendLine("Keyword hits (property/field/type/path)");
        sb.AppendLine("================================================");
        sb.AppendLine("ParseMode: " + mode);
        sb.AppendLine();
        foreach (var h in hits) sb.AppendLine(h);

        var full = Path.GetFullPath(outFile);
        File.WriteAllText(full, sb.ToString(), Encoding.UTF8);

        Console.WriteLine("Valmis.");
        Console.WriteLine("Hits: " + hits.Count);
        Console.WriteLine("Tiedosto: " + full);
        return 0;
    }
}
