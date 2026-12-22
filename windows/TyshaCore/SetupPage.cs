using System;
using System.Collections.Generic;

namespace TyshaCore
{
    /// <summary>
    /// One page of the window that installs, updates and removes Tysha: which cat, which words and which buttons. The window
    /// asks for the page again when the person changes the language, so a page is always made from the texts. How it is drawn
    /// is in Tysha/Setup/SetupView.cs. The Mac has alerts of macOS instead (OpenedByHand.swift).
    /// </summary>
    public sealed class SetupPage
    {
        /// <summary>The cat of the icon, pleased. No mood of the menu has it.</summary>
        public const string HappyCat = "cat-happy";

        private static readonly IReadOnlyList<string> None = Array.Empty<string>();

        private SetupPage(string window, string? part, Mood mood, string title, string main)
        {
            Window = window;
            Part = part;
            Mood = mood;
            Cat = MoodPictures.Cat(mood);
            Title = title;
            Main = main;
        }

        /// <summary>The name of the window on the taskbar.</summary>
        public string Window { get; }

        /// <summary>Under the name of Tysha: installation, update or removal. Null when it is none of them.</summary>
        public string? Part { get; }

        /// <summary>Its colours are behind the cat.</summary>
        public Mood Mood { get; }

        /// <summary>The name of its picture.</summary>
        public string Cat { get; private set; }

        public string Title { get; }

        /// <summary>Short lines with a sign in front of each. A page has either them or a text.</summary>
        public IReadOnlyList<string> Points { get; private set; } = None;

        /// <summary>Whether the points go one after another: 1, 2, 3 in place of check marks.</summary>
        public bool AreSteps { get; private set; }

        public string? Text { get; private set; }

        /// <summary>The coloured button.</summary>
        public string Main { get; }

        /// <summary>The other button, null when there is only one.</summary>
        public string? Other { get; private set; }

        /// <summary>The coloured button is red, and Enter presses the other one.</summary>
        public bool IsDestructive { get; private set; }

        /// <summary>Tysha is being installed or removed: no button can be pressed and the window cannot be closed.</summary>
        public bool IsBusy { get; private set; }

        public static SetupPage Install(Texts texts) =>
            new SetupPage(texts.SetupWindow, texts.Setup, Mood.Active, texts.InstallTitle, texts.Install) { Points = texts.InstallPoints, Other = texts.Cancel };

        public static SetupPage Installing(Texts texts) => Busy(texts, texts.SetupWindow, texts.Setup, Mood.SoundOff, texts.Installing);

        public static SetupPage Installed(Texts texts) =>
            new SetupPage(texts.SetupWindow, texts.Setup, Mood.Active, texts.InstalledTitle, texts.Fine)
            {
                Cat = HappyCat,
                Points = texts.InstalledSteps,
                AreSteps = true,
            };

        /// <param name="old">The version that is there now.</param>
        /// <param name="next">The version of the opened file.</param>
        public static SetupPage Update(Texts texts, string old, string next) =>
            new SetupPage(texts.SetupWindow, texts.Updates, Mood.Active, texts.UpdateTitle, texts.Update) { Points = texts.UpdatePoints(old, next), Other = texts.Cancel };

        public static SetupPage Updating(Texts texts) => Busy(texts, texts.SetupWindow, texts.Updates, Mood.SoundOff, texts.Updating);

        public static SetupPage Updated(Texts texts, string version) =>
            new SetupPage(texts.SetupWindow, texts.Updates, Mood.Active, texts.UpdatedTitle, texts.Fine) { Cat = HappyCat, Text = texts.UpdatedText(version) };

        public static SetupPage Running(Texts texts, string version) =>
            new SetupPage(Name, null, Mood.Active, texts.RunningTitle(version), texts.Fine) { Text = texts.RunningText, Other = texts.Remove };

        public static SetupPage Remove(Texts texts) =>
            new SetupPage(Name, texts.Removal, Mood.NoAccess, texts.RemoveTitle, texts.RemoveNow)
            {
                Points = texts.RemoveSteps,
                AreSteps = true,
                Other = texts.Cancel,
                IsDestructive = true,
            };

        public static SetupPage Removing(Texts texts) => Busy(texts, Name, texts.Removal, Mood.NoAccess, texts.Removing);

        /// <param name="leavesHeadphonesOff">Tysha has turned them off and could not put them back.</param>
        public static SetupPage Removed(Texts texts, bool leavesHeadphonesOff) =>
            new SetupPage(Name, texts.Removal, leavesHeadphonesOff ? Mood.NoAccess : Mood.Paused, texts.RemovedTitle, texts.Fine)
            {
                Text = texts.RemovedText(leavesHeadphonesOff),
            };

        public static SetupPage Problem(Texts texts, InstallationProblem problem) =>
            new SetupPage(Name, null, Mood.Error, texts.ProblemTitle, texts.Fine) { Text = texts.Text(problem) };

        private const string Name = "Tysha";

        private static SetupPage Busy(Texts texts, string window, string part, Mood mood, string title) =>
            new SetupPage(window, part, mood, title, texts.OneMoment) { Text = texts.NotLong, IsBusy = true };
    }
}
