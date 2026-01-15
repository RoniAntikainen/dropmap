using System;
using System.Reflection;
using Unreal.Core.Models.Enums;

namespace FRParse.Utils;

public static class ReflectionUtil
{
    public static string? GetArg(string[] args, string key)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }

    public static ParseMode GetParseMode(string[] args)
    {
        var modeStr = GetArg(args, "--mode");
        if (!string.IsNullOrWhiteSpace(modeStr))
        {
            if (Enum.TryParse<ParseMode>(modeStr, ignoreCase: true, out var pm))
                return pm;

            if (int.TryParse(modeStr, out var n) && Enum.IsDefined(typeof(ParseMode), n))
                return (ParseMode)n;

            throw new ArgumentException($"Tuntematon ParseMode: {modeStr}");
        }

        return ParseMode.Full;
    }

    public static bool TryGetObjMember(object obj, string name, out object? value)
    {
        value = null;
        var t = obj.GetType();

        var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (p != null)
        {
            try { value = p.GetValue(obj); return true; } catch { }
        }

        var f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        if (f != null)
        {
            try { value = f.GetValue(obj); return true; } catch { }
        }

        return false;
    }

    public static bool TryGetNumericMember(object obj, string name, out double value)
    {
        value = 0;
        if (!TryGetObjMember(obj, name, out var v) || v is null) return false;
        return TryConvertToDouble(v, out value);
    }

    public static bool TryConvertToDouble(object v, out double value)
    {
        value = 0;

        switch (v)
        {
            case float flt: value = flt; return true;
            case double dbl: value = dbl; return true;
            case int i: value = i; return true;
            case long l: value = l; return true;
            case decimal m: value = (double)m; return true;
            case short s: value = s; return true;
            case byte b: value = b; return true;
            case uint ui: value = ui; return true;
            case ulong ul: value = ul; return true;
        }

        return false;
    }
}
