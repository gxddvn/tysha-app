using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// The menu: the cat with the status above, the buttons below, and between them what to do about a problem. A copy of
    /// MenuView.swift in WPF; the sizes are in points there and in units of WPF here, which are the same on the screen, and
    /// both are in docs/specs/DM-APP-004.md.
    ///
    /// Nothing in it can take the keyboard: its buttons are not focusable, so a click calls nothing that would make a window
    /// active, and Claude keeps the keyboard. The whole content is built anew whenever the model changes; it is small.
    /// </summary>
    internal sealed class MenuView
    {
        public const double Width = 300;
        /// <summary>Room for the shadow around the menu: the window is this much larger on every side.</summary>
        public const double ShadowRoom = 24;
        private const double Corners = 16;

        private readonly MenuModel model;
        private TextBlock? hint;
        private bool isQuitHovered;
        private bool isThemeHovered;

        public MenuView(MenuModel model)
        {
            this.model = model;
        }

        private Status Status => model.Status;
        private Texts Texts => model.Texts;
        private Look Look => new Look(model.Theme);

        /// <summary>The menu with its shadow, measured: its DesiredSize is the size of the window.</summary>
        public FrameworkElement Build()
        {
            // The new buttons hear the pointer again if it is over one of them; a menu that was closed under it must not keep
            // the hint of Quit.
            isQuitHovered = false;
            isThemeHovered = false;
            var look = Look;
            var content = new StackPanel { Width = Width };
            content.Children.Add(Scene());
            content.Children.Add(Bottom(look));

            var panel = new Border
            {
                Background = Look.Brush(look.Colors.Panel),
                CornerRadius = new CornerRadius(Corners),
                Child = content,
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Direction = 270, Opacity = 0.3, Color = Colors.Black },
            };
            var edge = new Border
            {
                BorderBrush = Look.Brush(look.Colors.Edge),
                BorderThickness = new Thickness(0.7),
                CornerRadius = new CornerRadius(Corners),
                IsHitTestVisible = false,
            };
            var root = new Grid { Margin = new Thickness(ShadowRoom), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            root.Children.Add(panel);
            root.Children.Add(edge);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);
            AutomationProperties.SetName(root, "Tysha");

            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = content.DesiredSize;
            // Rounded corners: the coloured part would otherwise stick out of them.
            content.Clip = new RectangleGeometry(new System.Windows.Rect(size), Corners, Corners);
            root.Arrange(new System.Windows.Rect(root.DesiredSize));
            return root;
        }

        // The coloured part: the status, the words of the cat and the cat itself.

        private FrameworkElement Scene()
        {
            var mood = Status.Mood;
            var (top, bottom) = MenuColors.Scene(mood);
            var canvas = new Canvas
            {
                Width = Width,
                Height = 136,
                ClipToBounds = true,
                Background = new LinearGradientBrush(Look.Color(top), Look.Color(bottom), 90),
            };
            Place(canvas, new System.Windows.Shapes.Ellipse
            {
                Width = 170,
                Height = 170,
                Fill = Look.Brush(Look.WithOpacity(Look.White, 0.25)),
            }, 152, 20);
            Place(canvas, Picture(MoodPictures.Cat(mood), 134, 134 * 700 / 760.0, Colors.Black), 160, 24);
            if (mood == Mood.Paused)
            {
                Place(canvas, Letter("z", 13, 0.55), 219, 30);
                Place(canvas, Letter("z", 18, 0.7), 231, 16);
                Place(canvas, Letter("Z", 23, 0.85), 246, 2);
            }

            var words = new StackPanel { Margin = new Thickness(12) };
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var signSize = mood == Mood.Active ? 9 : 12;
            title.Children.Add(Picture(MoodPictures.Sign(mood), signSize, signSize, Look.Color(MenuColors.Sign(mood))));
            title.Children.Add(Words(Texts.Title(mood), 12, FontWeights.Bold, MenuColors.Ink, margin: new Thickness(5, 0, 0, 1)));
            words.Children.Add(new Border
            {
                Background = Look.Brush(Look.WithOpacity(Look.White, 0.92)),
                CornerRadius = new CornerRadius(11.5),
                Height = 23,
                Padding = new Thickness(9, 0, 9, 0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = title,
            });
            var message = Words(Texts.Text(Status.Message), 13, FontWeights.SemiBold, MenuColors.Ink, margin: new Thickness(0, 8, 0, 0));
            message.Width = 142;
            message.TextWrapping = TextWrapping.Wrap;
            message.LineHeight = 16;
            message.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            words.Children.Add(message);
            Place(canvas, words, 0, 0);

            var scene = new Grid();
            scene.Children.Add(canvas);
            scene.Children.Add(ThemeButton());
            return scene;
        }

        private static void Place(Canvas canvas, UIElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            canvas.Children.Add(element);
        }

        private static TextBlock Letter(string text, double size, double opacity) =>
            Words(text, size, FontWeights.Black, Look.WithOpacity(MenuColors.Ink, opacity));

        /// <summary>Shows the theme of the menu now, and the last line says what a click brings.</summary>
        private UIElement ThemeButton()
        {
            var isDark = model.Theme == Theme.Dark;
            var button = new MenuButton(ThemeHint, state =>
            {
                var circle = new Grid
                {
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(8),
                };
                circle.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Look.Brush(Look.WithOpacity(Look.White, 0.45), state.Brightness()) });
                circle.Children.Add(Picture(isDark ? "theme-dark" : "theme-light", 13, 13,
                    Look.Color(Look.WithOpacity(MenuColors.Ink, 0.75), state.Brightness())));
                return circle;
            }, model.OnTheme)
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            button.Hovered += isHovered =>
            {
                isThemeHovered = isHovered;
                ShowHint();
            };
            return button;
        }

        private string ThemeHint
        {
            get
            {
                var other = model.Theme.Other();
                return Texts.ThemeHint(other, other == model.SystemTheme);
            }
        }

        // Below the coloured part

        private FrameworkElement Bottom(Look look)
        {
            var column = new StackPanel { Margin = new Thickness(0, 12, 0, 12) };
            if (WhatToDo(look) is UIElement whatToDo) column.Children.Add(whatToDo);
            column.Children.Add(Buttons(look));
            hint = Words(Hint, 10.5, FontWeights.Normal, look.Colors.DimText, margin: new Thickness(0, 8, 0, 0));
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(hint);

            var bottom = new Grid();
            bottom.Children.Add(column);
            if (model.ShowsLanguages) bottom.Children.Add(LanguageList(look));
            return bottom;
        }

        /// <summary>What to do about a problem: how to reach Discord, or the details of an error.</summary>
        private UIElement? WhatToDo(Look look)
        {
            var details = Texts.Details(Status.Message);
            if (!Status.CanReachDiscord)
            {
                // The yellow button stands where "Open Settings" is on the Mac. Windows has no setting for this, so it shows
                // how to start Discord again.
                var column = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
                var label = model.ShowsDetails ? Texts.HideDetails : Texts.HowToFix;
                column.Children.Add(new MenuButton(label, state =>
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    row.Children.Add(Words(label, 13, FontWeights.SemiBold, MenuColors.Ink));
                    row.Children.Add(Picture(model.ShowsDetails ? "chevron-up" : "chevron-down", 10, 10, Look.Color(MenuColors.Ink), new Thickness(6, 1, 0, 0)));
                    return new Border
                    {
                        Background = Look.Brush(MenuColors.YellowButton, state.Brightness()),
                        CornerRadius = new CornerRadius(8),
                        Height = 30,
                        Child = row,
                    };
                }, () => model.ShowsDetails = !model.ShowsDetails)
                {
                    Margin = new Thickness(12, 0, 12, 0),
                });
                if (model.ShowsDetails && details != null) column.Children.Add(Explanation(details, look, new Thickness(14, 10, 14, 0)));
                return column;
            }
            if (details == null) return null;

            var part = new StackPanel { Margin = new Thickness(14, 0, 14, 10) };
            if (model.ShowsDetails) part.Children.Add(Explanation(details, look, new Thickness(0, 0, 0, 6)));
            var toggle = model.ShowsDetails ? Texts.HideDetails : Texts.ShowDetails;
            part.Children.Add(new MenuButton(toggle, state =>
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
                var red = Look.Color(look.Colors.Red, state.Brightness());
                row.Children.Add(Words(toggle, 12, FontWeights.SemiBold, look.Colors.Red, state.Brightness()));
                row.Children.Add(Picture(model.ShowsDetails ? "chevron-up" : "chevron-down", 9, 9, red, new Thickness(4, 2, 0, 0)));
                return row;
            }, () => model.ShowsDetails = !model.ShowsDetails)
            {
                HorizontalAlignment = HorizontalAlignment.Left,
            });
            return part;
        }

        private static TextBlock Explanation(string text, Look look, Thickness margin)
        {
            var words = Words(text, 12, FontWeights.Normal, look.Colors.Text, margin: margin);
            words.TextWrapping = TextWrapping.Wrap;
            // 1.5 more than the font itself, as lineSpacing(1.5) on the Mac.
            words.LineHeight = 12 * Look.Font.LineSpacing + 1.5;
            words.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            return words;
        }

        // The buttons

        private UIElement Buttons(Look look)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };

            var language = Small(Texts.ChooseLanguage, look, () => model.ShowsLanguages = !model.ShowsLanguages,
                _ => Picture(model.Language.Flag(), 21, 14, Colors.Black));
            AutomationProperties.SetHelpText(language, model.Language.Name());
            row.Children.Add(language);

            var isPaused = Status.IsPaused;
            var big = new MenuButton(isPaused ? Texts.Resume : Texts.Pause, state =>
            {
                var column = new StackPanel { Width = 84, Margin = new Thickness(14, 0, 14, 0) };
                var circle = new Grid { Width = 58, Height = 58 };
                circle.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Look.Brush(isPaused ? look.Colors.Green : look.Colors.Violet, state.Brightness()) });
                // Otherwise a triangle does not look centred.
                circle.Children.Add(Picture(isPaused ? "button-play" : "button-pause", 24, 24, Look.Color(Look.White, state.Brightness()),
                    new Thickness(isPaused ? 4 : 0, 0, 0, 0)));
                column.Children.Add(circle);
                var label = Words(isPaused ? Texts.Resume : Texts.Pause, 12, FontWeights.SemiBold, look.Colors.Text, state.Brightness(), new Thickness(0, 5, 0, 0));
                label.HorizontalAlignment = HorizontalAlignment.Center;
                column.Children.Add(label);
                return column;
            }, isPaused ? model.OnResume : model.OnPause);
            AutomationProperties.SetHelpText(big, isPaused ? Texts.ResumeHint : Texts.PauseHint);
            row.Children.Add(big);

            var quit = Small(Texts.Quit, look, model.OnQuit, state => Picture("button-power", 19, 19, Look.Color(look.Colors.Text, state.Brightness())));
            AutomationProperties.SetHelpText(quit, Texts.QuitHint);
            quit.Hovered += isHovered =>
            {
                isQuitHovered = isHovered;
                ShowHint();
            };
            row.Children.Add(quit);
            return row;
        }

        private static MenuButton Small(string title, Look look, Action action, Func<ButtonState, UIElement> sign) =>
            new MenuButton(title, state =>
            {
                var column = new StackPanel { Width = 74, Margin = new Thickness(0, 10, 0, 0), Background = Brushes.Transparent };
                var circle = new Grid { Width = 38, Height = 38 };
                circle.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Look.Brush(look.Colors.SmallButton, state.Brightness()) });
                var picture = sign(state);
                circle.Children.Add(picture);
                column.Children.Add(circle);
                var label = Words(title, 10.5, FontWeights.Medium, look.Colors.DimText, state.Brightness(), new Thickness(0, 5, 0, 0));
                label.HorizontalAlignment = HorizontalAlignment.Center;
                column.Children.Add(label);
                return column;
            }, action);

        private string Hint
        {
            get
            {
                if (isQuitHovered) return Texts.QuitHint;
                if (isThemeHovered) return ThemeHint;
                return Status.IsPaused ? Texts.ResumeHint : Texts.PauseHint;
            }
        }

        private void ShowHint()
        {
            if (hint != null) hint.Text = Hint;
        }

        // The languages

        /// <summary>Inside the menu and not a menu of Windows: that one would take the keyboard and run a loop of its
        /// own.</summary>
        private UIElement LanguageList(Look look)
        {
            var rows = new StackPanel();
            foreach (var language in Languages.All)
            {
                var isChosen = language == model.Language;
                var row = new MenuButton(language.Name(), state =>
                {
                    var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    var check = Picture("checkmark", 11, 11, Look.Color(look.Colors.Text), new Thickness(1, 0, 6, 0));
                    check.Opacity = isChosen ? 1 : 0;
                    line.Children.Add(check);
                    line.Children.Add(Picture(language.Flag(), 16, 11, Colors.Black, new Thickness(0, 0, 6, 0)));
                    line.Children.Add(Words(language.Name(), 13, FontWeights.Normal, look.Colors.Text));
                    return new Border
                    {
                        Height = 24,
                        Padding = new Thickness(5, 0, 5, 0),
                        CornerRadius = new CornerRadius(5),
                        Background = state == ButtonState.Normal ? Brushes.Transparent : Look.Brush(look.Colors.SmallButton),
                        Child = line,
                    };
                }, () =>
                {
                    model.ShowsLanguages = false;
                    model.OnLanguage(language);
                });
                if (isChosen) AutomationProperties.SetItemStatus(row, "chosen");
                rows.Children.Add(row);
            }
            return new Border
            {
                Width = 158,
                Padding = new Thickness(5),
                Background = Look.Brush(look.Colors.Panel),
                BorderBrush = Look.Brush(look.Colors.Edge),
                BorderThickness = new Thickness(0.7),
                CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(36, 0, 0, 9),
                Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.3, Color = Colors.Black },
                Child = rows,
            };
        }

        // Pieces

        private static TextBlock Words(string text, double size, FontWeight weight, uint argb, double brightness = 0,
            Thickness margin = default) =>
            new TextBlock
            {
                Text = text,
                FontFamily = Look.Font,
                FontSize = size,
                FontWeight = weight,
                Foreground = Look.Brush(argb, brightness),
                Margin = margin,
            };

        private static Image Picture(string name, double width, double height, Color current, Thickness margin = default) =>
            new Image
            {
                Source = Pictures.Image(name, current),
                Width = width,
                Height = height,
                Stretch = Stretch.Uniform,
                Margin = margin,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
    }

    /// <summary>
    /// A button of the menu. It is not focusable, so a click moves no keyboard focus and activates nothing: WPF asks for the
    /// focus only of focusable elements. It is still a button for UI Automation, so Narrator, and the check on GitHub, find
    /// it by its name. Only the window of the installation, which nobody dictates into, has one that is (SetupButton).
    /// </summary>
    internal class MenuButton : Button
    {
        private static readonly ControlTemplate Plain = MakeTemplate();
        private readonly Func<ButtonState, UIElement> look;
        /// <summary>The left button went down on this one and has not come up yet.</summary>
        private bool isHeld;

        public MenuButton(string name, Func<ButtonState, UIElement> look, Action action)
        {
            this.look = look;
            Template = Plain;
            Focusable = false;
            IsTabStop = false;
            Background = Brushes.Transparent;
            AutomationProperties.SetName(this, name);
            Click += (_, __) => action();
            Content = look(ButtonState.Normal);
        }

        /// <summary>The pointer came or went.</summary>
        public event Action<bool>? Hovered;

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            Refresh();
            Hovered?.Invoke(true);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            // Gone without holding on to the pointer: the press is over. Losing the capture alone does not end it, as a quick tap
            // may come up before Windows ever gave the capture.
            if (!IsMouseCaptured) isHeld = false;
            Refresh();
            Hovered?.Invoke(false);
        }

        // A press is counted from the messages of the mouse themselves, not as Button does it: Button asks Windows whether
        // the left button is still down when the message of its going down arrives, which a quick tap, the button down and
        // up at once as a touchpad sends it, may already have left behind. On GitHub two buttons of the menu let such taps
        // go by without a click while a third worked; counted this way, a press depends only on the messages it is made of.

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            isHeld = true;
            CaptureMouse();
            Refresh();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            var wasHeld = isHeld;
            isHeld = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Refresh();
            // As everywhere: letting go outside the button takes the press back.
            var point = e.GetPosition(this);
            if (wasHeld && point.X >= 0 && point.Y >= 0 && point.X < ActualWidth && point.Y < ActualHeight) OnClick();
        }

        private void Refresh() =>
            Content = look(isHeld ? ButtonState.Pressed : IsMouseOver ? ButtonState.Hovered : ButtonState.Normal);

        /// <summary>Only the content, on a transparent background, so that the whole of it can be clicked.</summary>
        private static ControlTemplate MakeTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            template.Seal();
            return template;
        }
    }
}
