using System;
using System.Text.RegularExpressions;

namespace TyshaCore
{
    /// <summary>
    /// Which of Chromium's processes this is, from its command line: only for the diagnosis. On Windows the microphone of
    /// Claude is expected in the Audio Service, a utility process (DM-RES-003); the first try on a real Windows checks it.
    /// </summary>
    public static class ChromiumProcess
    {
        private static readonly Regex TypeFlag = new Regex(@"(?:^|\s)""?--type=([^\s""]+)", RegexOptions.CultureInvariant);
        private static readonly Regex SubTypeFlag = new Regex(@"(?:^|\s)""?--utility-sub-type=([^\s""]+)", RegexOptions.CultureInvariant);

        /// <returns>"main" for the process without a type, such as "renderer" or "utility audio.mojom.AudioService" for
        /// the others, null when the command line is unknown.</returns>
        public static string? Kind(string? commandLine)
        {
            if (commandLine == null) return null;
            var type = TypeFlag.Match(commandLine);
            if (!type.Success) return "main";
            var subType = SubTypeFlag.Match(commandLine);
            return subType.Success ? $"{type.Groups[1].Value} {subType.Groups[1].Value}" : type.Groups[1].Value;
        }
    }
}
