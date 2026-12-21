namespace TyshaCore
{
    /// <summary>The icon and the colour of the menu and the face of the cat. The same as Status.Mood in Status.swift.</summary>
    public enum Mood
    {
        Active,
        /// <summary>The headphones are off because of Tysha.</summary>
        SoundOff,
        Paused,
        /// <summary>Windows keeps Tysha away from Discord, because Discord runs as administrator. It stands where the Mac
        /// has no permission: the owner has to change something outside Tysha before it can press anything.</summary>
        NoAccess,
        Error,
    }

    public enum MessageKind
    {
        Waiting,
        LeavesDictationAlone,
        KeepsSoundOff,
        BringsSoundBack,
        Sleeps,
        SleepsWithoutAccess,
        NeedsAccess,
        NeedsAccessToBringSoundBack,
        Failed,
        CannotBringSoundBack,
    }

    /// <summary>What exactly the cat says. The same as Status.Message in Status.swift, with the access to Discord in place of
    /// the permission. The words for it come with the menu in DM-APP-005.</summary>
    public sealed record StatusMessage
    {
        public static readonly StatusMessage Waiting = new StatusMessage(MessageKind.Waiting, null);
        public static readonly StatusMessage LeavesDictationAlone = new StatusMessage(MessageKind.LeavesDictationAlone, null);
        public static readonly StatusMessage KeepsSoundOff = new StatusMessage(MessageKind.KeepsSoundOff, null);
        public static readonly StatusMessage BringsSoundBack = new StatusMessage(MessageKind.BringsSoundBack, null);
        public static readonly StatusMessage Sleeps = new StatusMessage(MessageKind.Sleeps, null);
        public static readonly StatusMessage SleepsWithoutAccess = new StatusMessage(MessageKind.SleepsWithoutAccess, null);
        public static readonly StatusMessage NeedsAccess = new StatusMessage(MessageKind.NeedsAccess, null);
        public static readonly StatusMessage NeedsAccessToBringSoundBack =
            new StatusMessage(MessageKind.NeedsAccessToBringSoundBack, null);

        private StatusMessage(MessageKind kind, Trouble? trouble)
        {
            Kind = kind;
            Trouble = trouble;
        }

        public static StatusMessage Failed(Trouble trouble) => new StatusMessage(MessageKind.Failed, trouble);

        public static StatusMessage CannotBringSoundBack(Trouble trouble) => new StatusMessage(MessageKind.CannotBringSoundBack, trouble);

        public MessageKind Kind { get; }

        /// <summary>Only for <see cref="MessageKind.Failed"/> and <see cref="MessageKind.CannotBringSoundBack"/>.</summary>
        public Trouble? Trouble { get; }

        public Mood Mood => Kind switch
        {
            MessageKind.Waiting => Mood.Active,
            MessageKind.LeavesDictationAlone => Mood.Active,
            MessageKind.KeepsSoundOff => Mood.SoundOff,
            MessageKind.BringsSoundBack => Mood.SoundOff,
            MessageKind.Sleeps => Mood.Paused,
            MessageKind.SleepsWithoutAccess => Mood.Paused,
            MessageKind.NeedsAccess => Mood.NoAccess,
            MessageKind.NeedsAccessToBringSoundBack => Mood.NoAccess,
            _ => Mood.Error,
        };

        public override string ToString() => Trouble is Trouble trouble ? $"{Kind}({trouble})" : Kind.ToString();
    }

    /// <summary>What the owner sees next to the clock and in the menu. The same as Status.swift.</summary>
    public sealed record Status
    {
        public Status(StatusMessage message, bool isPaused, bool canReachDiscord)
        {
            Message = message;
            IsPaused = isPaused;
            CanReachDiscord = canReachDiscord;
        }

        public StatusMessage Message { get; }
        public bool IsPaused { get; }

        /// <summary>Without it Tysha cannot press anything. On the Mac: isAllowed, the Accessibility permission.</summary>
        public bool CanReachDiscord { get; }

        public Mood Mood => Message.Mood;
    }

    public static class Statuses
    {
        /// <summary>
        /// Headphones that are still off come first: the owner must not think that everything is as they left it. Then the
        /// pause, because while it lasts nothing else is needed.
        /// </summary>
        /// <param name="canReachDiscord">Whether Windows lets Tysha reach Discord: not while Discord runs as administrator and
        /// Tysha does not. In place of isAllowed, the Accessibility permission, on the Mac.</param>
        /// <param name="isMicrophoneVisible">Whether Windows tells who is using the microphone.</param>
        /// <param name="before">What the cat says now. It stays while Discord is being asked for the first time in a
        /// dictation: that takes a moment, and any other answer would only flash.</param>
        public static Status Status(this DictationLogic logic, bool canReachDiscord, bool isMicrophoneVisible = true,
            StatusMessage? before = null)
        {
            StatusMessage message;
            if (logic.IsTurnedOffByTysha)
            {
                if (!canReachDiscord) message = StatusMessage.NeedsAccessToBringSoundBack;
                else if (logic.Trouble is Trouble trouble)
                    message = logic.Phase == DictationPhase.TurningOn ? StatusMessage.CannotBringSoundBack(trouble) : StatusMessage.Failed(trouble);
                else message = logic.Phase == DictationPhase.TurningOn ? StatusMessage.BringsSoundBack : StatusMessage.KeepsSoundOff;
            }
            else if (logic.IsPaused)
            {
                message = canReachDiscord ? StatusMessage.Sleeps : StatusMessage.SleepsWithoutAccess;
            }
            else if (!canReachDiscord)
            {
                message = StatusMessage.NeedsAccess;
            }
            else if (!isMicrophoneVisible)
            {
                message = StatusMessage.Failed(TyshaCore.Trouble.MicrophoneNotVisible);
            }
            else if (logic.Trouble is Trouble trouble)
            {
                message = StatusMessage.Failed(trouble);
            }
            else
            {
                message = logic.Phase switch
                {
                    DictationPhase.Idle => StatusMessage.Waiting,
                    DictationPhase.TurningOff when logic.IsFirstTry => before ?? StatusMessage.Waiting,
                    _ => StatusMessage.LeavesDictationAlone,
                };
            }
            return new Status(message, logic.IsPaused, canReachDiscord);
        }
    }
}
