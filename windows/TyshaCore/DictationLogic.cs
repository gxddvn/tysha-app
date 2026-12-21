using System;

namespace TyshaCore
{
    public enum StepKind
    {
        /// <summary>Nothing to do until Claude starts listening.</summary>
        Rest,
        Wait,
        TurnOff,
        /// <summary>Has the owner turned the headphones on?</summary>
        Look,
        /// <summary>Is the trouble over? Only a look, between dictations and only while there is trouble.</summary>
        Check,
        TurnOn,
        Quit,
    }

    /// <summary>The next step of the logic. The same as DictationLogic.Step in DictationLogic.swift.</summary>
    public sealed record DictationStep
    {
        public static readonly DictationStep Rest = new DictationStep(StepKind.Rest, 0);
        public static readonly DictationStep TurnOff = new DictationStep(StepKind.TurnOff, 0);
        public static readonly DictationStep Look = new DictationStep(StepKind.Look, 0);
        public static readonly DictationStep Check = new DictationStep(StepKind.Check, 0);
        public static readonly DictationStep TurnOn = new DictationStep(StepKind.TurnOn, 0);
        public static readonly DictationStep Quit = new DictationStep(StepKind.Quit, 0);

        private DictationStep(StepKind kind, double until)
        {
            Kind = kind;
            Until = until;
        }

        public static DictationStep Wait(double until) => new DictationStep(StepKind.Wait, until);

        public StepKind Kind { get; }

        /// <summary>Only for <see cref="StepKind.Wait"/>.</summary>
        public double Until { get; }

        public override string ToString() => Kind == StepKind.Wait ? $"Wait(until: {Until})" : Kind.ToString();
    }

    public enum DictationPhase
    {
        Idle,
        /// <summary>Claude is listening, but the headphones are not off yet.</summary>
        TurningOff,
        /// <summary>Tysha has turned them off.</summary>
        KeepingOff,
        /// <summary>What the owner has chosen stays until the dictation ends.</summary>
        HandsOff,
        /// <summary>The dictation is over, but the headphones are not back yet.</summary>
        TurningOn,
    }

    /// <summary>
    /// Decides when to turn the headphones in Discord off and when to put them back. The same as DictationLogic.swift, line by
    /// line: a change of behaviour on one system needs the same change on the other.
    ///
    /// It never waits and knows nothing about Windows. The program tells it what has happened, asks for the next step,
    /// carries it out and tells how it ended, strictly one step at a time. The microphone may change in the middle of a step.
    /// All times are seconds of one clock that only goes forward. Not safe for several threads: the program calls it from one.
    /// </summary>
    public sealed class DictationLogic
    {
        private enum Quitting
        {
            No,
            AfterOneTry,
            Now,
        }

        private readonly Settings settings;
        private Quitting quitting = Quitting.No;
        private bool isListening;
        /// <summary>When Claude stopped listening, while it may still be only a pause.</summary>
        private double? silentSince;
        private double nextTry;
        /// <summary>After a press that was not confirmed Discord may go on showing the old state and switch a moment later.
        /// Until this time its state means nothing, even if a new dictation starts.</summary>
        private double nextPress;

        /// <param name="markAgeSeconds">How long ago the previous run saw the headphones that it had turned off, null when it
        /// has left no mark. Negative when the clock of the computer was moved back.</param>
        /// <param name="isPaused">Whether the owner has paused an earlier run and has not resumed it.</param>
        public DictationLogic(Settings settings, double? markAgeSeconds, bool isPaused, double now)
        {
            this.settings = settings;
            IsPaused = isPaused;
            // Nobody watched since then. After a long time they may be off because the owner wants it.
            IsTurnedOffByTysha = markAgeSeconds is double age && Math.Abs(age) <= settings.OldestMarkSeconds;
            Phase = IsTurnedOffByTysha ? DictationPhase.TurningOn : DictationPhase.Idle;
            nextTry = now;
            nextPress = now;
        }

