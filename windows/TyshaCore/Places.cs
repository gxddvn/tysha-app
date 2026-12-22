using System;
using System.Collections.Generic;
using System.Globalization;

namespace TyshaCore
{
    /// <summary>
    /// Where everything of the installed Tysha is, and what is written into the registry: the same as Places.swift. All of it
    /// belongs to this user alone, so the installation asks for no administrator, as ~/Applications on the Mac (DM-APP-006).
    /// </summary>
    public sealed class Places
    {
        /// <summary>The keys under HKEY_CURRENT_USER.</summary>
        public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string UninstallKeys = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        /// <summary>Where Windows keeps the switch of Settings → Apps → Startup, once the owner has touched it.</summary>
        public const string StartupApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        /// <summary>Where Windows 11 keeps what it knows of each icon next to the clock, for example that the owner has dragged
        /// it out from under the arrow.</summary>
        public const string NotifyIconSettingsKey = @"Control Panel\NotifyIconSettings";
        /// <summary>FOLDERID_LocalAppData: Windows may write a path in it with this instead of the folder.</summary>
        public const string LocalAppDataId = "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}";

        /// <param name="localAppData">%LOCALAPPDATA%.</param>
        /// <param name="startMenu">The folder Programs of the Start menu of this user, in %APPDATA%.</param>
        public Places(string localAppData, string startMenu, Settings settings)
        {
            var name = settings.Name;
            this.localAppData = localAppData;
            ProgramFolder = Join(localAppData, "Programs", name);
            Program = Join(ProgramFolder, name + ".exe");
            Folder = Join(localAppData, name);
            Log = Join(Folder, name + ".log");
            OldLog = Join(Folder, name + ".old.log");
            Preferences = Join(Folder, TyshaCore.Preferences.FileName);
            Shortcut = Join(startMenu, name + ".lnk");
            ValueName = name;
            UninstallKey = UninstallKeys + @"\" + name;
            projectPage = settings.ProjectPage;
        }

        private readonly string localAppData;
        private readonly string projectPage;

        /// <summary>The program. In the folder of Windows for the programs of one user, %LOCALAPPDATA%\Programs, apart from
        /// the marks: a failed update cannot touch them.</summary>
        public string Program { get; }
        public string ProgramFolder { get; }
        /// <summary>The marks, the log and the choices of the menu, as since DM-CORE-007.</summary>
        public string Folder { get; }
        public string Log { get; }
        public string OldLog { get; }
        public string Preferences { get; }
        public string Shortcut { get; }

        /// <summary>The name of the value in RunKey and StartupApprovedKey.</summary>
        public string ValueName { get; }

        /// <summary>The key of Settings → Apps.</summary>
        public string UninstallKey { get; }

        /// <summary>All the files and folders that an installed Tysha leaves on the disk. The folder holds the log, the old
        /// log, the marks, the choices and the copies of the diagnosis.</summary>
        public IReadOnlyList<string> Files => new[] { Shortcut, Program, ProgramFolder, Folder };

        /// <summary>What Windows runs at login: the watchdog, which runs Tysha and starts it again after a crash.</summary>
        public string RunCommand => $"\"{Program}\" {LaunchCommand.WatchdogWord}";

        /// <summary>What Settings → Apps shows and runs. Names of Windows, see "Uninstall Registry Key" in its documentation.</summary>
        /// <param name="sizeBytes">Of the program.</param>
        /// <param name="today">The day of the installation.</param>
        public IReadOnlyList<(string Name, object Value)> UninstallValues(string version, long sizeBytes, DateTime today) => new (string, object)[]
        {
            ("DisplayName", ValueName),
            ("DisplayVersion", version),
            // The path alone, as most programs write it: Windows takes the first icon of the file.
            ("DisplayIcon", Program),
            ("InstallLocation", ProgramFolder),
            ("InstallDate", today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)),
            // The windows of the removal: Windows itself asks nothing in its Control Panel.
            ("UninstallString", $"\"{Program}\" {LaunchCommand.RemoveWord}"),
            ("QuietUninstallString", $"\"{Program}\" {LaunchCommand.UninstallWord}"),
            ("URLInfoAbout", projectPage),
            // In kilobytes, as Windows counts it there.
            ("EstimatedSize", (int)Math.Max(1, (sizeBytes + 1023) / 1024)),
            // There is nothing to change or repair: only Uninstall.
            ("NoModify", 1),
            ("NoRepair", 1),
        };

        /// <summary>Paths of Windows, also when the tests run on the Mac, where Path.Combine joins with '/'.</summary>
        private static string Join(string folder, params string[] names) => folder.TrimEnd('\\') + "\\" + string.Join("\\", names);

        /// <summary>Whether a path that Windows wrote down for an icon next to the clock is the installed program. Windows may
        /// put the known folder in front instead of %LOCALAPPDATA% itself.</summary>
        public bool IsTheProgram(string? path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            var full = path!.StartsWith(LocalAppDataId, StringComparison.OrdinalIgnoreCase)
                ? localAppData.TrimEnd('\\') + path.Substring(LocalAppDataId.Length)
                : path;
            return string.Equals(full, Program, StringComparison.OrdinalIgnoreCase);
        }
    }
}
