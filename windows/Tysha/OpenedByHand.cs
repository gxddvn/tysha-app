using System;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// What a person gets who opens Tysha.exe: the downloaded file, or the installed one from the Start menu. The same as
    /// OpenedByHand.swift (DM-APP-006). Settings → Apps → Uninstall comes here too, with "--remove".
    ///
    /// Such a process writes no log and is started by nobody again after a crash, so the watchdog has to run Tysha and not
    /// this one. The windows are only here: while one is open, the Tysha that turns off the headphones must go on.
    /// </summary>
    internal static class OpenedByHand
    {
        /// <summary>Installs, updates or starts Tysha, or tells that it is running.</summary>
        public static int Handle(Settings settings) => Safely(settings, Handle);

        /// <summary>Settings → Apps → Uninstall: Windows itself asks nothing in its Control Panel, so this asks.</summary>
        public static int Remove(Settings settings) => Safely(settings, Remove);

        private static void Handle(Installation installation, Texts texts)
        {
            var opening = Opening.Decide(TyshaVersion.Value, installation.InstalledVersion, installation.StartsAtLogin, installation.IsRunning);
            switch (opening.Kind)
            {
                case OpeningKind.Install:
                    if (!Ask(texts.InstallTitle, texts.InstallText, texts.Install, texts.Cancel, window: texts.SetupWindow)) break;
                    TellProblems(texts, () =>
                    {
                        installation.Install();
                        Tell(texts, texts.InstalledTitle, texts.InstalledText, DialogIcon.Tysha, texts.SetupWindow);
                    });
                    break;
                case OpeningKind.Update:
                    if (!Ask(texts.UpdateTitle, texts.UpdateText(opening.Version!, TyshaVersion.Value), texts.Update, texts.Cancel, window: texts.SetupWindow)) break;
                    TellProblems(texts, () =>
                    {
                        installation.Install();
                        Tell(texts, texts.UpdatedTitle, texts.UpdatedText(TyshaVersion.Value), DialogIcon.Tysha, texts.SetupWindow);
                    });
                    break;
                case OpeningKind.StartInstalled:
                    if (!installation.Start()) Tell(texts, texts.ProblemTitle, texts.Text(new InstallationProblem(InstallationProblemKind.DoesNotStart)), DialogIcon.Error);
                    break;
                case OpeningKind.TellItRuns:
                    var pressed = Dialogs.Show(texts.RunningTitle(opening.Version!), texts.RunningText, new[] { texts.Fine, texts.Remove });
                    if (pressed == 1) Remove(installation, texts);
                    break;
            }
        }

        /// <summary>A person sees only this process: whatever fails, it ends in a window of Tysha with the reason, not in the
        /// one of Windows for a program that has crashed.</summary>
        private static int Safely(Settings settings, Action<Installation, Texts> work)
        {
            Texts? texts = null;
            try
            {
                var installation = new Installation(settings);
                texts = TextsFor(installation);
                work(installation, texts);
                return ExitCodes.Stopped;
            }
            catch (Exception failure)
            {
                texts ??= new Texts(Language.English);
                try
                {
                    Tell(texts, texts.ProblemTitle, texts.Text(InstallationProblem.Of(failure)), DialogIcon.Error);
                }
                catch (Exception)
                {
                    // Not even a window can be shown: the exit code tells the rest.
                }
                return ExitCodes.Failed;
            }
        }

        private static void Remove(Installation installation, Texts texts)
        {
            if (!Ask(texts.RemoveTitle, texts.RemoveText, texts.RemoveNow, texts.Cancel, isDestructive: true)) return;
            Installation.Removed? removed = null;
            TellProblems(texts, () =>
            {
                removed = installation.Remove();
                Tell(texts, texts.RemovedTitle, texts.RemovedText(removed.LeavesHeadphonesOff),
                    removed.LeavesHeadphonesOff ? DialogIcon.Warning : DialogIcon.Tysha);
            });
            // Last: this process ends right after.
            if (removed?.IsRemovedLater == true) installation.RemoveProgramAfterThisProcess();
        }

        /// <summary>In the language chosen in the menu, otherwise in the first of Windows that Tysha speaks.</summary>
        private static Texts TextsFor(Installation installation)
        {
            string? saved = null;
            try
            {
                new Preferences(installation.Places.Folder).Read().TryGetValue(Preferences.LanguageKey, out saved);
            }
            catch (Exception failure) when (failure is System.IO.IOException || failure is UnauthorizedAccessException)
            {
                // The language of Windows then.
            }
            return new Texts(Languages.Choose(saved, SystemLook.Languages()));
        }

        // The windows

        private static void TellProblems(Texts texts, Action work)
        {
            try
            {
                work();
            }
            catch (Exception failure)
            {
                Tell(texts, texts.ProblemTitle, texts.Text(InstallationProblem.Of(failure)), DialogIcon.Error);
            }
        }

        private static void Tell(Texts texts, string title, string text, DialogIcon icon, string window = "Tysha") =>
            Dialogs.Show(title, text, new[] { texts.Fine }, icon: icon, window: window);

        /// <param name="isDestructive">Then Enter does not mean "yes".</param>
        private static bool Ask(string title, string text, string yes, string no, bool isDestructive = false, string window = "Tysha") =>
            Dialogs.Show(title, text, new[] { yes, no }, defaultButton: isDestructive ? 1 : 0, icon: isDestructive ? DialogIcon.Warning : DialogIcon.Tysha,
                window: window) == 0;
    }
}
