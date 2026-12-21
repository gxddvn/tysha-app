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
                    // Only the audio sessions of Windows: Tysha.exe has no other way to see the microphone.
                    return Background.Run(new Settings());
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