        public DictationPhase Phase { get; private set; }

        /// <summary>Whether the headphones are off, or may be off, because of Tysha. The mark on the disk says the
        /// same.</summary>
        public bool IsTurnedOffByTysha { get; private set; }

        /// <summary>The owner has paused Tysha: it turns nothing off until they resume it, but still puts back what it has
        /// turned off.</summary>
        public bool IsPaused { get; private set; }

        /// <summary>Why the last try has failed, null when it went well or nothing was wrong.</summary>
        public Trouble? Trouble { get; private set; }

        /// <summary>In <see cref="DictationPhase.TurningOff"/>: the first try has no answer yet, so nobody knows whether the
        /// headphones will go off.</summary>
        public bool IsFirstTry { get; private set; }

        // What to do

        public DictationStep NextStep(double now)
        {
            if (quitting != Quitting.No)
                return IsTurnedOffByTysha && quitting == Quitting.AfterOneTry ? DictationStep.TurnOn : DictationStep.Quit;
            EndDictationIfSilent(now);
            var end = silentSince + settings.PauseSeconds;
            var press = Math.Max(nextTry, nextPress);
            switch (Phase)
            {
                case DictationPhase.Idle:
                    if (IsPaused || !(Trouble is Trouble trouble) || !trouble.IsSeenInDiscord()) return DictationStep.Rest;
                    return now >= nextTry ? DictationStep.Check : DictationStep.Wait(nextTry);
                case DictationPhase.HandsOff:
                    return end is double handsOffEnd ? DictationStep.Wait(handsOffEnd) : DictationStep.Rest;
                case DictationPhase.TurningOff:
                    // Not in a pause: perhaps the dictation is already over.
                    if (end is double turningOffEnd) return DictationStep.Wait(turningOffEnd);
                    return now >= press ? DictationStep.TurnOff : DictationStep.Wait(press);
                case DictationPhase.KeepingOff:
                    return now >= nextTry ? DictationStep.Look : DictationStep.Wait(Math.Min(nextTry, end ?? nextTry));
                default:
                    return now >= press ? DictationStep.TurnOn : DictationStep.Wait(press);
            }
        }

        // What has happened

        public void Claude(ListeningChange change, double now)
        {
            EndDictationIfSilent(now);
            switch (change)
            {
                case ListeningChange.Started:
                    isListening = true;
                    silentSince = null;
                    if (!IsPaused && (Phase == DictationPhase.Idle || Phase == DictationPhase.TurningOn)) StartTurningOff(now);
                    break;
                case ListeningChange.Stopped:
                    isListening = false;
                    silentSince = now;
                    break;
            }
        }

        /// <summary>Puts the headphones back even in the middle of a dictation: after it nobody would.</summary>
        public void Pause(double now)
        {
            if (IsPaused) return;
            IsPaused = true;
            LeaveTheDictation(now);
        }

        /// <summary>A dictation that is going on counts as one that starts now.</summary>
        public void Resume(double now)
        {
            if (!IsPaused) return;
            IsPaused = false;
            if (!isListening) return;
            StartTurningOff(now);
        }

        /// <summary>Tysha is being stopped. It puts the headphones back even in the middle of a dictation, because there will
        /// be nobody to do it later. If one try is not enough, the next run goes on.</summary>
        public void Quit()
        {
            quitting = Quitting.AfterOneTry;
        }

