using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using TyshaCore;

namespace Tysha
{
    /// <summary>
    /// Draws one page of the window that installs, updates and removes Tysha: the cat on the left, what to do on the right.
    /// The sizes are in docs/specs/DM-APP-006.md, the colours are those of the menu. It only draws: which page it is, SetupPage
    /// says, and the window around it is SetupWindow. MenuCheck draws the same pages for the pictures on GitHub.
    /// </summary>
    internal sealed class SetupView
    {
        public const double Width = 680;
        /// <summary>A long reason of a problem makes the window higher.</summary>
        public const double LeastHeight = 384;
        /// <summary>Room for the shadow: the window is this much larger on every side.</summary>
        public const double ShadowRoom = 32;
        private const double Corners = 16;
        private const double SceneWidth = 256;
        /// <summary>Between the coloured part and the words, and between the words and the right edge.</summary>
        private const double Side = 30;
        private const double WordsWidth = Width - SceneWidth - 2 * Side;

        private readonly SetupPage page;
        private readonly Texts texts;
        private readonly Look look;

        public SetupView(SetupPage page, Texts texts, Theme theme)
        {
            this.page = page;
            this.texts = texts;
            look = new Look(theme);
        }

        public Action OnMain { get; set; } = () => { };
        public Action OnOther { get; set; } = () => { };
        public Action OnClose { get; set; } = () => { };
        public Action<Language> OnLanguage { get; set; } = _ => { };

        private uint MainColour => page.IsDestructive ? look.Colors.Red : look.Colors.Violet;

        /// <summary>White on the darker colours of the light theme, ink on the lighter ones of the dark theme.</summary>
        private uint OnMainColour => look.Theme == Theme.Light ? Look.White : MenuColors.Ink;

