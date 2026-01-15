using System;
using System.Linq;
using System.Reflection;
using FortniteReplayReader;
using Unreal.Core.Models.Enums;

namespace FRParse.Commands;

public static class ApiCommand
{
    public static int Run()
    {
        var t = typeof(ReplayReader);

        Console.WriteLine("ReplayReader constructors:");
        foreach (var c in t.GetConstructors(BindingFlags.Public | BindingFlags.Instance))
        {
            var ps = c.GetParameters();
            Console.WriteLine("  .ctor(" + string.Join(", ", ps.Select(p => $"{p.ParameterType.FullName} {p.Name}")) + ")");
        }

        Console.WriteLine("\nReadReplay overloads:");
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.Name == "ReadReplay"))
        {
            var ps = m.GetParameters();
            Console.WriteLine("  ReadReplay(" + string.Join(", ", ps.Select(p => $"{p.ParameterType.FullName} {p.Name}")) + ")");
        }

        Console.WriteLine("\nParseMode values:");
        foreach (var n in Enum.GetNames(typeof(ParseMode)))
            Console.WriteLine("  " + n);

        return 0;
    }
}
