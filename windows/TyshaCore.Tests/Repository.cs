using System;
using System.IO;

namespace TyshaCore.Tests
{
    /// <summary>Folders of the repository, for tests that read its files: the Mac's texts, colours and pictures.</summary>
    internal static class Repository
    {
        /// <summary>The folder windows/, four levels above bin/Debug/net10.0.</summary>
        public static string Windows { get; } =
            new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Parent!.Parent!.Parent!.Parent!.FullName;

        public static string Root { get; } = Directory.GetParent(Windows)!.FullName;
    }
}
