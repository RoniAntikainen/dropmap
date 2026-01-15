using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FRParse.Utils;

namespace FRParse.Utils;

public static class Geometry
{
    public static (double SpanX, double SpanY, double SpanZ, double AvgZ, double MinZ, double MaxZ) ComputeStats(List<Dictionary<string, double>> pts)
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
        double sumZ = 0;

        foreach (var p in pts)
        {
            var x = p["x"]; var y = p["y"]; var z = p["z"];
            if (x < minX) minX = x; if (x > maxX) maxX = x;
            if (y < minY) minY = y; if (y > maxY) maxY = y;
            if (z < minZ) minZ = z; if (z > maxZ) maxZ = z;
            sumZ += z;
        }

        var avgZ = pts.Count > 0 ? (sumZ / pts.Count) : 0;
        return (maxX - minX, maxY - minY, maxZ - minZ, avgZ, minZ, maxZ);
    }

    public static int DetectDeployIndex(List<Dictionary<string, double>> pts)
    {
        if (pts.Count < 10) return -1;

        double bestJump = 0;
        int bestIdx = -1;

        for (int i = 2; i < pts.Count; i++)
        {
            double z0 = pts[i - 2]["z"];
            double z1 = pts[i - 1]["z"];
            double z2 = pts[i]["z"];

            double dz1 = z1 - z0;
            double dz2 = z2 - z1;

            double jump = dz2 - dz1;

            if (dz1 < -5 && jump > bestJump)
            {
                bestJump = jump;
                bestIdx = i - 1;
            }
        }

        return bestIdx;
    }

    public static bool TryExtractPath(object val, out List<Dictionary<string, double>> points, out string kind)
    {
        points = new List<Dictionary<string, double>>();
        kind = "";

        if (val is IEnumerable en && val is not string)
        {
            int i = 0;
            foreach (var item in en)
            {
                if (i++ > 15000) break;
                if (item is null || item is string) continue;

                if (TryExtractXYZDeep(item, 4, out var x, out var y, out var z))
                {
                    points.Add(new Dictionary<string, double> { ["x"] = x, ["y"] = y, ["z"] = z });
                    continue;
                }

                if (item is IEnumerable sub && item is not string)
                {
                    if (TryExtractXYZFromEnumerable(sub, out x, out y, out z))
                        points.Add(new Dictionary<string, double> { ["x"] = x, ["y"] = y, ["z"] = z });
                }
            }

            if (points.Count >= 2)
            {
                kind = "IEnumerablePoints";
                return true;
            }

            points.Clear();
        }

        if (TryExtractStartEnd(val, out var sx, out var sy, out var sz, out var ex, out var ey, out var ez))
        {
            points.Add(new Dictionary<string, double> { ["x"] = sx, ["y"] = sy, ["z"] = sz });
            points.Add(new Dictionary<string, double> { ["x"] = ex, ["y"] = ey, ["z"] = ez });
            kind = "StartEnd";
            return true;
        }

        return false;
    }

    static bool TryExtractXYZFromEnumerable(IEnumerable en, out double x, out double y, out double z)
    {
        x = y = z = 0;
        var tmp = new List<double>(3);

        foreach (var it in en)
        {
            if (it is null) continue;
            if (ReflectionUtil.TryConvertToDouble(it, out var d))
                tmp.Add(d);

            if (tmp.Count >= 3) break;
        }

        if (tmp.Count >= 3)
        {
            x = tmp[0]; y = tmp[1]; z = tmp[2];
            return true;
        }

        return false;
    }

    static bool TryExtractStartEnd(object obj,
        out double sx, out double sy, out double sz,
        out double ex, out double ey, out double ez)
    {
        sx = sy = sz = ex = ey = ez = 0;

        var startNames = new[] { "Start", "StartLocation", "StartPos", "StartPosition" };
        var endNames = new[] { "End", "EndLocation", "EndPos", "EndPosition" };

        object? startObj = null;
        object? endObj = null;

        foreach (var n in startNames)
            if (ReflectionUtil.TryGetObjMember(obj, n, out var v) && v != null) { startObj = v; break; }

        foreach (var n in endNames)
            if (ReflectionUtil.TryGetObjMember(obj, n, out var v) && v != null) { endObj = v; break; }

        if (startObj == null || endObj == null) return false;

        if (!TryExtractXYZDeep(startObj, 4, out sx, out sy, out sz)) return false;
        if (!TryExtractXYZDeep(endObj, 4, out ex, out ey, out ez)) return false;

        return true;
    }

    public static bool TryExtractXYZDeep(object obj, int maxDepth, out double x, out double y, out double z)
    {
        x = y = z = 0;
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        return TryExtractXYZDeepInner(obj, maxDepth, visited, out x, out y, out z);
    }

    static bool TryExtractXYZDeepInner(object obj, int depth, HashSet<object> visited, out double x, out double y, out double z)
    {
        x = y = z = 0;

        if (obj is null) return false;
        if (obj is string) return false;

        var t = obj.GetType();
        if (t.IsPrimitive || obj is decimal) return false;
        if (!visited.Add(obj)) return false;

        if (ReflectionUtil.TryGetNumericMember(obj, "X", out x) &&
            ReflectionUtil.TryGetNumericMember(obj, "Y", out y) &&
            ReflectionUtil.TryGetNumericMember(obj, "Z", out z))
            return true;

        var containers = new[]
        {
            "Location","RelativeLocation","Translation","Vector","Center","Position","Pos","Value",
            "ReplicatedMovement","Movement","Transform","RootComponent","UpdatedComponent"
        };

        foreach (var c in containers)
        {
            if (ReflectionUtil.TryGetObjMember(obj, c, out var mid) && mid != null)
            {
                if (TryExtractXYZDeepInner(mid, depth - 1, visited, out x, out y, out z))
                    return true;
            }
        }

        if (depth <= 0) return false;

        int scanned = 0;
        foreach (var (_, val) in GraphWalker.EnumerateMembers(obj))
        {
            if (val is null || val is string) continue;

            var vt = val.GetType();
            if (vt.IsPrimitive || val is decimal) continue;

            if (TryExtractXYZDeepInner(val, depth - 1, visited, out x, out y, out z))
                return true;

            if (++scanned >= 24) break;
        }

        return false;
    }
}
