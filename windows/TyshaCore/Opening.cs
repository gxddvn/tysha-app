using System;

namespace TyshaCore
{
    public enum OpeningKind
    {
        Install,
        Update,
        StartInstalled,
        TellItRuns,
    }

    /// <summary>
    /// What has to happen when a person opens a copy of Tysha: the downloaded file, or the installed one from the Start menu.
    /// The same as Opening.swift.
    /// </summary>
    public sealed class Opening : IEquatable<Opening>
    {
        public static readonly Opening Install = new Opening(OpeningKind.Install, null);
        public static readonly Opening StartInstalled = new Opening(OpeningKind.StartInstalled, null);

        private Opening(OpeningKind kind, string? version)
        {
            Kind = kind;
            Version = version;
        }

        public OpeningKind Kind { get; }

        /// <summary>For Update: the version that is there now. For TellItRuns: the one that is running.</summary>
        public string? Version { get; }

        public static Opening Update(string installed) => new Opening(OpeningKind.Update, installed);

        public static Opening TellItRuns(string version) => new Opening(OpeningKind.TellItRuns, version);

        /// <param name="version">Of the opened copy.</param>
        /// <param name="installedVersion">Null when none is installed or what is there cannot be read.</param>
        /// <param name="startsAtLogin">Whether Windows has been told to start it.</param>
        /// <param name="isRunning">Whether Tysha or its watchdog runs.</param>
        public static Opening Decide(string version, string? installedVersion, bool startsAtLogin, bool isRunning)
        {
            // Without the autostart the installation is not complete, for example when someone has copied the file by hand.
            if (installedVersion == null || !startsAtLogin) return Install;
            // An older copy changes nothing, and neither does another build of the same version.
            if (Versions.Compare(version, installedVersion) > 0) return Update(installedVersion);
            return isRunning ? TellItRuns(installedVersion) : StartInstalled;
        }

        public bool Equals(Opening? other) =>
            other is not null && Kind == other.Kind && string.Equals(Version, other.Version, StringComparison.Ordinal);

        public override bool Equals(object? obj) => Equals(obj as Opening);

        public override int GetHashCode() => ((int)Kind * 397) ^ (Version == null ? 0 : StringComparer.Ordinal.GetHashCode(Version));

        public override string ToString() => Version == null ? Kind.ToString() : $"{Kind}({Version})";
    }

    /// <summary>Versions compared as Swift compares them with the option .numeric: the numbers in them as numbers, so 1.10.0
    /// is newer than 1.9.0.</summary>
    public static class Versions
    {
        /// <returns>Less than 0 when a is older than b, 0 when they are the same, more than 0 when a is newer.</returns>
        public static int Compare(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    var startA = i;
                    var startB = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    var numberA = a.Substring(startA, i - startA).TrimStart('0');
                    var numberB = b.Substring(startB, j - startB).TrimStart('0');
                    if (numberA.Length != numberB.Length) return numberA.Length.CompareTo(numberB.Length);
                    var digits = string.CompareOrdinal(numberA, numberB);
                    if (digits != 0) return digits;
                    continue;
                }
                if (a[i] != b[j]) return a[i].CompareTo(b[j]);
                i++;
                j++;
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }

    public enum InstallationProblemKind
    {
        /// <summary>The one that is running has not ended. Never by force: it puts the headphones back first.</summary>
        DoesNotStop,
        DoesNotStart,
        /// <summary>In the words of Windows.</summary>
        Other,
    }

    /// <summary>Why Tysha could not be installed or removed. The same as InstallationProblem in Opening.swift, without
    /// notAnApp: on Windows the program that runs is always the file to install, whatever it is called.</summary>
    public sealed class InstallationProblem : Exception
    {
        public InstallationProblem(InstallationProblemKind kind, string reason = "") : base(kind == InstallationProblemKind.Other ? reason : kind.ToString())
        {
            Kind = kind;
            Reason = reason;
        }

        public InstallationProblemKind Kind { get; }

        /// <summary>For Other.</summary>
        public string Reason { get; }

        public static InstallationProblem Of(Exception failure) =>
            failure as InstallationProblem ?? new InstallationProblem(InstallationProblemKind.Other, failure.Message);
    }
}
