using System;
using System.Collections.Generic;

namespace TyshaCore
{
    public enum LaunchKind
    {
        /// <summary>No arguments: the normal background run.</summary>
        Run,
        PrintVersion,
        /// <summary>An argument the program does not know. It must not start the background run by mistake.</summary>
        Unknown,
    }

    /// <summary>What the program was asked to do when it was started. The same as LaunchCommand.swift.</summary>
    public sealed class LaunchCommand : IEquatable<LaunchCommand>
    {
        public static readonly LaunchCommand Run = new LaunchCommand(LaunchKind.Run, "");
        public static readonly LaunchCommand PrintVersion = new LaunchCommand(LaunchKind.PrintVersion, "");

        public LaunchKind Kind { get; }

        /// <summary>For <see cref="LaunchKind.Unknown"/>: the arguments as they were given, joined by spaces.</summary>
        public string Arguments { get; }

        private LaunchCommand(LaunchKind kind, string arguments)
        {
            Kind = kind;
            Arguments = arguments;
        }

        public static LaunchCommand Unknown(string arguments) => new LaunchCommand(LaunchKind.Unknown, arguments);

        /// <param name="arguments">The command line without the program name.</param>
        public static LaunchCommand Parse(IReadOnlyList<string> arguments)
        {
            if (arguments.Count == 0) return Run;
            if (arguments.Count == 1 && arguments[0] == "--version") return PrintVersion;
            return Unknown(string.Join(" ", arguments));
        }

        public bool Equals(LaunchCommand? other) =>
            other is not null && Kind == other.Kind && string.Equals(Arguments, other.Arguments, StringComparison.Ordinal);

        public override bool Equals(object? obj) => Equals(obj as LaunchCommand);

        public override int GetHashCode() => ((int)Kind * 397) ^ StringComparer.Ordinal.GetHashCode(Arguments);

        public override string ToString() => Kind == LaunchKind.Unknown ? $"Unknown({Arguments})" : Kind.ToString();
    }
}
