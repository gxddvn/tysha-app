namespace TyshaCore
{
    /// <summary>
    /// The version of the Windows version: the only place for it. A copy with a higher one offers to update the installed
    /// Tysha, so every release needs its own, as on the Mac. Tysha.exe also carries it in the properties of its file
    /// (AssemblyInfo.cs), where the installation reads the version of the installed one.
    /// </summary>
    public static class TyshaVersion
    {
        /// <summary>1.0.0 since the try on a real Windows laptop, docs/specs/DM-QA-002.md, 1.0.1 with the icon,
        /// 1.0.2 with the cat near the clock. A release on GitHub has the tag windows-v and this, see "Make a release for
        /// Windows" in docs/development.md.</summary>
        private const string Released = "1.0.2";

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
