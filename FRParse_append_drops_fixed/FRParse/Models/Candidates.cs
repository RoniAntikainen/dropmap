using System.Collections.Generic;

namespace FRParse.Models;

public sealed class Candidate
{
    public string Path = "";
    public string ValueType = "";
    public string Kind = "";
    public int PointCount;
    public double Score;
    public double SpanX, SpanY, SpanZ;
    public double AvgZ, MinZ, MaxZ;
    public List<Dictionary<string, double>> FirstPoints = new();
    public List<Dictionary<string, double>> Points = new();

    public object ToDto() => new Dictionary<string, object?>
    {
        ["path"] = Path,
        ["valueType"] = ValueType,
        ["kind"] = Kind,
        ["pointCount"] = PointCount,
        ["score"] = Score,
        ["spanX"] = SpanX,
        ["spanY"] = SpanY,
        ["spanZ"] = SpanZ,
        ["avgZ"] = AvgZ,
        ["minZ"] = MinZ,
        ["maxZ"] = MaxZ,
        ["firstPoints"] = FirstPoints,
        ["points"] = Points
    };
}

public sealed class DropCandidate
{
    public string Path = "";
    public string ValueType = "";
    public string Kind = "";
    public int PointCount;
    public double Score;

    public double SpanX, SpanY, SpanZ;
    public double AvgZ, MinZ, MaxZ;

    public double StartZ, EndZ, DropZ;

    public Dictionary<string, double> Start = new();
    public Dictionary<string, double> End = new();

    public int DeployIndex;
    public Dictionary<string, double>? Deploy;

    public List<Dictionary<string, double>> Points = new();

    public object ToDto() => new Dictionary<string, object?>
    {
        ["path"] = Path,
        ["valueType"] = ValueType,
        ["kind"] = Kind,
        ["pointCount"] = PointCount,
        ["score"] = Score,
        ["start"] = Start,
        ["end"] = End,
        ["startZ"] = StartZ,
        ["endZ"] = EndZ,
        ["dropZ"] = DropZ,
        ["spanX"] = SpanX,
        ["spanY"] = SpanY,
        ["spanZ"] = SpanZ,
        ["avgZ"] = AvgZ,
        ["minZ"] = MinZ,
        ["maxZ"] = MaxZ,
        ["deployIndex"] = DeployIndex,
        ["deploy"] = Deploy,
        ["points"] = Points
    };
}
