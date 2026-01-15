using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FRParse.Replay;
using FRParse.Utils;

namespace FRParse.Commands;

public static class ExtractScanCommand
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

        var result = new Dictionary<string, object?>();
        ScanObject("Replay", replay, result, 0);

        var outPath = Path.GetFullPath("scan_all_fields.json");
        File.WriteAllText(outPath, JsonSerializer.Serialize(result, JsonOpts), Encoding.UTF8);

        Console.WriteLine("Valmis.");
        Console.WriteLine("Tulos kirjoitettu tiedostoon: " + outPath);
        return 0;
    }

    static void ScanObject(string name, object? obj, Dictionary<string, object?> output, int depth)
    {
        if (obj == null) { output[name] = null; return; }
        if (depth > 5) { output[name] = obj.GetType().Name; return; }

        var type = obj.GetType();

        if (type.IsPrimitive || obj is string || obj is decimal)
        {
            output[name] = obj;
            return;
        }

        if (obj is float flt)
        {
            output[name] = float.IsFinite(flt) ? flt : flt.ToString(CultureInfo.InvariantCulture);
            return;
        }

        if (obj is double dbl)
        {
            output[name] = double.IsFinite(dbl) ? dbl : dbl.ToString(CultureInfo.InvariantCulture);
            return;
        }

        if (obj is IEnumerable enumerable && obj is not string)
        {
            var list = new List<object?>();
            int i = 0;

            foreach (var item in enumerable)
            {
                if (i >= 10) { list.Add("...truncated"); break; }
                var sub = new Dictionary<string, object?>();
                ScanObject($"[{i}]", item, sub, depth + 1);
                list.Add(sub);
                i++;
            }

            output[name] = list;
            return;
        }

        var dict = new Dictionary<string, object?>();

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length != 0) continue;

            object? value;
            try { value = prop.GetValue(obj); }
            catch { value = "<getter failed>"; }

            ScanObject(prop.Name, value, dict, depth + 1);
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            object? value;
            try { value = field.GetValue(obj); }
            catch { value = "<getter failed>"; }

            ScanObject(field.Name, value, dict, depth + 1);
        }

        output[name] = dict;
    }
}
