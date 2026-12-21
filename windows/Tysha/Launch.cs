using System;
using System.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// What each word Tysha.exe is started with starts, the same as main.swift. Shared with the check with a fake microphone
    /// (windows/FakeMicrophone), which passes its microphone for "--run". Tysha.exe passes none: its only microphone is the
    /// audio sessions of Windows.
    /// </summary>
    internal static class Launch
    {
        /// <param name="open">How "--run" sees the microphone; the audio sessions of Windows when null.</param>
        /// <param name="watching">What the first line of the log of "--run" says that Tysha watches.</param>
        /// <param name="withDriver">Gets the driver of "--run" once it runs.</param>
        public static int Run(string[] args, MicrophoneOpener? open = null, string? watching = null, Action<DictationDriver>? withDriver = null)
        {
            var command = LaunchCommand.Parse(args);
            var settings = new Settings();
            switch (command.Kind)
            {
                case LaunchKind.OpenedByHand:
                    return WithWindows(() => OpenedByHand.Handle(settings));
                case LaunchKind.Remove:
                    return WithWindows(() => OpenedByHand.Remove(settings));
                case LaunchKind.Run:
                    return Background.Run(settings, open, watching, withDriver);
                case LaunchKind.Watchdog:
                    return Watchdog.Run(settings);
                case LaunchKind.Install:
                    return Install(settings);
                case LaunchKind.Uninstall:
                    return Uninstall(settings);
                case LaunchKind.PrintVersion:
                    Console.WriteLine($"Tysha {TyshaVersion.Value}");
                    return ExitCodes.Stopped;
                case LaunchKind.Microphone:
                    if (command.Microphone == MicrophoneCheckCommand.Watch) HearCtrlC(command);
                    return MicrophoneDiagnosis.Run(command);
                case LaunchKind.Discord:
                    if (command.Discord == DiscordCheckCommand.Watch) HearCtrlC(command);
                    return DiscordDiagnosis.Run(command);
                default:
                    Console.Error.WriteLine($"Tysha: unknown arguments: {command.Arguments}");
                    return ExitCodes.UnknownArguments;
            }
        }

        /// <summary>"--install": the windows without the windows, as scripts/tysha.sh install on the Mac.</summary>
        private static int Install(Settings settings)
        {
            var installation = new Installation(settings);
            try
            {
                installation.Install();
                Console.WriteLine($"installed {installation.Places.Program}");
                return ExitCodes.Stopped;
            }
            catch (Exception failure)
            {
                return Fail(InstallationProblem.Of(failure));
            }
        }

        /// <summary>"--uninstall", also the QuietUninstallString of Settings → Apps.</summary>
        private static int Uninstall(Settings settings)
        {
            var installation = new Installation(settings);
            try
            {
                var removed = installation.Remove();
                if (removed.LeavesHeadphonesOff) Console.WriteLine(new Texts(Language.English).RemovedText(leavesHeadphonesOff: true));
                foreach (var thing in removed.Things) Console.WriteLine($"removed {thing}");
                if (removed.Things.Count == 0) Console.WriteLine("Tysha is not installed, there is nothing to remove.");
                if (removed.IsRemovedLater) installation.RemoveProgramAfterThisProcess();
                return ExitCodes.Stopped;
            }
            catch (Exception failure)
            {
                return Fail(InstallationProblem.Of(failure));
            }
        }

        /// <summary>Tysha.exe has no console of its own, so Ctrl+C in the terminal would not reach a watch that runs until it:
        /// it joins the console of the terminal. Only then, so that every other diagnosis prints exactly as before.</summary>
        private static void HearCtrlC(LaunchCommand command)
        {
            if (command.Seconds == null) NativeMethods.AttachConsole(NativeMethods.AttachParentProcess);
        }

        private static int Fail(InstallationProblem problem)
        {
            Console.Error.WriteLine(new Texts(Language.English).Text(problem));
            return ExitCodes.Failed;
        }

        /// <summary>The windows and the shortcut want a single-threaded apartment, and the main thread of the program has
        /// none: the normal run holds its mutex on it.</summary>
        private static int WithWindows(Func<int> work)
        {
            var result = ExitCodes.Failed;
            var thread = new Thread(() => result = work()) { Name = "windows" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return result;
        }
    }
}
