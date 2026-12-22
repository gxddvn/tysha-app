using System;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TyshaCore;

namespace Tysha
{
    internal enum SetupAnswer
    {
        /// <summary>The coloured button.</summary>
        Main,
        /// <summary>The other one.</summary>
        Other,
        /// <summary>The cross, Escape or Alt+F4.</summary>
        Closed,
    }

    /// <summary>
    /// The window that installs, updates and removes Tysha (DM-APP-006). One window for the whole way: its pages change, it
    /// stays. Each call shows a page and comes back with the answer, so OpenedByHand reads from top to bottom.
    ///
    /// It is the only window of WPF in Tysha.exe, and only OpenedByHand has it: the Tysha that turns off the headphones must
    /// never show one, because its thread would wait for a person and Claude would lose the keyboard. ProgramBoundaryTests
    /// checks both. It lives on the thread that made it.
    /// </summary>
    internal sealed class SetupWindow
    {
        /// <summary>A page that only tells what is going on stays at least so long, or it would only flicker.</summary>
        private static readonly TimeSpan LeastWork = TimeSpan.FromMilliseconds(700);

        private readonly Window window;
        private readonly Theme theme;
        private Func<Texts, SetupPage> page = null!;
        private DispatcherFrame? asking;
        private SetupAnswer answer;
        private bool isEnding;

        public SetupWindow(Language language, Theme theme)
        {
            Texts = new Texts(language);
            this.theme = theme;
            window = new Window
            {
                // The page draws its own edge, corners and shadow.
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.CanMinimize,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                UseLayoutRounding = true,
            };
            window.MouseLeftButtonDown += (_, press) =>
            {
                // Anywhere but on a button. A quick tap may be over already, and then WPF would refuse to move the window.
                if (press.ButtonState == MouseButtonState.Pressed) window.DragMove();
            };
            window.Closing += (_, closing) =>
            {
                if (isEnding) return;
                // Whoever has asked closes the window. While Tysha is being installed or removed, nothing closes it.
                closing.Cancel = true;
                Answer(SetupAnswer.Closed);
            };
        }

        /// <summary>In the language of the window.</summary>
        public Texts Texts { get; private set; }

        /// <summary>The person has chosen a language in the window.</summary>
        public event Action<Language>? LanguageChosen;

        /// <summary>Shows a page and waits for a button.</summary>
        public SetupAnswer Ask(Func<Texts, SetupPage> next)
        {
            Turn(next);
            asking = new DispatcherFrame();
            Dispatcher.PushFrame(asking);
            asking = null;
            return answer;
        }

        /// <summary>Shows a page while the work goes on on a thread of its own: it may take 15 s, and the window has to answer
        /// Windows meanwhile. Throws what the work has thrown.</summary>
        public void Work(Func<Texts, SetupPage> next, Action work)
        {
            Turn(next);
            var frame = new DispatcherFrame();
            Exception? failure = null;
            var clock = Stopwatch.StartNew();
            var thread = new Thread(() =>
            {
                try
                {
                    work();
                    var left = LeastWork - clock.Elapsed;
                    if (left > TimeSpan.Zero) Thread.Sleep(left);
                }
                catch (Exception each)
                {
                    failure = each;
                }
                finally
                {
                    frame.Continue = false;
                }
            })
            {
                Name = "setup",
            };
            // The shortcut wants a single-threaded apartment.
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Dispatcher.PushFrame(frame);
            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        }

        /// <summary>Runs something on the thread of the window, from the thread of the work.</summary>
        public void Between(Action action) => window.Dispatcher.Invoke(action);

        public void End()
        {
            isEnding = true;
            window.Close();
        }

        private void Turn(Func<Texts, SetupPage> next)
        {
            page = next;
            Draw();
            if (!window.IsVisible) window.Show();
        }

        private void Draw()
        {
            var shown = page(Texts);
            window.Title = shown.Window;
            window.Content = new SetupView(shown, Texts, theme)
            {
                OnMain = () => Answer(SetupAnswer.Main),
                OnOther = () => Answer(SetupAnswer.Other),
                OnClose = () => Answer(SetupAnswer.Closed),
                OnLanguage = Choose,
            }.Build();
        }

        private void Choose(Language language)
        {
            Texts = new Texts(language);
            LanguageChosen?.Invoke(language);
            // After the click: the button that was clicked is part of what is drawn anew.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(Draw));
        }

        /// <summary>A second click before the page has changed answers nothing more.</summary>
        private void Answer(SetupAnswer pressed)
        {
            if (asking == null || !asking.Continue) return;
            answer = pressed;
            asking.Continue = false;
        }
    }
}
