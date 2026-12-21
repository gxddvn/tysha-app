using System;

namespace TyshaCore
{
    /// <summary>The headphones button that one look has found, reached in whatever way Tysha reaches Discord.</summary>
    public interface IHeadphonesButton
    {
        void Press();

        /// <summary>
        /// Makes Discord send the changes it has kept back. Changes nothing in a panel that is always in its place, but without
        /// it a window that is not visible shows its state one change late (DM-RES-002).
        /// </summary>
        void CatchUp();

        /// <summary>What the headphones button shows now.</summary>
        /// <exception cref="Exception">Discord did not answer, or the button is gone.</exception>
        ButtonSigns Read();
    }

    /// <summary>What one look at Discord saw, with the button when the state is known. Lets go of what it holds of Discord
    /// when disposed.</summary>
    public sealed class DiscordLook : IDisposable
    {
        private Action? release;

        public DiscordLook(DiscordReading reading, IHeadphonesButton? headphones = null, Action? release = null)
        {
            Reading = reading;
            Headphones = headphones;
            this.release = release;
        }

        public DiscordReading Reading { get; }

        /// <summary>Null while the state is unknown.</summary>
        public IHeadphonesButton? Headphones { get; }

        public void Dispose()
        {
            var each = release;
            release = null;
            each?.Invoke();
        }
    }

    /// <summary>
    /// A way to reach Discord. Today it is UI Automation (UiaDiscord.cs), which nobody has tried on a real Discord for Windows
    /// yet. Another way would be one more class behind this interface, and neither the rules nor the commands would change.
    /// </summary>
    public interface IDiscordWay
    {
        /// <summary>One fresh look. Never throws: what went wrong is an unknown state with its reason.</summary>
        DiscordLook Look();
    }

    /// <summary>A clock that only goes forward, in seconds, and a way to wait on it.</summary>
    public interface IClock
    {
        double Seconds { get; }
        void Sleep(double seconds);
    }

    /// <summary>
    /// Carries out one command with the headphones: reads, decides, presses and waits until Discord shows the change. On the
    /// Mac the same steps are in DiscordHeadphones.swift, next to Accessibility; here they are apart from Windows, so that
    /// the rules are tested on the Mac and the way to reach Discord can be replaced.
    /// </summary>
    public static class HeadphonesSwitch
    {
        /// <summary>How often to look at the button after a press, as on the Mac.</summary>
        public const double ConfirmLookSeconds = 0.01;

        /// <param name="beforePress">Called only when the button is about to be pressed. If it throws, nothing is
        /// pressed.</param>
        public static HeadphonesResult CarryOut(
            HeadphonesCommand command, IDiscordWay way, DiscordSettings settings, IClock clock, Action beforePress)
        {
            double pressed;
            using (var look = way.Look())
            {
                var decision = command.Decision(look.Reading);
                if (decision.LeaveAloneReason is LeaveAloneReason reason) return HeadphonesResult.LeftAlone(reason);
                var button = look.Headphones;
                if (button == null) return HeadphonesResult.LeftAlone(LeaveAloneReason.Unknown(UnknownReason.ButtonsNotRecognized));

                try
                {
                    beforePress();
                }
                catch
                {
                    return HeadphonesResult.LeftAlone(LeaveAloneReason.MarkNotSaved);
                }

                pressed = clock.Seconds;
                // A press that failed may still have reached Discord, so what follows is the same: only Discord can tell.
                Try(button.Press);
                while (clock.Seconds - pressed < settings.ConfirmSeconds)
                {
                    Try(button.CatchUp);
                    clock.Sleep(ConfirmLookSeconds);
                    ButtonSigns signs;
                    try
                    {
                        signs = button.Read();
                    }
                    catch
                    {
                        continue;
                    }
                    if (command.IsConfirmed(signs)) return Switched(clock, pressed);
                }
            }

            // Perhaps the button was replaced or has lost its red look: what does a fresh look say?
            using (var fresh = way.Look())
            {
                var state = fresh.Reading.Headphones;
                return state == command.WantedState() ? Switched(clock, pressed) : HeadphonesResult.NotConfirmed(state);
            }
        }

        private static HeadphonesResult Switched(IClock clock, double pressed) =>
            HeadphonesResult.Switched((int)((clock.Seconds - pressed) * 1000));

        private static void Try(Action action)
        {
            try
            {
                action();
            }
            catch
            {
                // The next look tells what happened.
            }
        }
    }
}
