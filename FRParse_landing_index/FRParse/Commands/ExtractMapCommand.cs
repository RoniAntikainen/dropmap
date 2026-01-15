using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FRParse.Replay;
using FRParse.Utils;

namespace FRParse.Commands;

public static class ExtractMapCommand
{
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    public static int Run(string[] args)
    {
        var replayPath = ReflectionUtil.GetArg(args, "--replay") ?? throw new ArgumentException("Puuttuu: --replay <file.replay>");
        var mode = ReflectionUtil.GetParseMode(args);

        Console.WriteLine("Luetaan replay: " + replayPath);
        Console.WriteLine("ParseMode: " + mode);

        var replay = ReplayLoader.ReadReplayOrThrow(replayPath, mode);
        Console.WriteLine("Replay ladattu.");

        var wantedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "MapData","BattleBusFlightPaths","SafeZones",
            "AircraftStartTime","SafeZonesStartTime",
            "WorldGridStart","WorldGridEnd","WorldGridSpacing",
            "GridCountX","GridCountY","WorldGridTotalSize",
        };

        var core = new Dictionary<string, object?>();
        var bus = new Dictionary<string, object?>();
        var zones = new Dictionary<string, object?>();

        var keywords = new[]
        {
            "bus","battlebus","flight","aircraft","safezone","storm","circle","path","route","spline","zone"
        };
        var candidates = new List<object>();

        GraphWalker.Walk(
            root: replay,
            maxDepth: 22,
            maxObjects: 650_000,
            onObject: (path, obj) =>
            {
                foreach (var (memberName, val) in GraphWalker.EnumerateMembers(obj))
                {
                    if (wantedNames.Contains(memberName))
                        core[path + "." + memberName] = JsonFriendly.ToPlainJsonFriendly(val, depthLimit: 6, listLimit: 2000);

                    if (string.Equals(memberName, "BattleBusFlightPaths", StringComparison.OrdinalIgnoreCase))
                        bus[path + "." + memberName] = JsonFriendly.ToPlainJsonFriendly(val, depthLimit: 7, listLimit: 5000);

                    if (string.Equals(memberName, "SafeZones", StringComparison.OrdinalIgnoreCase))
                        zones[path + "." + memberName] = JsonFriendly.ToPlainJsonFriendly(val, depthLimit: 7, listLimit: 5000);

                    if (val is null || val is string) continue;
                    var typeName = val.GetType().FullName ?? val.GetType().Name;

                    if (KeywordProbe.MatchesAny(memberName, keywords) || KeywordProbe.MatchesAny(typeName, keywords))
                    {
                        candidates.Add(new Dictionary<string, object?>
                        {
                            ["path"] = path + "." + memberName,
                            ["type"] = typeName,
                            ["preview"] = JsonFriendly.PreviewValue(val),
                            ["value"] = JsonFriendly.ToPlainJsonFriendly(val, depthLimit: 4, listLimit: 200),
                        });

                        if (candidates.Count >= 900) return false;
                    }
                }

                return true;
            });

        var outBus = Path.GetFullPath("bus_path.json");
        var outZones = Path.GetFullPath("safezones.json");
        var outCore = Path.GetFullPath("mapdata_core.json");
        var outCand = Path.GetFullPath("candidates_map_keywords.json");

        File.WriteAllText(outBus, JsonSerializer.Serialize(bus, JsonOpts), Encoding.UTF8);
        File.WriteAllText(outZones, JsonSerializer.Serialize(zones, JsonOpts), Encoding.UTF8);
        File.WriteAllText(outCore, JsonSerializer.Serialize(core, JsonOpts), Encoding.UTF8);
        File.WriteAllText(outCand, JsonSerializer.Serialize(candidates, JsonOpts), Encoding.UTF8);

        Console.WriteLine("Valmis. Kirjoitetut tiedostot:");
        Console.WriteLine("  " + outBus);
        Console.WriteLine("  " + outZones);
        Console.WriteLine("  " + outCore);
        Console.WriteLine("  " + outCand);

        return 0;
    }
}
