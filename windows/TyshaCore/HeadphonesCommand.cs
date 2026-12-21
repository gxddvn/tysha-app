namespace TyshaCore
{
    public enum HeadphonesCommand
    {
        TurnOff,
        TurnOn,
    }

    public enum LeaveAloneKind
    {
        AlreadySo,
        /// <summary>Only for TurnOff: nobody is heard, so there is nothing to turn off.</summary>
        NotInVoice,
        Unknown,
        /// <summary>Only for TurnOff: after a crash nobody would know that Tysha did it.</summary>
        MarkNotSaved,
    }

    /// <summary>Why nothing was pressed. The same as LeaveAloneReason in HeadphonesCommand.swift.</summary>
    public sealed record LeaveAloneReason
    {
        public static readonly LeaveAloneReason AlreadySo = new LeaveAloneReason(LeaveAloneKind.AlreadySo, null);
        public static readonly LeaveAloneReason NotInVoice = new LeaveAloneReason(LeaveAloneKind.NotInVoice, null);
        public static readonly LeaveAloneReason MarkNotSaved = new LeaveAloneReason(LeaveAloneKind.MarkNotSaved, null);

        private LeaveAloneReason(LeaveAloneKind kind, UnknownReason? reason)
        {
            Kind = kind;
            Reason = reason;
        }

        public static LeaveAloneReason Unknown(UnknownReason reason) => new LeaveAloneReason(LeaveAloneKind.Unknown, reason);

        public LeaveAloneKind Kind { get; }

        /// <summary>Only for <see cref="LeaveAloneKind.Unknown"/>.</summary>
        public UnknownReason? Reason { get; }

        public override string ToString() => Kind switch
        {
            LeaveAloneKind.AlreadySo => "already so",
            LeaveAloneKind.NotInVoice => "not in voice",
            LeaveAloneKind.MarkNotSaved => "cannot save the mark on the disk",
            _ => $"state unknown: {Reason?.Describe()}",
        };
    }

    public sealed record HeadphonesDecision
    {
        public static readonly HeadphonesDecision Press = new HeadphonesDecision((LeaveAloneReason?)null);

        private HeadphonesDecision(LeaveAloneReason? reason)
        {
            LeaveAloneReason = reason;
        }

        public static HeadphonesDecision LeaveAlone(LeaveAloneReason reason) => new HeadphonesDecision(reason);

        public bool IsPress => LeaveAloneReason == null;

        /// <summary>Null for <see cref="Press"/>.</summary>
        public LeaveAloneReason? LeaveAloneReason { get; }

        public override string ToString() => IsPress ? "press" : $"leave alone, {LeaveAloneReason}";
    }

    public enum HeadphonesResultKind
    {
        /// <summary>Tysha pressed the button and Discord has switched.</summary>
        Switched,
        /// <summary>Nothing was pressed.</summary>
        LeftAlone,
        /// <summary>The button was pressed, but Discord has not shown the change. The headphones may be in either
        /// state.</summary>
        NotConfirmed,
    }

    /// <summary>How a command ended. The same as HeadphonesResult in HeadphonesCommand.swift.</summary>
    public sealed record HeadphonesResult
    {
        private HeadphonesResult(HeadphonesResultKind kind, int milliseconds, LeaveAloneReason? reason, HeadphonesState? state)
        {
            Kind = kind;
            Milliseconds = milliseconds;
            Reason = reason;
            State = state;
        }

        public static HeadphonesResult Switched(int afterMilliseconds) =>
            new HeadphonesResult(HeadphonesResultKind.Switched, afterMilliseconds, null, null);

        public static HeadphonesResult LeftAlone(LeaveAloneReason reason) =>
            new HeadphonesResult(HeadphonesResultKind.LeftAlone, 0, reason, null);

        public static HeadphonesResult NotConfirmed(HeadphonesState state) =>
            new HeadphonesResult(HeadphonesResultKind.NotConfirmed, 0, null, state);

        public HeadphonesResultKind Kind { get; }

        /// <summary>For <see cref="HeadphonesResultKind.Switched"/>: from the press until Discord showed it.</summary>
        public int Milliseconds { get; }

        /// <summary>For <see cref="HeadphonesResultKind.LeftAlone"/>.</summary>
        public LeaveAloneReason? Reason { get; }

        /// <summary>For <see cref="HeadphonesResultKind.NotConfirmed"/>: what a fresh look saw.</summary>
        public HeadphonesState? State { get; }

        public override string ToString() => Kind switch
        {
            HeadphonesResultKind.Switched => $"done, Discord switched in {Milliseconds} ms",
            HeadphonesResultKind.LeftAlone => $"nothing pressed, {Reason}",
            _ => $"pressed, but Discord did not confirm, now {State}",
        };
    }

    public static class HeadphonesCommands
    {
        public static HeadphonesState WantedState(this HeadphonesCommand command) =>
            command == HeadphonesCommand.TurnOff ? HeadphonesState.Off : HeadphonesState.On;

        /// <summary>The button is a toggle: a press in the wrong state does the opposite of what is wanted.</summary>
        public static HeadphonesDecision Decision(this HeadphonesCommand command, DiscordReading reading)
        {
            if (reading.Headphones.Kind == HeadphonesStateKind.Unknown && reading.Headphones.Reason is UnknownReason reason)
                return HeadphonesDecision.LeaveAlone(LeaveAloneReason.Unknown(reason));
            if (reading.Headphones == command.WantedState()) return HeadphonesDecision.LeaveAlone(LeaveAloneReason.AlreadySo);
            // Turning on works outside a channel too: the owner may have left it during the dictation.
            if (command == HeadphonesCommand.TurnOff && reading.IsInVoice != true)
                return HeadphonesDecision.LeaveAlone(LeaveAloneReason.NotInVoice);
            return HeadphonesDecision.Press;
        }

        /// <summary>Whether Discord has switched, judging by the headphones button right after a press. The red look comes
        /// from Discord itself, the rest may be ahead of it.</summary>
        public static bool IsConfirmed(this HeadphonesCommand command, ButtonSigns headphones) =>
            headphones == new ButtonSigns(command == HeadphonesCommand.TurnOff, command == HeadphonesCommand.TurnOff);
    }
}
