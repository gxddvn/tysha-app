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
                    // The listener has nobody to tell before Discord comes with DM-CORE-006, and the run would never end.
                    Console.WriteLine($"Tysha {TyshaVersion.Value}: nothing to do yet, Discord comes with DM-CORE-006. "
                        + "To see what Tysha sees of the microphone: Tysha.exe microphone watch");
                    return 0;
                case LaunchKind.PrintVersion:
                    Console.WriteLine($"Tysha {TyshaVersion.Value}");
                    return 0;
                case LaunchKind.Microphone:
                    return MicrophoneDiagnosis.Run(command);
                default:
                    Console.Error.WriteLine($"Tysha: unknown arguments: {command.Arguments}");
                    // EX_USAGE, the same as on the Mac.
                    return 64;
            }
        }
    }
}
