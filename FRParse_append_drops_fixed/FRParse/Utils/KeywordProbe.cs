using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace FRParse.Utils;

public static class KeywordProbe
{
    public static List<string> FindKeywordHits(object root, string[] keywords, int maxDepth, int maxObjects, int maxHits)
    {
        var hits = new List<string>();
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var q = new Queue<(object obj, int depth, string path)>();
        q.Enqueue((root, 0, "$"));

        int seen = 0;

        bool Match(string s)
        {
            s = s.ToLowerInvariant();
            return keywords.Any(k => s.Contains(k));
        }

        while (q.Count > 0)
        {
            var (cur, depth, path) = q.Dequeue();
            if (cur is null) continue;
            if (!visited.Add(cur)) continue;

            seen++;
            if (seen >= maxObjects) break;
            if (hits.Count >= maxHits) break;

            var t = cur.GetType();
            if (Match(t.FullName ?? t.Name))
                hits.Add($"TYPE  {path} :: {t.FullName}");

            if (depth > maxDepth) continue;

            if (cur is IEnumerable en && cur is not string)
            {
                int i = 0;
                foreach (var item in en)
                {
                    if (item is null || item is string) continue;
                    q.Enqueue((item, depth + 1, $"{path}[{i}]"));
                    if (++i >= 3000) break;
                }
                continue;
            }

            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length != 0) continue;

                var pn = p.Name;
                if (Match(pn))
                {
                    string valPreview;
                    try { valPreview = JsonFriendly.PreviewValue(p.GetValue(cur)); }
                    catch { valPreview = "<getter failed>"; }

                    hits.Add($"PROP  {path}.{pn} = {valPreview}");
                    if (hits.Count >= maxHits) break;
                }

                object? val = null;
                try { val = p.GetValue(cur); } catch { continue; }
                if (val is null || val is string) continue;

                var vt = val.GetType();
                if (vt.IsPrimitive || val is decimal) continue;

                q.Enqueue((val, depth + 1, $"{path}.{pn}"));
            }

            if (hits.Count >= maxHits) break;

            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var fn = f.Name;
                if (Match(fn))
                {
                    string valPreview;
                    try { valPreview = JsonFriendly.PreviewValue(f.GetValue(cur)); }
                    catch { valPreview = "<getter failed>"; }

                    hits.Add($"FIELD {path}.{fn} = {valPreview}");
                    if (hits.Count >= maxHits) break;
                }

                object? val = null;
                try { val = f.GetValue(cur); } catch { continue; }
                if (val is null || val is string) continue;

                var vt = val.GetType();
                if (vt.IsPrimitive || val is decimal) continue;

                q.Enqueue((val, depth + 1, $"{path}.{fn}"));
            }
        }

        return hits;
    }

    public static bool MatchesAny(string s, string[] keywords)
    {
        s = s.ToLowerInvariant();
        return keywords.Any(k => s.Contains(k));
    }
}
