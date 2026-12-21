using System.Reflection;
using TyshaCore;

// The properties of the file Tysha.exe. The installation reads the version of the installed one from them, as the Mac reads
// Info.plist, and Task Manager and Settings → Apps show the title (DM-APP-006). The version has one place, TyshaVersion.
[assembly: AssemblyTitle("Tysha")]
[assembly: AssemblyProduct("Tysha")]
[assembly: AssemblyInformationalVersion(TyshaVersion.Value)]
[assembly: AssemblyFileVersion(TyshaVersion.FileVersion)]
