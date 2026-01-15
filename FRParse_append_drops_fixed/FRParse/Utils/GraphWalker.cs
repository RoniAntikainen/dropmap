using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace FRParse.Utils;

public static class GraphWalker
{
    public static void Walk(object root, int maxDepth, int maxObjects, Func<string, object, bool> onObject)
    {
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var q = new Queue<(object obj, int depth, string path)>();
        q.Enqueue((root, 0, "$"));

        int seen = 0;
        int lastPrint = 0;

        while (q.Count > 0)
        {
            var (cur, depth, path) = q.Dequeue();
            if (cur is null) continue;
            if (!visited.Add(cur)) continue;

            seen++;
            if (seen >= maxObjects) break;

            if (seen - lastPrint >= 100_000)
            {
                Console.WriteLine($"  walk: seen={seen:n0} queue={q.Count:n0}");
                lastPrint = seen;
            }

            if (!onObject(path, cur)) break;
            if (depth >= maxDepth) continue;

            if (cur is IEnumerable en && cur is not string)
            {
                int i = 0;
                foreach (var item in en)
                {
                    if (item is null || item is string) continue;
                    q.Enqueue((item, depth + 1, $"{path}[{i}]"));
                    if (++i >= 4000) break;
                }
                continue;
            }

            var t = cur.GetType();

            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length != 0) continue;

                object? val = null;
                try { val = p.GetValue(cur); } catch { continue; }

                if (val is null || val is string) continue;

                var vt = val.GetType();
                if (vt.IsPrimitive || val is decimal) continue;

                q.Enqueue((val, depth + 1, $"{path}.{p.Name}"));
            }

            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object? val = null;
                try { val = f.GetValue(cur); } catch { continue; }

                if (val is null || val is string) continue;

                var vt = val.GetType();
                if (vt.IsPrimitive || val is decimal) continue;

                q.Enqueue((val, depth + 1, $"{path}.{f.Name}"));
            }
        }
    }

    public static IEnumerable<(string Name, object? Value)> EnumerateMembers(object obj)
    {
        var t = obj.GetType();

        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length != 0) continue;
            object? val = null;
            try { val = p.GetValue(obj); } catch { continue; }
            yield return (p.Name, val);
        }

        foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            object? val = null;
            try { val = f.GetValue(obj); } catch { continue; }
            yield return (f.Name, val);
        }
    }
}
