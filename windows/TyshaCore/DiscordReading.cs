using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>
    /// Why Tysha cannot tell the state. In all these cases it presses nothing. The same as UnknownReason in
    /// DiscordReading.swift, with one difference: Windows asks for no permission, so there is no "not allowed"; instead
    /// Windows keeps Tysha away from a Discord that runs as administrator.
    /// </summary>
    public enum UnknownReason
    {
        DiscordNotRunning,
        /// <summary>Discord runs as administrator and Tysha does not, so Windows does not let Tysha reach it.</summary>
        DiscordElevated,
        ScreenLocked,
        DiscordNotAnswering,
        /// <summary>Discord has not shown its window since it started, is still starting, or looks different after an
        /// update.</summary>
        ButtonsNotVisible,
        /// <summary>The panel is there, but not with the two buttons Tysha expects.</summary>
        ButtonsNotRecognized,
        SignsDisagree,
    }

    public static class UnknownReasons
    {
        /// <summary>The words of the log, as on the Mac.</summary>
        public static string Describe(this UnknownReason reason) => reason switch
        {
            UnknownReason.DiscordNotRunning => "Discord is not running",
            UnknownReason.DiscordElevated => "Discord runs as administrator, Windows does not let Tysha reach it",
            UnknownReason.ScreenLocked => "the screen is locked",
            UnknownReason.DiscordNotAnswering => "Discord does not answer",
            UnknownReason.ButtonsNotVisible => "the buttons are not visible",
            UnknownReason.ButtonsNotRecognized => "the buttons are not the expected ones",
            UnknownReason.SignsDisagree => "the signs of the button disagree",
            _ => reason.ToString(),
        };
    }

    public enum HeadphonesStateKind
    {
        On,
        /// <summary>Nobody is heard, and Discord keeps the microphone off as well.</summary>
        Off,
        Unknown,
    }

    public sealed record HeadphonesState
    {
        public static readonly HeadphonesState On = new HeadphonesState(HeadphonesStateKind.On, null);
        public static readonly HeadphonesState Off = new HeadphonesState(HeadphonesStateKind.Off, null);

        private HeadphonesState(HeadphonesStateKind kind, UnknownReason? reason)
        {
            Kind = kind;
            Reason = reason;
        }

        public static HeadphonesState Unknown(UnknownReason reason) => new HeadphonesState(HeadphonesStateKind.Unknown, reason);

        public HeadphonesStateKind Kind { get; }

        /// <summary>Only for <see cref="HeadphonesStateKind.Unknown"/>.</summary>
        public UnknownReason? Reason { get; }

        public override string ToString() => Kind switch
        {
            HeadphonesStateKind.On => "headphones on",
            HeadphonesStateKind.Off => "headphones off",
            _ => $"headphones unknown: {Reason?.Describe()}",
        };
    }

    /// <summary>What one button of the panel shows. Pressed means that it has turned its microphone or headphones
    /// off.</summary>
    public readonly record struct ButtonSigns
    {
        public ButtonSigns(bool? isPressed, bool isRed)
        {
            IsPressed = isPressed;
            IsRed = isRed;
        }

        /// <summary>Null when it could not be read.</summary>
        public bool? IsPressed { get; }

        public bool IsRed { get; }
    }

    /// <summary>Everything Tysha knows about Discord at one moment. The same as DiscordReading.swift.</summary>
    public sealed record DiscordReading
    {
        public DiscordReading(UnknownReason reason)
        {
            Headphones = HeadphonesState.Unknown(reason);
            IsMicrophoneOff = null;
            IsInVoice = null;
        }

        /// <param name="buttons">The switches of the panel in their order.</param>
        public DiscordReading(IReadOnlyList<ButtonSigns> buttons, bool isInVoice)
        {
            IsInVoice = isInVoice;
            if (buttons.Count != 2 || !(buttons[0].IsPressed is bool microphoneIsOff) || !(buttons[1].IsPressed is bool isPressed))
            {
                Headphones = HeadphonesState.Unknown(UnknownReason.ButtonsNotRecognized);
                IsMicrophoneOff = null;
                return;
            }
            IsMicrophoneOff = microphoneIsOff;
            // Right after a press the button changes by itself, before Discord does anything. So "off" needs a second sign
            // that comes from Discord: the red look, or the microphone, which goes off with the headphones.
            // The microphone is enough: if an update renames the red look, Tysha can still undo what it did.
            Headphones = (isPressed, buttons[1].IsRed) switch
            {
                (false, false) => HeadphonesState.On,
                (true, true) => HeadphonesState.Off,
                (true, false) when microphoneIsOff => HeadphonesState.Off,
                _ => HeadphonesState.Unknown(UnknownReason.SignsDisagree),
            };
        }

        public HeadphonesState Headphones { get; }

        /// <summary>Null when unknown, the same for <see cref="IsInVoice"/>.</summary>
        public bool? IsMicrophoneOff { get; }

        public bool? IsInVoice { get; }

        public override string ToString()
        {
            var parts = new List<string> { Headphones.ToString() };
            if (IsMicrophoneOff is bool microphoneOff) parts.Add($"microphone {(microphoneOff ? "off" : "on")}");
            if (IsInVoice is bool inVoice) parts.Add(inVoice ? "in voice" : "not in voice");
            return string.Join(", ", parts);
        }
    }
}
