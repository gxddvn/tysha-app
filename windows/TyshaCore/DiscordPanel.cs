using System;
using System.Collections.Generic;
using System.Linq;

namespace TyshaCore
{
    /// <summary>
    /// One element of a window, and all that Tysha may ask about it: never a label or a text. The same as WindowElement in
    /// DiscordPanel.swift. A question that gets no answer throws, so that a silent Discord does not look like an empty window.
    /// </summary>
    public interface IWindowElement<TElement> where TElement : IWindowElement<TElement>
    {
        IReadOnlyList<string> ClassNames { get; }
        bool IsSwitch { get; }
        IReadOnlyList<TElement> Children { get; }
    }

    /// <summary>The bottom-left panel of Discord, the only part of its window that Tysha uses.</summary>
    public sealed class DiscordPanel<TElement> where TElement : IWindowElement<TElement>
    {
        public DiscordPanel(TElement element, IReadOnlyList<TElement> switches, bool isInVoice)
        {
            Element = element;
            Switches = switches;
            IsInVoice = isInVoice;
        }

        public TElement Element { get; }

        /// <summary>The microphone, then the headphones. Found by their place: the labels depend on the language of
        /// Discord.</summary>
        public IReadOnlyList<TElement> Switches { get; }

        public bool IsInVoice { get; }

        public TElement? Headphones => Switches.Count == 2 ? Switches[1] : default;
    }

    public static class DiscordPanelSearch
    {
        /// <summary>Goes through the window in order and stops at the panel. The chat comes after it and is skipped
        /// anyway.</summary>
        public static DiscordPanel<TElement>? FindPanel<TElement>(this DiscordSettings settings, TElement window)
            where TElement : IWindowElement<TElement>
        {
            var waiting = new Stack<TElement>();
            waiting.Push(window);
            var visited = 0;
            while (waiting.Count > 0 && visited < settings.MaximumElements)
            {
                var element = waiting.Pop();
                visited++;
                var names = element.ClassNames;
                if (names.Any(name => name.StartsWith(settings.PanelClassPrefix, StringComparison.Ordinal)))
                    return settings.ReadPanel(element);
                if (names.Any(name => settings.ChatClassPrefixes.Any(chat => name.StartsWith(chat, StringComparison.Ordinal))))
                    continue;
                PushInOrder(waiting, element.Children);
            }
            return null;
        }

        /// <summary>Reads the panel again without looking for it.</summary>
        public static DiscordPanel<TElement> ReadPanel<TElement>(this DiscordSettings settings, TElement panel)
            where TElement : IWindowElement<TElement>
        {
            var waiting = new Stack<TElement>();
            waiting.Push(panel);
            var visited = 0;
            var switches = new List<TElement>();
            var isInVoice = false;
            while (waiting.Count > 0 && visited < settings.MaximumElements)
            {
                var element = waiting.Pop();
                visited++;
                if (element.IsSwitch) switches.Add(element);
                if (element.ClassNames.Any(name => name.StartsWith(settings.VoiceClassPrefix, StringComparison.Ordinal)))
                    isInVoice = true;
                PushInOrder(waiting, element.Children);
            }
            return new DiscordPanel<TElement>(panel, switches, isInVoice);
        }

        /// <summary>The first child comes out first.</summary>
        private static void PushInOrder<TElement>(Stack<TElement> waiting, IReadOnlyList<TElement> children)
        {
            for (var i = children.Count - 1; i >= 0; i--) waiting.Push(children[i]);
        }
    }

    /// <summary>The classes of an element as UI Automation gives them on Windows.</summary>
    public static class WindowClasses
    {
        /// <summary>
        /// UI Automation gives the whole class attribute of the page as one text, the Mac gives a list. The names are
        /// separated by any white space, as HTML has it.
        /// </summary>
        public static IReadOnlyList<string> Split(string? attribute) =>
            string.IsNullOrEmpty(attribute)
                ? Array.Empty<string>()
                : attribute!.Split(new[] { ' ', '\t', '\n', '\r', '\f' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
