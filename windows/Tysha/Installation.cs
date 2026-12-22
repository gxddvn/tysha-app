using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Puts Tysha in its place, has Windows start it at login, and takes it away again: the same as Installation.swift
    /// (DM-APP-006). Both ways of installing end here, the windows of an opened copy and "--install", so they cannot drift
    /// apart. Everything takes its time, up to 15 s when Discord is slow, and must not run in the Tysha that turns off the
    /// headphones: it would have to stop itself.
    /// </summary>
    internal sealed class Installation
    {
        /// <summary>Paths for the hidden cmd.exe that removes the program after its own process has ended.</summary>
        private const string ProgramVariable = "TYSHA_REMOVE_PROGRAM";
        private const string FolderVariable = "TYSHA_REMOVE_FOLDER";

        private readonly Settings settings;

        public Installation(Settings settings)
        {
            this.settings = settings;
            Places = new Places(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs), settings);
        }

        public Places Places { get; }

        /// <summary>The program this process runs from: the downloaded copy, or the installed one.</summary>
        public static string Own => Path.GetFullPath(Assembly.GetEntryAssembly()!.Location);

        /// <summary>Whether this process is the installed program.</summary>
        public bool IsInItsPlace => string.Equals(Own, Path.GetFullPath(Places.Program), StringComparison.OrdinalIgnoreCase);

        /// <summary>From the properties of its file, as the Mac reads Info.plist. Null when none is installed or what is there
        /// cannot be read.</summary>
        public string? InstalledVersion
        {
            get
            {
                try
                {
                    if (!File.Exists(Places.Program)) return null;
                    var version = FileVersionInfo.GetVersionInfo(Places.Program).ProductVersion;
                    return string.IsNullOrEmpty(version) ? null : version;
                }
                catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
                {
                    return null;
                }
            }
        }

        /// <summary>Whether Windows has been told to start the watchdog at login. Whether the owner has switched it off in
        /// Settings → Apps → Startup is the owner's choice, and nothing here changes it.</summary>
        public bool StartsAtLogin
        {
            get
            {
                using var run = Registry.CurrentUser.OpenSubKey(Places.RunKey);
                return run?.GetValue(Places.ValueName) is string command
                    && string.Equals(command, Places.RunCommand, StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>Tysha or its watchdog.</summary>
        public bool IsRunning => Running.IsAny(settings);

        /// <summary>Installs the program this process runs from, also over another version.</summary>
        /// <param name="beforeStart">Runs once everything is in its place, right before the new Tysha starts.</param>
        /// <exception cref="InstallationProblem">Kind DoesNotStop or DoesNotStart.</exception>
        public void Install(Action? beforeStart = null)
        {
            var own = Own;
            var isInItsPlace = IsInItsPlace;
            var fresh = Places.Program + ".new";
            try
            {
                // Everything that may fail comes before the stop: then the installed version just goes on.
                Directory.CreateDirectory(Places.ProgramFolder);
                Directory.CreateDirectory(Path.GetDirectoryName(Places.Shortcut)!);
                // The bytes, not the file: so the copy does not get the mark "downloaded from the internet" (Zone.Identifier)
                // of the downloaded one, as forgetDownload on the Mac. By now the person has let Windows open the file and
                // has pressed Install.
                if (!isInItsPlace) File.WriteAllBytes(fresh, File.ReadAllBytes(own));
                try
                {
                    Stop();
                }
                catch (InstallationProblem)
                {
                    // Tysha and its watchdog have heard the stop and end once Discord answers, and nobody would start them
                    // again: the installed version has to go on, as when anything else fails.
                    WaitUntil(() => !IsRunning);
                    Start();
                    throw;
                }
                try
                {
                    if (!isInItsPlace) Replace(fresh, Places.Program);
                    Register();
                    beforeStart?.Invoke();
                }
                catch
                {
                    // Whatever is in its place now has to go on.
                    Start();
                    throw;
                }
                if (!Start()) throw new InstallationProblem(InstallationProblemKind.DoesNotStart);
                // Enough to see one that ends at once.
                Thread.Sleep(1000);
                if (!WaitUntil(() => Running.IsTysha(settings))) throw new InstallationProblem(InstallationProblemKind.DoesNotStart);
            }
            finally
            {
                try
                {
                    File.Delete(fresh);
                }
                catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
                {
                    // Only a copy that was not needed.
                }
            }
        }

        /// <summary>Starts the watchdog of the installed program, as Windows does at login. When Tysha runs already, this
        /// changes nothing.</summary>
        /// <returns>Whether Windows has started it.</returns>
        public bool Start()
        {
            if (IsRunning) return true;
            try
            {
                using (StartedProcess.Start(Places.Program, LaunchCommand.WatchdogWord, directory: Places.ProgramFolder))
                {
                }
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        public sealed class Removed
        {
            public Removed(IReadOnlyList<string> things, bool leavesHeadphonesOff, bool isRemovedLater)
            {
                Things = things;
                LeavesHeadphonesOff = leavesHeadphonesOff;
                IsRemovedLater = isRemovedLater;
            }

            /// <summary>The files, folders, values and keys that were there.</summary>
            public IReadOnlyList<string> Things { get; }

            /// <summary>Tysha has turned them off and could not put them back.</summary>
            public bool LeavesHeadphonesOff { get; }

            /// <summary>This process is the installed program: a hidden cmd.exe removes it once this process has ended.</summary>
            public bool IsRemovedLater { get; }
        }

        /// <summary>Stops Tysha, so that it puts the headphones back, and removes everything that the installation has
        /// brought, and what Windows has written down about its icon next to the clock.</summary>
        public Removed Remove()
        {
            Stop();
            var leavesHeadphonesOff = File.Exists(new TurnedOffMark(Places.Folder).File);
            var things = new List<string>();
            // The files first: if one cannot be deleted, Tysha stays in Settings → Apps and can be removed again.
            var isRemovedLater = IsInItsPlace;
            foreach (var place in Places.Files)
            {
                // This process runs from the program, and Windows does not let a running program be deleted.
                if (isRemovedLater && (place == Places.Program || place == Places.ProgramFolder)) continue;
                if (File.Exists(place))
                {
                    Retry(() => File.Delete(place));
                    things.Add(place);
                }
                else if (Directory.Exists(place))
                {
                    Retry(() => Directory.Delete(place, recursive: true));
                    things.Add(place);
                }
            }
            if (DeleteValue(Places.RunKey, Places.ValueName)) things.Add($@"HKCU\{Places.RunKey}\{Places.ValueName}");
            if (DeleteValue(Places.StartupApprovedKey, Places.ValueName)) things.Add($@"HKCU\{Places.StartupApprovedKey}\{Places.ValueName}");
            if (DeleteKey(Places.UninstallKey)) things.Add($@"HKCU\{Places.UninstallKey}");
            foreach (var icon in IconKeys())
                if (DeleteKey(icon)) things.Add($@"HKCU\{icon}");
            if (isRemovedLater) things.Add(Places.Program);
            return new Removed(things, leavesHeadphonesOff, isRemovedLater);
        }

        /// <summary>
        /// The program cannot delete its own file while it runs. A hidden cmd.exe tries to, once a second for up to ten
        /// seconds, and removes the folder as soon as the file is gone, so that an installation right after finds nothing of
        /// it at work. Call it right before this process ends. The paths go in variables of the environment, so that no letter
        /// of a user name can break the command; the command itself has no other percent sign, and /v:off keeps "!" a letter.
        /// </summary>
        public void RemoveProgramAfterThisProcess()
        {
            Environment.SetEnvironmentVariable(ProgramVariable, Places.Program);
            Environment.SetEnvironmentVariable(FolderVariable, Places.ProgramFolder);
            var program = $"\"%{ProgramVariable}%\"";
            var tries = string.Concat(System.Linq.Enumerable.Repeat($"(if exist {program} (ping -n 2 127.0.0.1 >nul & del /f /q {program} 2>nul ) ) & ", 10));
            var command = $"/d /v:off /c {tries}if not exist {program} rmdir /s /q \"%{FolderVariable}%\" 2>nul";
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            using (StartedProcess.Start(cmd, command, withoutWindow: true, directory: Path.GetTempPath()))
            {
            }
        }

        // The stop

        /// <summary>Never by force: Tysha puts the headphones back before it ends.</summary>
        private void Stop()
        {
            if (!IsRunning) return;
            using var stop = Running.StopEvent(settings);
            stop.Set();
            try
            {
                if (!WaitUntil(() => !IsRunning)) throw new InstallationProblem(InstallationProblemKind.DoesNotStop);
            }
            finally
            {
                // Otherwise the next Tysha would stop at once.
                stop.Reset();
            }
        }

        // The places

        /// <summary>In one move, so there is always one of the two. A process that has just ended may still hold the old file
        /// for a moment.</summary>
        private static void Replace(string fresh, string old)
        {
            var clock = Stopwatch.StartNew();
            while (true)
            {
                if (NativeMethods.MoveFileEx(fresh, old, NativeMethods.MoveReplaceExisting | NativeMethods.MoveWriteThrough)) return;
                var error = Marshal.GetLastWin32Error();
                // ERROR_ACCESS_DENIED and ERROR_SHARING_VIOLATION: still in use.
                if ((error != 5 && error != 32) || clock.Elapsed.TotalSeconds > 5) throw new Win32Exception(error);
                Thread.Sleep(100);
            }
        }

        private void Register()
        {
            using (var run = Registry.CurrentUser.CreateSubKey(Places.RunKey))
                run.SetValue(Places.ValueName, Places.RunCommand, RegistryValueKind.String);
            using (var key = Registry.CurrentUser.CreateSubKey(Places.UninstallKey))
            {
                foreach (var (name, value) in Places.UninstallValues(TyshaVersion.Value, new FileInfo(Places.Program).Length, DateTime.Today))
                    key.SetValue(name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
            }
            Shortcut.Write(Places.Shortcut, Places.Program, settings.Name);
            // Windows remembers the icon of a file it has shown once. Without this an update from 1.0.0, which had none, would
            // keep the empty one in the Start menu.
            NativeMethods.SHChangeNotify(NativeMethods.IconsChanged, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>The keys in which Windows 11 remembers the icon of the installed program next to the clock.</summary>
        private IEnumerable<string> IconKeys()
        {
            var found = new List<string>();
            using var icons = Registry.CurrentUser.OpenSubKey(Places.NotifyIconSettingsKey);
            if (icons == null) return found;
            foreach (var name in icons.GetSubKeyNames())
            {
                using var icon = icons.OpenSubKey(name);
                if (Places.IsTheProgram(icon?.GetValue("ExecutablePath") as string)) found.Add($@"{Places.NotifyIconSettingsKey}\{name}");
            }
            return found;
        }

        private static bool DeleteValue(string key, string name)
        {
            using var opened = Registry.CurrentUser.OpenSubKey(key, writable: true);
            if (opened?.GetValue(name) == null) return false;
            opened.DeleteValue(name, throwOnMissingValue: false);
            return true;
        }

        private static bool DeleteKey(string key)
        {
            using (var opened = Registry.CurrentUser.OpenSubKey(key))
                if (opened == null) return false;
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            return true;
        }

        /// <summary>An antivirus or the search of Windows may hold a file for a moment.</summary>
        private static void Retry(Action delete)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    delete();
                    return;
                }
                catch (Exception failure) when ((failure is IOException || failure is UnauthorizedAccessException) && attempt < 20)
                {
                    Thread.Sleep(100);
                }
            }
        }

        /// <summary>Usually 0.3 s is enough, but Discord may be slow to answer.</summary>
        private bool WaitUntil(Func<bool> isSo)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < settings.StopWaitSeconds)
            {
                if (isSo()) return true;
                Thread.Sleep(100);
            }
            return isSo();
        }
    }
}
