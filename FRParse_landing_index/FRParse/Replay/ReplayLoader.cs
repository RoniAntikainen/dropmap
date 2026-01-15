using System;
using System.IO;
using FortniteReplayReader;
using Microsoft.Extensions.Logging;
using Unreal.Core.Models.Enums;

namespace FRParse.Replay;

public static class ReplayLoader
{
    public static object ReadReplayOrThrow(string replayPath, ParseMode mode)
    {
        if (string.IsNullOrWhiteSpace(replayPath))
            throw new ArgumentException("Puuttuu: --replay <file.replay>");

        if (!File.Exists(replayPath))
            throw new FileNotFoundException("Replay-tiedostoa ei löydy: " + replayPath);

        using var loggerFactory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Warning));
        var logger = loggerFactory.CreateLogger("FRParse");

        var reader = new ReplayReader(logger, mode);
        return reader.ReadReplay(replayPath);
    }
}
