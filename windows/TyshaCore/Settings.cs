using System;
using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>Why a process counts as Claude's, or that it does not.</summary>
    public enum ClaudeMatch
    {
        No,
        /// <summary>Its package is one of Claude's.</summary>
        ByPackage,
        /// <summary>It lies in the folder of one of Claude's packages, but its package could not be read.</summary>
        ByPackageFolder,
        /// <summary>It lies in the folder of the old installation, without a package.</summary>
        ByFolder,
    }

    /// <summary>
    /// Everything that may need changing without touching the logic. The only place for such values, like Settings.swift
    /// on the Mac. Values that belong to Discord and to the pause arrive with DM-CORE-006 and DM-CORE-007.
    /// </summary>
    public sealed class Settings
    {
        /// <summary>The program, its folder and its log are called so.</summary>
        public string Name { get; set; } = "Tysha";

        /// <summary>
        /// The package family names of Claude: the usual installation, the Microsoft Store and the beta. A name is the
        /// package name and the publisher ID joined by '_'. Seen in the code of Claude and in Anthropic's guide, see
        /// docs/specs/DM-RES-003.md.
        /// </summary>
        public IReadOnlyList<string> ClaudePackageFamilies { get; set; } = new[]
        {
            "Claude_pzs8sxrjxfjjc",
            "AnthropicPBC.Claude_fnn82j28hfe8t",
            "ClaudeNestBeta_pzs8sxrjxfjjc",
        };

        /// <summary>The old installation of Claude, without a package: these folders in %LOCALAPPDATA%.</summary>
        public IReadOnlyList<string> ClaudeFolders { get; set; } = new[] { "AnthropicClaude" };

        /// <summary>How often to look at the microphone in case Windows sent no event.</summary>
        public double PollIntervalSeconds { get; set; } = 1.0;

        /// <summary>
        /// How long a microphone whose sessions cannot be read keeps a dictation from ending. Longer than a device takes to
        /// come back after Windows wakes or its driver restarts; short enough that a microphone that never answers does not
        /// keep the headphones off for good. See ReadFailures.
        /// </summary>
        public double UnreadableMicrophoneSeconds { get; set; } = 10.0;

        /// <summary>
        /// Whether a process is Claude's. Every process of Claude counts, not only the main one: on Windows the microphone
        /// is taken by a child process, the Audio Service, and Quick Write may take it with another one. The file name
        /// decides nothing, because Claude Code is also called claude.exe.
        /// </summary>
        /// <param name="packageFamilyName">The package of the process, null when it has none or it could not be read.</param>
        /// <param name="imagePath">The full path of its program, null when it could not be read.</param>
        /// <param name="localAppData">The %LOCALAPPDATA% folder of the user.</param>
        public ClaudeMatch IsClaude(string? packageFamilyName, string? imagePath, string? localAppData)
        {
            if (!string.IsNullOrEmpty(packageFamilyName) && Contains(ClaudePackageFamilies, packageFamilyName!))
                return ClaudeMatch.ByPackage;
            if (string.IsNullOrEmpty(imagePath)) return ClaudeMatch.No;
            var folders = Folders(imagePath!);

            // A package lies in a folder named <name>_<version>_<architecture>_<resource ID>_<publisher ID>.
            foreach (var family in ClaudePackageFamilies)
            {
                var split = family.LastIndexOf('_');
                if (split <= 0 || split == family.Length - 1) continue;
                var start = family.Substring(0, split + 1);
                var end = family.Substring(split);
                foreach (var folder in folders)
                {
                    if (folder.Length > start.Length + end.Length
                        && folder.StartsWith(start, StringComparison.OrdinalIgnoreCase)
                        && folder.EndsWith(end, StringComparison.OrdinalIgnoreCase))
                        return ClaudeMatch.ByPackageFolder;
                }
            }

            if (!string.IsNullOrEmpty(localAppData))
            {
                var root = Folders(localAppData!);
                foreach (var name in ClaudeFolders)
                {
                    if (folders.Count > root.Count && StartsWith(folders, root)
                        && string.Equals(folders[root.Count], name, StringComparison.OrdinalIgnoreCase))
                        return ClaudeMatch.ByFolder;
                }
            }
            return ClaudeMatch.No;
        }

        private static bool Contains(IReadOnlyList<string> names, string name)
        {
            foreach (var each in names)
            {
                if (string.Equals(each, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        /// <summary>The parts of a Windows path, without empty ones: C:\a\\b\ gives C:, a, b.</summary>
        private static List<string> Folders(string path)
        {
            var parts = new List<string>();
            foreach (var part in path.Split('\\', '/'))
            {
                if (part.Length > 0) parts.Add(part);
            }
            return parts;
        }

        private static bool StartsWith(List<string> path, List<string> root)
        {
            for (var i = 0; i < root.Count; i++)
            {
                if (!string.Equals(path[i], root[i], StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
    }
}
