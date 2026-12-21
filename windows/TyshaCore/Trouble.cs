namespace TyshaCore
{
    /// <summary>
    /// Something that Tysha had to do and could not, and that will hardly pass by itself. The owner sees it as an error. The
    /// same as Trouble.swift.
    ///
    /// A closed Discord, a locked screen or an owner outside a voice channel are not trouble. Neither is a Discord that runs as
    /// administrator: like the missing permission on the Mac, the owner sees that separately (see Status).
    /// </summary>
    public enum Trouble
    {
        ButtonsNotVisible,
        /// <summary>They are there, but do not look or behave the way Tysha knows.</summary>
        ButtonsStrange,
        DiscordNotAnswering,
        /// <summary>Tysha has pressed the button, and Discord has not shown any change.</summary>
        PressIgnored,
        /// <summary>Without the mark nobody would put the headphones back after a crash, so Tysha does not turn them
        /// off.</summary>
        MarkNotSaved,
        /// <summary>Windows does not tell who is using the microphone, so Tysha cannot notice a dictation.</summary>
        MicrophoneNotVisible,
    }

    public static class Troubles
    {
        /// <returns>Null when this is nothing to worry about.</returns>
        public static Trouble? From(UnknownReason reason) => reason switch
        {
            UnknownReason.ButtonsNotVisible => Trouble.ButtonsNotVisible,
            UnknownReason.ButtonsNotRecognized => Trouble.ButtonsStrange,
            UnknownReason.SignsDisagree => Trouble.ButtonsStrange,
            UnknownReason.DiscordNotAnswering => Trouble.DiscordNotAnswering,
            // DiscordElevated stands where the Mac has notAllowed.
            _ => null,
        };

        /// <summary>Whether a look at Discord can tell that it is over.</summary>
        public static bool IsSeenInDiscord(this Trouble trouble) => trouble switch
        {
            Trouble.MarkNotSaved => false,
            Trouble.MicrophoneNotVisible => false,
            _ => true,
        };
    }
}
