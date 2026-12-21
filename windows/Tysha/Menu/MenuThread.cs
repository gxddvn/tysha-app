using System;
using System.Threading;
using System.Windows.Threading;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The icon and its menu live on a thread of their own, which does nothing but read their messages: WPF wants one, and the
    /// hook that hears clicks elsewhere needs one that always answers. The logic goes on on its own thread, so a menu that is
    /// open, or one that fails, never holds a dictation up. The same split as the main queue and the driver on the Mac.
    /// </summary>
    internal static class MenuThread
    {
        private static TrayMenu? menu;

        /// <summary>Call it before the driver starts: the menu begins with its status and hears every change after it.</summary>
        public static void Start(string folder, DictationDriver driver)
        {
            var status = driver.Status;
            var ready = new ManualResetEventSlim(false);
            var thread = new Thread(() =>
            {
                try
                {
                    var dispatcher = Dispatcher.CurrentDispatcher;
                    // A mistake in the menu must not end Tysha: it alone puts the headphones back.
                    dispatcher.UnhandledException += (_, failure) =>
                    {
                        Log.Write($"problem: the menu failed, {failure.Exception.Message}");
                        failure.Handled = true;
                    };
                    menu = new TrayMenu(folder, status, driver.Pause, driver.Resume, () =>
                    {
                        Log.Write("the owner quits Tysha from the menu");
                        driver.Quit();
                    });
                    driver.OnStatus = each => dispatcher.BeginInvoke(new Action(() => menu.Show(each)));
                    // The icon must not stay next to the clock when the program ends, also by a request to stop.
                    AppDomain.CurrentDomain.ProcessExit += (_, __) => menu?.Remove();
                    ready.Set();
                    Dispatcher.Run();
                }
                catch (Exception failure)
                {
                    Log.Write($"problem: cannot show the icon next to the clock, Tysha works without it, {failure.Message}");
                    ready.Set();
                }
            })
            {
                IsBackground = true,
                Name = "menu",
            };
            // WPF wants a single-threaded apartment.
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait(TimeSpan.FromSeconds(10));
        }
    }
}