        /// <summary>The page with its shadow.</summary>
        public FrameworkElement Build()
        {
            var content = new Grid { Width = Width, MinHeight = LeastHeight };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SceneWidth) });
            content.ColumnDefinitions.Add(new ColumnDefinition());
            content.Children.Add(Scene());
            var right = Right();
            Grid.SetColumn(right, 1);
            content.Children.Add(right);

            var panel = new Border
            {
                Background = Look.Brush(look.Colors.Panel),
                CornerRadius = new CornerRadius(Corners),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.3, Color = Colors.Black },
            };
            var edge = new Border
            {
                BorderBrush = Look.Brush(look.Colors.Edge),
                BorderThickness = new Thickness(0.7),
                CornerRadius = new CornerRadius(Corners),
                IsHitTestVisible = false,
            };
            var root = new Grid { Margin = new Thickness(ShadowRoom), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            // The shadow under the content and not around it: an effect makes the words inside it blurred.
            root.Children.Add(panel);
            root.Children.Add(content);
            root.Children.Add(edge);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);

            content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // Rounded corners: the coloured part would otherwise stick out of them.
            content.Clip = new RectangleGeometry(new System.Windows.Rect(content.DesiredSize), Corners, Corners);
            return root;
        }

        // The coloured part: the name, what is going on, and the cat.

        private FrameworkElement Scene()
        {
            var (top, bottom) = MenuColors.Scene(page.Mood);
            var scene = new Grid { ClipToBounds = true, Background = new LinearGradientBrush(Look.Color(top), Look.Color(bottom), 90) };
            // Both hold on to the bottom, so that the cat sits on it in a higher window too.
            scene.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 280,
                Height = 280,
                Fill = Look.Brush(Look.WithOpacity(Look.White, 0.25)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(-12, 0, -12, 4),
            });
            const double cat = 224;
            scene.Children.Add(new Image
            {
                Source = Pictures.Image(page.Cat, Colors.Black),
                Width = cat,
                Height = cat * 700 / 760,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                // The picture has a little room under the chin.
                Margin = new Thickness(0, 0, 0, -20),
            });
            var words = new StackPanel { Margin = new Thickness(24, 22, 16, 0) };
            words.Children.Add(Words("Tysha", 26, 32, FontWeights.Bold, MenuColors.Ink));
            if (page.Part != null) words.Children.Add(Words(page.Part, 13, 18, FontWeights.SemiBold, MenuColors.Ink, new Thickness(0, 1, 0, 0)));
            scene.Children.Add(words);
            return scene;
        }

        // The right part: the languages and the cross, the words, the buttons.

        private FrameworkElement Right()
        {
            var right = new DockPanel();
            var top = Top();
            DockPanel.SetDock(top, Dock.Top);
            right.Children.Add(top);
            var buttons = Buttons();
            DockPanel.SetDock(buttons, Dock.Bottom);
            right.Children.Add(buttons);

            var words = new StackPanel { Margin = new Thickness(Side, 24, Side, 20) };
            var title = Words(page.Title, 23, 30, FontWeights.Bold, look.Colors.Text, new Thickness(0, 0, 0, 16));
            Balance(title, WordsWidth);
            words.Children.Add(title);
            for (var index = 0; index < page.Points.Count; index++) words.Children.Add(Point(index));
            if (page.Text != null) words.Children.Add(Words(page.Text, 14, 22, FontWeights.Normal, look.Colors.Text));
            right.Children.Add(words);
            return right;
        }

        private FrameworkElement Top()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Height = 34, Margin = new Thickness(0, 16, 18, 0) };
            var languages = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var language in Languages.All) languages.Children.Add(LanguageButton(language));
            row.Children.Add(new Border
            {
                Background = Look.Brush(look.Colors.SmallButton),
                CornerRadius = new CornerRadius(17),
                Padding = new Thickness(3),
                Child = languages,
            });
            if (page.IsBusy) return row;
            row.Children.Add(new SetupButton(texts.Close, 16, state =>
            {
                var circle = new Grid { Width = 32, Height = 32 };
                circle.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Small(state) });
                circle.Children.Add(Picture("close", 11, 11, Look.Color(look.Colors.Text)));
                return circle;
            }, () => OnClose())
            {
                IsCancel = true,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
            });
            return row;
        }

        private UIElement LanguageButton(Language language)
        {
            var isChosen = language == texts.Language;
            var button = new SetupButton(language.Name(), 14, state =>
            {
                var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                line.Children.Add(Picture(language.Flag(), 18, 12, Colors.Black, new Thickness(0, 0, 6, 0)));
                line.Children.Add(Words(language.Name(), 12, 16, FontWeights.SemiBold, look.Colors.Text));
                return new Border
                {
                    Height = 28,
                    Padding = new Thickness(11, 0, 11, 0),
                    CornerRadius = new CornerRadius(14),
                    Background = isChosen ? Look.Brush(look.Theme == Theme.Light ? Look.White : ChosenOnDark)
                        : state == ButtonState.Normal ? Brushes.Transparent : Look.Brush(look.Colors.SmallButton),
                    Child = line,
                };
            }, () =>
            {
                if (!isChosen) OnLanguage(language);
            });
            // As in the menu: a screen reader says which one it is.
            if (isChosen) AutomationProperties.SetItemStatus(button, "chosen");
            return button;
        }

        private const uint ChosenOnDark = 0xFF55555E;

        private UIElement Point(int index)
        {
            var circle = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Top };
            circle.Children.Add(new System.Windows.Shapes.Ellipse { Fill = Look.Brush(MainColour) });
            if (page.AreSteps)
            {
                var number = Words((index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), 12, 16, FontWeights.Bold, OnMainColour);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                circle.Children.Add(number);
            }
            else circle.Children.Add(Picture("checkmark", 13, 13, Look.Color(OnMainColour)));

            var row = new DockPanel { Margin = new Thickness(0, index == 0 ? 0 : 14, 0, 0) };
            row.Children.Add(circle);
            row.Children.Add(Words(page.Points[index], 14, 22, FontWeights.Normal, look.Colors.Text, new Thickness(11, 0, 0, 0)));
            return row;
        }

        private FrameworkElement Buttons()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(Side, 0, Side, 22) };
            if (page.Other != null)
            {
                row.Children.Add(new SetupButton(page.Other, 22, state => Pill(page.Other, 14, FontWeights.SemiBold, look.Colors.Text, Small(state), 20, 0), () => OnOther())
                {
                    // An Enter pressed by chance must not remove Tysha.
                    IsDefault = page.IsDestructive,
                    Margin = new Thickness(0, 0, 10, 0),
                });
            }
            row.Children.Add(new SetupButton(page.Main, 22,
                state => Pill(page.Main, 15, FontWeights.Bold, OnMainColour, Look.Brush(MainColour, state.Brightness()), 26, 132), () => OnMain())
            {
                IsDefault = !page.IsDestructive,
                IsEnabled = !page.IsBusy,
                Opacity = page.IsBusy ? 0.55 : 1,
            });
            return row;
        }

        private static UIElement Pill(string text, double size, FontWeight weight, uint colour, Brush background, double padding, double leastWidth)
        {
            var words = Words(text, size, 20, weight, colour);
            words.TextWrapping = TextWrapping.NoWrap;
            words.HorizontalAlignment = HorizontalAlignment.Center;
            words.VerticalAlignment = VerticalAlignment.Center;
            return new Border
            {
                Height = 44,
                MinWidth = leastWidth,
                Padding = new Thickness(padding, 0, padding, 1),
                CornerRadius = new CornerRadius(22),
                Background = background,
                Child = words,
            };
        }

        /// <summary>The quiet background. It is seen through, so a brightness would not show: it gets thicker instead.</summary>
        private Brush Small(ButtonState state)
        {
            var colour = look.Colors.SmallButton;
            var thicker = state == ButtonState.Pressed ? 2.2 : state == ButtonState.Hovered ? 1.6 : 1;
            return Look.Brush(Look.WithOpacity(colour, (colour >> 24) / 255.0 * thicker));
        }

        // Pieces

        private static TextBlock Words(string text, double size, double line, FontWeight weight, uint argb, Thickness margin = default) =>
            new TextBlock
            {
                Text = Together(text),
                FontFamily = Look.Font,
                FontSize = size,
                FontWeight = weight,
                Foreground = Look.Brush(argb),
                TextWrapping = TextWrapping.Wrap,
                LineHeight = line,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = margin,
            };

        /// <summary>A word of one letter goes to the next line with the word after it: no "з" or "I" alone at the end.</summary>
        private static string Together(string text) => Regex.Replace(text, @"(?<![\p{L}\p{N}’])(\p{L}) ", "$1\u00A0");

        /// <summary>Lines of about the same length: as narrow as it can be without one more line.</summary>
        private static void Balance(TextBlock words, double width)
        {
            double Height(double at)
            {
                words.Width = at;
                words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return words.DesiredSize.Height;
            }

            words.HorizontalAlignment = HorizontalAlignment.Left;
            var height = Height(width);
            var narrow = width;
            // Not narrower than half: a title of one line stays as it is.
            while (narrow - 4 > width / 2 && Height(narrow - 4) <= height) narrow -= 4;
            // A little room, because Windows rounds to whole pixels.
            words.Width = Math.Min(width, narrow + 2);
        }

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
    /// A button of the window of the installation. It hears the pointer as the buttons of the menu do, but the keyboard may
    /// come to it: this window belongs to a copy that a person has opened, and nobody dictates into it.
    /// </summary>
    internal sealed class SetupButton : MenuButton
    {
        /// <param name="corners">Of the button itself, for the ring around the one that has the keyboard.</param>
        public SetupButton(string name, double corners, Func<ButtonState, UIElement> look, Action action) : base(name, look, action)
        {
            Focusable = true;
            IsTabStop = true;
            FocusVisualStyle = Ring(corners);
        }

        /// <summary>Only for Tab: WPF shows it after a key, not after a click. In violet, which both themes have.</summary>
        private static Style Ring(double corners)
        {
            var ring = new FrameworkElementFactory(typeof(System.Windows.Shapes.Rectangle));
            ring.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Look.Brush(MenuColors.Dark.Violet));
            ring.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2.0);
            ring.SetValue(System.Windows.Shapes.Rectangle.RadiusXProperty, corners + 3);
            ring.SetValue(System.Windows.Shapes.Rectangle.RadiusYProperty, corners + 3);
            ring.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
            ring.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            var style = new Style(typeof(Control));
            style.Setters.Add(new Setter(TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = ring }));
            style.Seal();
            return style;
        }
    }
}