        public void TurnedOff(HeadphonesResult result, double now)
        {
            nextTry = now + settings.LookIntervalSeconds;
            IsFirstTry = false;
            Learn(result);
            switch (result.Kind)
            {
                case HeadphonesResultKind.Switched:
                    IsTurnedOffByTysha = true;
                    Phase = DictationPhase.KeepingOff;
                    break;
                case HeadphonesResultKind.LeftAlone when result.Reason!.Kind == LeaveAloneKind.AlreadySo:
                    // Off since the last dictation or the last run, or else it was the owner.
                    Phase = IsTurnedOffByTysha ? DictationPhase.KeepingOff : DictationPhase.HandsOff;
                    break;
                case HeadphonesResultKind.LeftAlone when result.Reason!.Kind == LeaveAloneKind.NotInVoice:
                    // They are on, so there is nothing to put back any more. The owner may still enter a channel.
                    IsTurnedOffByTysha = false;
                    break;
                case HeadphonesResultKind.LeftAlone:
                    break;
                case HeadphonesResultKind.NotConfirmed:
                    IsTurnedOffByTysha = true;
                    nextPress = now + settings.PressAgainSeconds;
                    break;
            }
            // The owner has paused Tysha while the button was being pressed.
            if (IsPaused) LeaveTheDictation(now);
        }

        public void Looked(HeadphonesState headphones, double now)
        {
            // A new dictation may have started meanwhile, and that one decides for itself.
            if (Phase != DictationPhase.KeepingOff) return;
            nextTry = now + settings.LookIntervalSeconds;
            if (headphones != HeadphonesState.On) return;
            IsTurnedOffByTysha = false;
            Phase = DictationPhase.HandsOff;
        }

        public void TurnedOn(HeadphonesResult result, double now)
        {
            if (quitting != Quitting.No) quitting = Quitting.Now;
            Learn(result);
            switch (result.Kind)
            {
                case HeadphonesResultKind.Switched:
                case HeadphonesResultKind.LeftAlone when result.Reason!.Kind == LeaveAloneKind.AlreadySo:
                    IsTurnedOffByTysha = false;
                    // Otherwise a new dictation has started meanwhile, and they have to go off again.
                    if (Phase == DictationPhase.TurningOn) Phase = DictationPhase.Idle;
                    break;
                case HeadphonesResultKind.LeftAlone:
                    nextTry = now + settings.LookIntervalSeconds;
                    break;
                case HeadphonesResultKind.NotConfirmed:
                    nextPress = now + settings.PressAgainSeconds;
                    break;
            }
        }

        public void Checked(HeadphonesState headphones, double now)
        {
            // A new dictation may have started meanwhile, and that one finds out for itself.
            if (Phase != DictationPhase.Idle) return;
            nextTry = now + settings.CheckIntervalSeconds;
            if (headphones.Kind == HeadphonesStateKind.Unknown) Learn(headphones.Reason!.Value);
            else Trouble = null;
        }

        private void Learn(HeadphonesResult result)
        {
            switch (result.Kind)
            {
                case HeadphonesResultKind.Switched:
                    Trouble = null;
                    break;
                case HeadphonesResultKind.LeftAlone:
                    switch (result.Reason!.Kind)
                    {
                        case LeaveAloneKind.AlreadySo:
                        case LeaveAloneKind.NotInVoice:
                            Trouble = null;
                            break;
                        case LeaveAloneKind.Unknown:
                            Learn(result.Reason.Reason!.Value);
                            break;
                        case LeaveAloneKind.MarkNotSaved:
                            Trouble = TyshaCore.Trouble.MarkNotSaved;
                            break;
                    }
                    break;
                case HeadphonesResultKind.NotConfirmed:
                    Trouble = TyshaCore.Trouble.PressIgnored;
                    break;
            }
        }

        private void Learn(UnknownReason reason)
        {
            // Behind a locked screen nothing can be seen, so what was known before still counts.
            if (reason != UnknownReason.ScreenLocked) Trouble = Troubles.From(reason);
        }

        private void StartTurningOff(double now)
        {
            Phase = DictationPhase.TurningOff;
            nextTry = now;
            IsFirstTry = true;
        }

        private void EndDictationIfSilent(double now)
        {
            if (!(silentSince is double since) || now < since + settings.PauseSeconds) return;
            silentSince = null;
            LeaveTheDictation(now);
        }

        private void LeaveTheDictation(double now)
        {
            Phase = IsTurnedOffByTysha ? DictationPhase.TurningOn : DictationPhase.Idle;
            nextTry = now;
        }
    }
}
