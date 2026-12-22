using System;
using System.IO;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// What a person gets who opens Tysha.exe: the downloaded file, or the installed one from the Start menu. It decides the
    /// same as OpenedByHand.swift (DM-APP-006), but shows it in a window of its own look, SetupWindow. Settings → Apps →
    /// Uninstall comes here too, with "--remove".
    ///
    /// Such a process writes no log and is started by nobody again after a crash, so the watchdog has to run Tysha and not
    /// this one. The window is only here: while one is open, the Tysha that turns off the headphones must go on.
    /// </summary>
    internal sealed class OpenedByHand
    {
        private readonly Installation installation;
        private SetupWindow? window;
        /// <summary>Chosen in the window. Null: Tysha goes on with the language of its menu, or of Windows.</summary>
        private Language? chosen;
        /// <summary>Whether Tysha is in its place, so that the choice belongs to it. Otherwise a person who only looks would
        /// leave a file behind, and one who removes Tysha would get its folder back.</summary>
        private bool keepsChoice;

        private OpenedByHand(Settings settings)
        {
            installation = new Installation(settings);
        }

        /// <summary>Installs, updates or starts Tysha, or tells that it is running.</summary>
        public static int Handle(Settings settings) => new OpenedByHand(settings).Safely(each => each.Handle());

        /// <summary>Settings → Apps → Uninstall: Windows itself asks nothing in its Control Panel, so this asks.</summary>
        public static int Remove(Settings settings) => new OpenedByHand(settings).Safely(each => each.Remove());

        private void Handle()
        {
            var opening = Opening.Decide(TyshaVersion.Value, installation.InstalledVersion, installation.StartsAtLogin, installation.IsRunning);
            switch (opening.Kind)
            {
                case OpeningKind.Install:
                    if (Window.Ask(SetupPage.Install) != SetupAnswer.Main) break;
                    if (Works(SetupPage.Installing, Install)) Window.Ask(SetupPage.Installed);
                    break;
                case OpeningKind.Update:
                    keepsChoice = true;
                    if (Window.Ask(texts => SetupPage.Update(texts, opening.Version!, TyshaVersion.Value)) != SetupAnswer.Main) break;
                    if (Works(SetupPage.Updating, Install)) Window.Ask(texts => SetupPage.Updated(texts, TyshaVersion.Value));
                    break;
                case OpeningKind.StartInstalled:
                    if (!installation.Start()) Tell(new InstallationProblem(InstallationProblemKind.DoesNotStart));
                    break;
                case OpeningKind.TellItRuns:
                    keepsChoice = true;
                    if (Window.Ask(texts => SetupPage.Running(texts, opening.Version!)) == SetupAnswer.Other) Remove();
                    break;
            }
        }

        private void Install() => installation.Install(beforeStart: () => Window.Between(() =>
        {
            // Tysha reads it when it starts.
            keepsChoice = true;
            SaveChoice();
        }));

        private void Remove()
        {
            keepsChoice = false;
            if (Window.Ask(SetupPage.Remove) != SetupAnswer.Main) return;
            Installation.Removed? removed = null;
            if (!Works(SetupPage.Removing, () => removed = installation.Remove())) return;
            Window.Ask(texts => SetupPage.Removed(texts, removed!.LeavesHeadphonesOff));
            // Last: this process ends right after.
            if (removed!.IsRemovedLater) installation.RemoveProgramAfterThisProcess();
        }

        // The window

        /// <summary>Made only when there is something to show: an installed Tysha that just has to start needs none.</summary>
        private SetupWindow Window
        {
            get
            {
                if (window != null) return window;
                var saved = new Preferences(installation.Places.Folder).Read();
                saved.TryGetValue(Preferences.LanguageKey, out var language);
                saved.TryGetValue(Preferences.ThemeKey, out var theme);
                // As the menu: what was chosen in it, otherwise what Windows has.
                window = new SetupWindow(Languages.Choose(language, SystemLook.Languages()), new ThemeChoice(theme).For(SystemLook.AppsTheme()));
                window.LanguageChosen += each =>
                {
                    chosen = each;
                    SaveChoice();
                };
                return window;
            }
        }

        /// <summary>The language chosen here is the one of Tysha too. A Tysha that runs reads it when its menu opens.</summary>
        private void SaveChoice()
        {
            if (!keepsChoice || chosen == null) return;
            try
            {
                new Preferences(installation.Places.Folder).Save(Preferences.LanguageKey, chosen.Value.Code());
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                // Then Tysha speaks as before, and its menu has the same choice.
            }
        }

        /// <returns>Whether it worked. Otherwise the person has been told why not.</returns>
        private bool Works(Func<Texts, SetupPage> page, Action work)
        {
            try
            {
                Window.Work(page, work);
                return true;
            }
            catch (Exception failure)
            {
                Tell(InstallationProblem.Of(failure));
                return false;
            }
        }

        private void Tell(InstallationProblem problem) => Window.Ask(texts => SetupPage.Problem(texts, problem));

        /// <summary>A person sees only this process: whatever fails, it ends in a window of Tysha with the reason, not in the
        /// one of Windows for a program that has crashed.</summary>
        private int Safely(Action<OpenedByHand> work)
        {
            try
            {
                work(this);
                return ExitCodes.Stopped;
            }
            catch (Exception failure)
            {
                try
                {
                    Tell(InstallationProblem.Of(failure));
                }
                catch (Exception)
                {
                    // Not even a window can be shown: the exit code tells the rest.
                }
                return ExitCodes.Failed;
            }
            finally
            {
                window?.End();
            }
        }
    }
}
