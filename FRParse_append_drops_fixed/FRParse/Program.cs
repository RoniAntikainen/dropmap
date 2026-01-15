using System;
using System.Globalization;
using System.Linq;
using FRParse.Commands;

namespace FRParse;

class Program
{
    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        if (args.Length == 0)
            return Cli.HelpOk();

        var cmd = args[0].Trim().ToLowerInvariant();
        var rest = args.Skip(1).ToArray();

        try
        {
            return cmd switch
            {
                "help" or "--help" or "-h" => Cli.HelpOk(),

                "api"                  => ApiCommand.Run(),
                "probe"                => ProbeCommand.Run(rest),
                "extract"              => ExtractScanCommand.Run(rest),
                "extract-map"          => ExtractMapCommand.Run(rest),
                "extract-bus"          => ExtractBusCommand.Run(rest),
                "extract-drop"         => ExtractDropCommand.Run(rest),
                "extract-drop-summary" => ExtractDropSummaryCommand.Run(rest),
                "append-drops"         => AppendDropsCommand.Run(rest),
                "print-drop-top"       => PrintDropTopCommand.Run(rest),

                "best-drop"            => BestDropCommand.Run(rest),
                "export-drops"         => ExportDropsCommand.Run(rest),
                "build-landing-index"  => BuildLandingIndexCommand.Run(rest),
                "query-landing"        => QueryLandingCommand.Run(rest),

                _ => Cli.Fail($"Tuntematon komento: {cmd}")
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine("ERROR: " + ex);
            return 2;
        }
    }
}

static class Cli
{
    public static int HelpOk()
    {
        PrintHelp();
        return 0;
    }

    public static void PrintHelp()
    {
        Console.WriteLine(@"
Käyttö:

  dotnet run -- api

  dotnet run -- probe --replay <file.replay> [--mode Full] [--out probe_hits.txt]

  dotnet run -- extract --replay <file.replay> [--mode Full]
    -> scan_all_fields.json

  dotnet run -- extract-map --replay <file.replay> [--mode Full]
    -> bus_path.json, safezones.json, mapdata_core.json, candidates_map_keywords.json

  dotnet run -- extract-bus --replay <file.replay> [--mode Full] [--out bus_candidates_points.json]
    -> etsii flightpath-ehdokkaita GEOMETRIAN perusteella.

  dotnet run -- extract-drop --replay <file.replay> [--mode Full] [--out drop_candidates.json]
    -> etsii laskeutumispolkuja (deploy+landing) GEOMETRIAN perusteella.

  dotnet run -- extract-drop-summary --replay <file.replay> [--mode Full] [--out drop_summary.json]
    -> deploy+landing per PlayerData[i].Locations.

  dotnet run -- append-drops --replay <file.replay> --out drops_dataset.jsonl [--mode Full] [--source Tallennettu.replay]
    -> replay suoraan JSONL-datasettiin (1 rivi / pelaaja / drop)

  dotnet run -- print-drop-top --in drop_summary.json [--top 15]
    -> tulostaa TOP-listan deploy->landing 2D etäisyyden mukaan

  dotnet run -- best-drop --in drop_summary.json --targetX <x> --targetY <y> [--top 15]
    -> listaa parhaat dropit targetiin (land->target2D minimointi, lisäfiltterit ja painot)

  dotnet run -- export-drops --in drop_summary.json --out drops_dataset.jsonl --source Tallennettu.replay
    -> appendaa drop_summaryn rivit JSONL-datasettiin useita replaytä varten

  dotnet run -- build-landing-index --in drops_dataset.jsonl --out landing_index.json [--cell 500]
    -> rakentaa landing-soluihin perustuvan indeksin (tarkoitettu miljoonille riveille)

  dotnet run -- query-landing --index landing_index.json --targetX <x> --targetY <y> [--radius 1000] [--top 15]
    -> hakee targetin lähellä olevat landing-solut ja niihin liittyvät parhaat deploy-solut (autoglider)

  dotnet run -- help
  dotnet run -- --help
  dotnet run -- -h
");
    }

    public static int Fail(string msg)
    {
        Console.WriteLine("ERROR: " + msg);
        PrintHelp();
        return 1;
    }
}
