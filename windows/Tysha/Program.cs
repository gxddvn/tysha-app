using System;
using TyshaCore;

namespace Tysha
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            var command = LaunchCommand.Parse(args);
            switch (command.Kind)
            {
                case LaunchKind.Run:
                    // The microphone and Discord are joined by DM-CORE-007; until then the run would never end.
                    Console.WriteLine($"Tysha {TyshaVersion.Value}: nothing to do yet, DM-CORE-007 joins the microphone and Discord. "
                        + "To see what Tysha sees: Tysha.exe microphone watch, Tysha.exe discord watch");
                    return 0;
                case LaunchKind.PrintVersion:
                    Console.WriteLine($"Tysha {TyshaVersion.Value}");
                    return 0;
                case LaunchKind.Microphone:
                    return MicrophoneDiagnosis.Run(command);
                case LaunchKind.Discord:
                    return DiscordDiagnosis.Run(command);
                default:
                    Console.Error.WriteLine($"Tysha: unknown arguments: {command.Arguments}");
                    // EX_USAGE, the same as on the Mac.
                    return 64;
            }
        }
    }
}
