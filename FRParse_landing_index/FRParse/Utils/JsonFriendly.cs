using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace FRParse.Utils;

public static class JsonFriendly
{
    public static string PreviewValue(object? v)
    {
        if (v is null) return "null";
        if (v is string s) return s.Length > 120 ? s.Substring(0, 120) + "..." : s;

        if (v is float flt) return float.IsFinite(flt) ? flt.ToString(CultureInfo.InvariantCulture) : flt.ToString();
        if (v is double dbl) return double.IsFinite(dbl) ? dbl.ToString(CultureInfo.InvariantCulture) : dbl.ToString();

        var t = v.GetType();
        if (t.IsPrimitive || v is decimal) return v.ToString() ?? "";

        if (v is IEnumerable en && v is not string)
        {
            int c = 0;
            foreach (var _ in en) { if (++c >= 3) break; }
            return $"{t.Name} (IEnumerable, sampleCount~{c})";
        }

        return t.FullName ?? t.Name;
    }

    public static object? ToPlainJsonFriendly(object? obj, int depthLimit, int listLimit)
    {
        if (obj is null) return null;

        if (obj is string || obj is bool) return obj;
        if (obj is int or long or short or byte) return obj;
        if (obj is uint or ulong or ushort) return obj;
        if (obj is decimal) return obj;

        if (obj is float flt)
            return float.IsFinite(flt) ? flt : flt.ToString(CultureInfo.InvariantCulture);

        if (obj is double dbl)
            return double.IsFinite(dbl) ? dbl : dbl.ToString(CultureInfo.InvariantCulture);

        var t = obj.GetType();
        if (t.IsEnum) return obj.ToString();

        if (depthLimit <= 0)
            return t.FullName ?? t.Name;

        if (obj is IEnumerable en && obj is not string)
        {
            var list = new List<object?>();
            int i = 0;
            foreach (var it in en)
            {
                if (i >= listLimit) { list.Add("...truncated"); break; }
                list.Add(ToPlainJsonFriendly(it, depthLimit - 1, listLimit));
                i++;
            }
            return list;
        }

        var dict = new Dictionary<string, object?>();

        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length != 0) continue;

            object? v = null;
            try { v = p.GetValue(obj); }
            catch { v = "<getter failed>"; }

            dict[p.Name] = ToPlainJsonFriendly(v, depthLimit - 1, listLimit);
        }

        foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            object? v = null;
            try { v = f.GetValue(obj); }
            catch { v = "<getter failed>"; }

            dict[f.Name] = ToPlainJsonFriendly(v, depthLimit - 1, listLimit);
        }

        return dict;
    }
}
