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
                    Console.WriteLine(
                        $"Tysha {TyshaVersion.Value}: nothing to do yet, the microphone listener comes with DM-CORE-005");
                    return 0;
                case LaunchKind.PrintVersion:
                    Console.WriteLine($"Tysha {TyshaVersion.Value}");
                    return 0;
                default:
                    Console.Error.WriteLine($"Tysha: unknown arguments: {command.Arguments}");
                    // EX_USAGE, the same as on the Mac.
                    return 64;
            }
        }
    }
}
