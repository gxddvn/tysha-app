using System;
using System.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Measure
{
    /// <summary>
    /// A window of one colour over the whole screen, never active. The menu opens in front of it: as long as its colour is
    /// still where the menu should be, the menu has a window but has drawn nothing yet.
    /// </summary>
    internal sealed class Backdrop : Forms.Form
    {
        private static readonly Drawing.Color Colour = Drawing.Color.FromArgb(255, 0, 255);

        private Backdrop()
        {
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            // Not over the taskbar, where the icon is.
            Bounds = Forms.Screen.PrimaryScreen.WorkingArea;
            BackColor = Colour;
            ShowInTaskbar = false;
        }

        protected override bool ShowWithoutActivation => true;

        public static void Start()
        {
            var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                var window = new Backdrop();
                window.Shown += (_, __) =>
                {
                    // In front of everything but the menu, though not active: Windows leaves a window like that behind the
                    // active one.
                    window.TopMost = true;
                    window.TopMost = false;
                    ready.Set();
                };
                Forms.Application.Run(window);
            })
            { IsBackground = true, Name = "backdrop" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!ready.Wait(TimeSpan.FromSeconds(10))) throw new InvalidOperationException("the backdrop did not open");
        }

        /// <summary>Whether nothing stands in front of it: then the menu is closed on the screen too.</summary>
        public static bool IsClear => OfTheScreen > 0.98;

        public static double OfTheScreen => Share(Forms.Screen.PrimaryScreen.WorkingArea);

        /// <summary>How much of this part of the screen still has the colour of the backdrop, from 0 to 1.</summary>
        public static double Share(Drawing.Rectangle part)
        {
            using var picture = new Drawing.Bitmap(part.Width, part.Height);
            using (var graphics = Drawing.Graphics.FromImage(picture))
                graphics.CopyFromScreen(part.Location, Drawing.Point.Empty, part.Size);
            const int step = 8;
            var all = 0;
            var still = 0;
            for (var y = 0; y < part.Height; y += step)
            {
                for (var x = 0; x < part.Width; x += step)
                {
                    all++;
                    if (picture.GetPixel(x, y).ToArgb() == Colour.ToArgb()) still++;
                }
            }
            return (double)still / all;
        }
    }
}
