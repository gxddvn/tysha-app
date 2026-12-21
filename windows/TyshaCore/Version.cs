namespace TyshaCore
{
    /// <summary>
    /// The version of the Windows version: the only place for it. A copy with a higher one offers to update the installed
    /// Tysha, so every release needs its own, as on the Mac. Tysha.exe also carries it in the properties of its file
    /// (AssemblyInfo.cs), where the installation reads the version of the installed one.
    /// </summary>
    public static class TyshaVersion
    {
        /// <summary>Not 1.0.0 before the Windows version is ready, see docs/specs/DM-TECH-003.md.</summary>
        private const string Released = "0.1.0";

#if NEWER_FOR_CHECK
        // Only the configuration CheckNewer of windows/FakeMicrophone, for the check on GitHub: a newer one to update with.
        // Tysha.csproj has no such configuration, and ProgramBoundaryTests checks that.
        public const string Value = Released + ".1";
        public const string FileVersion = Released + ".1";
#else
        public const string Value = Released;
        /// <summary>The four numbers that Windows wants in the properties of a file.</summary>
        public const string FileVersion = Released + ".0";
#endif
    }
}
