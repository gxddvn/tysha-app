using System;

namespace TyshaCore
{
    /// <summary>How Tysha.exe ends. The watchdog decides by it whether to start Tysha again.</summary>
    public static class ExitCodes
    {
        /// <summary>An ordinary stop: Quit in the menu, taskkill, the installation, or another Tysha that already runs. Not
        /// started again until the next login, as launchd does with 0 on the Mac.</summary>
        public const int Stopped = 0;

        /// <summary>Tysha cannot use its folder. Tried again, because it may pass: a full disk, for example.</summary>
        public const int Failed = 1;

        /// <summary>Tysha has stopped because Windows asked to end the session. Started again only if the session goes on,
        /// because another program or the owner has cancelled its end (DM-APP-006).</summary>
        public const int EndOfSession = 2;

        /// <summary>EX_USAGE, the same as on the Mac.</summary>
        public const int UnknownArguments = 64;
    }

    public enum WatchdogStepKind
    {
        /// <summary>Start Tysha at <see cref="WatchdogStep.At"/>, or at once when that has come.</summary>
        StartAgain,
        /// <summary>Wait until Windows tells how the end of the session ends, or until <see cref="WatchdogStep.At"/>, after
        /// which it has evidently not ended.</summary>
        WaitForTheSession,
        End,
    }

    public readonly struct WatchdogStep : IEquatable<WatchdogStep>
    {
        public WatchdogStep(WatchdogStepKind kind, double at = 0)
        {
            Kind = kind;
            At = at;
        }

        public WatchdogStepKind Kind { get; }

        /// <summary>Seconds on the clock of the watchdog.</summary>
        public double At { get; }

        public static WatchdogStep End => new WatchdogStep(WatchdogStepKind.End);

        public bool Equals(WatchdogStep other) => Kind == other.Kind && (Kind == WatchdogStepKind.End || Math.Abs(At - other.At) < 1e-9);

        public override bool Equals(object? obj) => obj is WatchdogStep other && Equals(other);

        public override int GetHashCode() => ((int)Kind * 397) ^ At.GetHashCode();

        public override string ToString() => Kind == WatchdogStepKind.End ? "End" : $"{Kind}({At})";
    }

    /// <summary>
    /// What the watchdog does when Tysha has ended. Windows has no launchd, so this is its KeepAlive with SuccessfulExit =
    /// false and its limit of one start in 10 s (DM-APP-002), plus what the Mac never needs: an end of the session that
    /// another program cancels. Tysha stops already when Windows asks whether the session may end, while Discord is still
    /// there (DM-CORE-007); if the end is cancelled then, nobody would start it again until the next login.
    ///
    /// Knows no clock and no Windows: the times are given as numbers, like the logic of the dictation. Not safe for several
    /// threads: the watchdog calls it under one lock.
    /// </summary>
    public sealed class WatchdogLogic
    {
        private readonly double restartInterval;
        private readonly double sessionWait;
        private bool isStopWanted;
        private bool isSessionEnding;
        private bool hasSessionEnded;
        private double? sessionWentOnAt;
        /// <summary>What was decided when Tysha ended; null while it runs.</summary>
        private WatchdogStep? pending;

        public WatchdogLogic(Settings settings)
        {
            restartInterval = settings.RestartIntervalSeconds;
            sessionWait = settings.SessionWaitSeconds;
        }

        /// <summary>The watchdog has started Tysha.</summary>
        public void Started() => pending = null;

        /// <summary>The installation or taskkill asks to stop: Tysha is asked too, and nothing starts again.</summary>
        public void StopWanted() => isStopWanted = true;

        /// <summary>WM_QUERYENDSESSION: Windows asks whether the session may end. The watchdog says yes at once.</summary>
        public void SessionEnding() => isSessionEnding = true;

        /// <summary>WM_ENDSESSION: true when the session ends now, false when its end has been cancelled.</summary>
        public void SessionEnded(bool isEnding, double now)
        {
            isSessionEnding = false;
            if (isEnding) hasSessionEnded = true;
            else sessionWentOnAt = now;
        }

        /// <param name="code">The exit code of Tysha.</param>
        /// <param name="ranSeconds">How long it ran.</param>
        public WatchdogStep Ended(int code, double ranSeconds, double now)
        {
            switch (code)
            {
                case ExitCodes.Stopped:
                    pending = WatchdogStep.End;
                    break;
                case ExitCodes.EndOfSession:
                    pending = new WatchdogStep(WatchdogStepKind.WaitForTheSession, now + sessionWait);
                    break;
                default:
                    // A crash, a kill or a folder that cannot be used.
                    pending = new WatchdogStep(WatchdogStepKind.StartAgain, now + Math.Max(0, restartInterval - ranSeconds));
                    break;
            }
            return Next(now);
        }

        /// <summary>While the watchdog waits: what to do now. Ask again when the time of the step has come or Windows has told
        /// something.</summary>
        public WatchdogStep Next(double now)
        {
            if (pending is not WatchdogStep step) throw new InvalidOperationException("Tysha is running");
            if (isStopWanted || hasSessionEnded || step.Kind == WatchdogStepKind.End) return Decided(WatchdogStep.End);
            // A cancel heard earlier counts only for an end that came with it, not for one long after.
            if (sessionWentOnAt is double wentOn && now - wentOn > sessionWait) sessionWentOnAt = null;
            if (step.Kind == WatchdogStepKind.WaitForTheSession)
            {
                if (sessionWentOnAt != null) return StartNow(now);
                // Windows has asked the watchdog too, so it will tell the watchdog how the end ends, however long the owner
                // looks at its screen of programs that keep it waiting.
                if (isSessionEnding) return step.At > now ? step : Decided(new WatchdogStep(WatchdogStepKind.WaitForTheSession, now + sessionWait));
                // It has heard nothing: if Windows is still there after this, the session has evidently not ended.
                return now >= step.At ? StartNow(now) : step;
            }
            // Nothing starts while Windows is ending the session: it would only be ended too.
            if (isSessionEnding) return Decided(new WatchdogStep(WatchdogStepKind.WaitForTheSession, now + sessionWait));
            return step.At <= now ? StartNow(now) : step;
        }

        private WatchdogStep StartNow(double now)
        {
            sessionWentOnAt = null;
            return Decided(new WatchdogStep(WatchdogStepKind.StartAgain, now));
        }

        private WatchdogStep Decided(WatchdogStep step)
        {
            pending = step;
            return step;
        }
    }
}
