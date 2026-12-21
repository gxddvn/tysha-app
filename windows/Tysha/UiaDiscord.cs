using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using TyshaCore;

namespace Tysha
{
    /// <summary>Discord kept Tysha waiting for the whole allowed time.</summary>
    internal sealed class DiscordSilentException : Exception
    {
        public DiscordSilentException(string what) : base(what)
        {
        }
    }

    /// <summary>What one look took from UI Automation. Everything is given back when the look ends: an element Tysha keeps
    /// would keep its counterpart alive inside Discord.</summary>
    internal sealed class LookScope
    {
        private readonly List<object> held = new List<object>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private bool looking = true;

        public int Questions { get; set; }
        public int Elements { get; set; }

        /// <summary>How long the look has taken; null once it has ended and only its button is used.</summary>
        public double? LookingSeconds => looking ? clock.Elapsed.TotalSeconds : (double?)null;

        /// <summary>The press and its confirmation have limits of their own.</summary>
        public void LookEnded() => looking = false;

        public T Hold<T>(T comObject) where T : class
        {
            held.Add(comObject);
            return comObject;
        }

        public void Release()
        {
            var released = new HashSet<object>(new ReferenceComparer());
            foreach (var each in held)
            {
                if (!released.Add(each) || !Marshal.IsComObject(each)) continue;
                try
                {
                    Marshal.FinalReleaseComObject(each);
                }
                catch (Exception)
                {
                    // Gone already; the garbage collector has the rest.
                }
            }
            held.Clear();
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }

    /// <summary>
    /// The UI Automation of one thread: the object of Windows, its settings and the questions Tysha asks. Must be created and
    /// used on one thread of the multithreaded apartment, as Microsoft asks of UI Automation clients.
    /// </summary>
    internal sealed class UiaSession : IDisposable
    {
        private readonly IUIAutomation2 automation;

        public UiaSession(DiscordSettings settings)
        {
            Settings = settings;
            automation = (IUIAutomation2)new AutomationObject();
            // By default a pattern method such as Toggle first moves the focus to the element. Tysha must never do that.
            AutoSetFocusOff = automation.SetAutoSetFocus(false) == Uia.Ok
                && automation.GetAutoSetFocus(out var autoSetFocus) == Uia.Ok && !autoSetFocus;
            if (!AutoSetFocusOff) throw new InvalidOperationException("UI Automation does not let Tysha switch off the automatic focus");
            var milliseconds = (uint)Math.Round(settings.AnswerSeconds * 1000);
            automation.SetConnectionTimeout(milliseconds);
            automation.SetTransactionTimeout(milliseconds);
            automation.GetConnectionTimeout(out var connection);
            automation.GetTransactionTimeout(out var transaction);
            Timeouts = $"connection {connection} ms, transaction {transaction} ms";

            Check(automation.CreateTrueCondition(out var condition), "a condition");
            TrueCondition = condition;
            ElementRequest = Request(Uia.ClassNameProperty, Uia.AriaRoleProperty);
            SignsRequest = Request(Uia.ClassNameProperty, Uia.ToggleStateProperty);
        }

        public DiscordSettings Settings { get; }
        public bool AutoSetFocusOff { get; }
        public string Timeouts { get; }
        public IUIAutomationCondition TrueCondition { get; }

        /// <summary>The class and the role of each element, asked with the element itself: one question instead of three.</summary>
        public IUIAutomationCacheRequest ElementRequest { get; }

        /// <summary>The class and the state of a button.</summary>
        public IUIAutomationCacheRequest SignsRequest { get; }

        /// <summary>The page in a window of Discord. Asking for its class is what makes Chromium build the elements of the
        /// page (DM-RES-003), so a fresh one is taken each time: the first one may be replaced.</summary>
        public UiaElement? Page(long window, LookScope scope)
        {
            IUIAutomationElement? element = null;
            var answered = Ask(scope, "the page", () => automation.ElementFromHandleBuildCache(new IntPtr(window), ElementRequest, out element));
            return answered && element != null ? new UiaElement(this, scope, scope.Hold(element)) : null;
        }

        /// <summary>
        /// Asks Discord one question. A question that failed is an empty answer, like an element that is gone, unless Discord
        /// kept Tysha waiting: that is silence, as on the Mac. So is a look that has taken too long in all.
        /// </summary>
        /// <returns>Whether the answer came.</returns>
        public bool Ask(LookScope scope, string what, Func<int> question) => Question(scope, what, question) == Uia.Ok;

        /// <summary>A question whose failure must be told, such as the press.</summary>
        public void Must(LookScope scope, string what, Func<int> question)
        {
            var result = Question(scope, what, question);
            if (result != Uia.Ok) throw new InvalidOperationException($"{what} failed, HRESULT 0x{result:X8}");
        }

        private int Question(LookScope scope, string what, Func<int> question)
        {
            if (scope.LookingSeconds is double seconds && seconds > Settings.LookSeconds)
                throw new DiscordSilentException($"the look took more than {Settings.LookSeconds:0.#} s, {scope.Elements} elements");
            scope.Questions++;
            var clock = Stopwatch.StartNew();
            var result = question();
            if (result != Uia.Ok && (result == Uia.Timeout || clock.Elapsed.TotalSeconds > Settings.AnswerSeconds / 2))
                throw new DiscordSilentException($"{what}: no answer in {clock.ElapsedMilliseconds} ms, HRESULT 0x{result:X8}");
            return result;
        }

        public void Dispose()
        {
            foreach (var each in new object[] { SignsRequest, ElementRequest, TrueCondition, automation })
                Marshal.FinalReleaseComObject(each);
        }

        private IUIAutomationCacheRequest Request(params int[] properties)
        {
            Check(automation.CreateCacheRequest(out var request), "a cache request");
            foreach (var property in properties) Check(request.AddProperty(property), $"property {property}");
            Check(request.SetTreeScope(TreeScope.Element), "the scope");
            // The raw view: every element, as the Mac sees them. A new cache request has the control view.
            Check(request.SetTreeFilter(TrueCondition), "the raw view");
            Check(request.SetAutomationElementMode(Uia.AutomationElementModeFull), "full elements");
            return request;
        }

        private static void Check(int result, string what)
        {
            if (result != Uia.Ok) throw new InvalidOperationException($"UI Automation cannot make {what}, HRESULT 0x{result:X8}");
        }
    }

    /// <summary>One element of Discord's page through UI Automation: its classes and its role, nothing else. Like
    /// AccessibilityElement.swift on the Mac.</summary>
    internal sealed class UiaElement : IWindowElement<UiaElement>
    {
        private readonly UiaSession session;
        private readonly LookScope scope;

        public UiaElement(UiaSession session, LookScope scope, IUIAutomationElement element)
        {
            this.session = session;
            this.scope = scope;
            Com = element;
            scope.Elements++;
            ClassAttribute = Cached(element, Uia.ClassNameProperty) as string ?? "";
            AriaRole = Cached(element, Uia.AriaRoleProperty) as string;
            ClassNames = WindowClasses.Split(ClassAttribute);
        }

        public IUIAutomationElement Com { get; }
        public string ClassAttribute { get; }
        public string? AriaRole { get; }
        public IReadOnlyList<string> ClassNames { get; }

        public bool IsSwitch => string.Equals(AriaRole, session.Settings.SwitchRole, StringComparison.OrdinalIgnoreCase);

        /// <summary>Asked anew each time: the panel is read again after Discord has caught up.</summary>
        public IReadOnlyList<UiaElement> Children
        {
            get
            {
                IUIAutomationElementArray? found = null;
                if (!session.Ask(scope, "the children", () => Com.FindAllBuildCache(TreeScope.Children, session.TrueCondition,
                        session.ElementRequest, out found)) || found == null)
                    return new UiaElement[0];
                scope.Hold(found);
                if (found.GetLength(out var length) != Uia.Ok) return new UiaElement[0];
                var children = new List<UiaElement>(length);
                for (var i = 0; i < length; i++)
                {
                    if (found.GetElement(i, out var child) == Uia.Ok && child != null)
                        children.Add(new UiaElement(session, scope, scope.Hold(child)));
                }
                return children;
            }
        }

        /// <summary>For a switch: what it shows now. A button that is gone shows nothing, which no rule takes for a state.</summary>
        public ButtonSigns Signs()
        {
            IUIAutomationElement? updated = null;
            if (!session.Ask(scope, "the button", () => Com.BuildUpdatedCache(session.SignsRequest, out updated)) || updated == null)
                return new ButtonSigns(null, false);
            scope.Hold(updated);
            var classes = WindowClasses.Split(Cached(updated, Uia.ClassNameProperty) as string);
            var state = Cached(updated, Uia.ToggleStateProperty) as int?;
            bool? isPressed = state switch
            {
                Uia.ToggleOn => true,
                Uia.ToggleOff => false,
                _ => null,
            };
            return new ButtonSigns(isPressed, classes.Any(name => name.StartsWith(session.Settings.RedClassPrefix, StringComparison.Ordinal)));
        }

        /// <summary>Presses the switch, as a click on it would: the default action of the page, not the mouse.</summary>
        public void Toggle()
        {
            var toggle = Pattern<IUIAutomationTogglePattern>(Uia.TogglePattern, Uia.TogglePatternInterface, "the toggle");
            session.Must(scope, "the press", toggle.Toggle);
        }

        /// <summary>Changes nothing in a panel that is always in its place, but makes Discord send the changes it has kept
        /// back. AXScrollToVisible on the Mac.</summary>
        public void ScrollIntoView()
        {
            var scroll = Pattern<IUIAutomationScrollItemPattern>(Uia.ScrollItemPattern, Uia.ScrollItemPatternInterface, "the scroll item");
            session.Must(scope, "the catch-up", scroll.ScrollIntoView);
        }

        /// <summary>For the diagnosis only: also the label of a switch, which only names it in the language of Discord.</summary>
        public string Describe(bool withLabel)
        {
            var parts = new List<string>
            {
                $"classes \"{ClassAttribute}\"",
                $"role {AriaRole ?? "none"}",
                $"control type {Current(Uia.ControlTypeProperty) ?? "unknown"}",
            };
            if (withLabel) parts.Add($"label \"{Current(Uia.NameProperty) ?? ""}\"");
            if (Current(Uia.ToggleStateProperty) is int state) parts.Add($"toggle state {state}");
            return string.Join(", ", parts);
        }

        private object? Current(int property)
        {
            object? value = null;
            try
            {
                return session.Ask(scope, "a property", () => Com.GetCurrentPropertyValue(property, out value)) && IsValue(value) ? value : null;
            }
            catch (DiscordSilentException)
            {
                return null;
            }
        }

        private T Pattern<T>(int pattern, Guid id, string what) where T : class
        {
            object? found = null;
            var iid = id;
            if (!session.Ask(scope, what, () => Com.GetCurrentPatternAs(pattern, ref iid, out found)) || !(found is T typed))
                throw new InvalidOperationException($"{what} is not there");
            return scope.Hold(typed);
        }

        private object? Cached(IUIAutomationElement element, int property) =>
            element.GetCachedPropertyValue(property, out var value) == Uia.Ok && IsValue(value) ? value : null;

        /// <summary>A property that is not supported comes as a special COM object, not as a value.</summary>
        private bool IsValue(object? value)
        {
            if (value == null) return false;
            if (!Marshal.IsComObject(value)) return true;
            scope.Hold(value);
            return false;
        }
    }

    /// <summary>The headphones of a panel that one look has found.</summary>
    internal sealed class UiaButton : IHeadphonesButton
    {
        private readonly UiaElement microphone;
        private readonly UiaElement headphones;
        private readonly Action<string> onProblem;

        public UiaButton(UiaElement microphone, UiaElement headphones, Action<string> onProblem)
        {
            this.microphone = microphone;
            this.headphones = headphones;
            this.onProblem = onProblem;
        }

        /// <summary>A press that failed may still have reached Discord: the command goes on to ask Discord what it did.</summary>
        public void Press()
        {
            try
            {
                headphones.Toggle();
            }
            catch (Exception failure)
            {
                onProblem($"the press failed: {failure.Message}");
                throw;
            }
        }

        public void CatchUp() => microphone.ScrollIntoView();
        public ButtonSigns Read() => headphones.Signs();
    }

    /// <summary>What one look did, for the diagnosis.</summary>
    internal sealed class LookReport
    {
        public HashSet<int> Processes { get; set; } = new HashSet<int>();
        public List<WindowInfo> Windows { get; } = new List<WindowInfo>();
        public List<string> Tries { get; } = new List<string>();
        public string? Lock { get; set; }
        public string? Reach { get; set; }
        public int Questions { get; set; }
        public int Elements { get; set; }
        public long Milliseconds { get; set; }
        public string? Problem { get; set; }
    }

    /// <summary>
    /// The way Tysha reaches Discord on Windows: UI Automation, the same buttons and classes as on the Mac (DM-RES-003). It
    /// only reads and presses: it never moves, shows or activates a window and sets the focus nowhere.
    /// </summary>
    internal sealed class UiaDiscord : IDiscordWay, IDisposable
    {
        private readonly DiscordSettings settings;
        private readonly Action<string> onProblem;
        private readonly int? ownIntegrity;
        private UiaSession? session;

        public UiaDiscord(DiscordSettings settings, Action<string> onProblem)
        {
            this.settings = settings;
            this.onProblem = onProblem;
            ownIntegrity = DiscordSystem.OwnIntegrity();
        }

        /// <summary>The Discord process whose page showed the buttons the last time; null while they are not seen.</summary>
        public int? ReadyProcess { get; private set; }

        /// <summary>The window of the page where the panel was found the last time.</summary>
        public long? LastFound { get; private set; }

        public LookReport LastReport { get; private set; } = new LookReport();

        public int? OwnIntegrity => ownIntegrity;

        /// <summary>For the diagnosis: called with the panel of each look that found one, while its elements are alive.</summary>
        public Action<DiscordPanel<UiaElement>>? OnPanel { get; set; }

        public UiaSession? Session => Ready() ? session : null;

        public DiscordLook Look()
        {
            var report = new LookReport();
            var clock = Stopwatch.StartNew();
            var scope = new LookScope();
            try
            {
                var look = Look(report, scope);
                scope.LookEnded();
                if (look.Headphones == null) scope.Release();
                return new DiscordLook(look.Reading, look.Headphones, scope.Release);
            }
            catch (Exception unexpected)
            {
                scope.Release();
                report.Problem = unexpected is DiscordSilentException ? unexpected.Message : $"the look failed: {unexpected}";
                if (!(unexpected is DiscordSilentException))
                {
                    onProblem(report.Problem);
                    // UI Automation itself may be broken, for example after a restart of Explorer: the next look makes it anew.
                    DropSession();
                }
                Forget();
                return new DiscordLook(new DiscordReading(UnknownReason.DiscordNotAnswering));
            }
            finally
            {
                report.Questions = scope.Questions;
                report.Elements = scope.Elements;
                report.Milliseconds = clock.ElapsedMilliseconds;
                LastReport = report;
            }
        }

        public void Dispose() => DropSession();

        private void DropSession()
        {
            try
            {
                session?.Dispose();
            }
            catch (Exception)
            {
                // Broken already.
            }
            session = null;
        }

        private DiscordLook Look(LookReport report, LookScope scope)
        {
            report.Processes = DiscordSystem.Processes(settings);
            if (report.Processes.Count == 0) return Unknown(UnknownReason.DiscordNotRunning);
            // Before anything else that asks Windows: this costs nothing, and the screen may stay locked all night.
            var locked = DiscordSystem.IsScreenLocked(out var lockDetail);
            report.Lock = lockDetail;
            if (locked) return Unknown(UnknownReason.ScreenLocked);

            report.Windows.AddRange(DiscordSystem.Windows(report.Processes));
            var places = DiscordWindows.PlacesToLook(report.Windows, settings, LastFound);
            var owners = (places.Count > 0 ? places : report.Windows).Select(window => window.ProcessId).Distinct().ToList();
            foreach (var owner in owners)
            {
                var level = DiscordSystem.Integrity(owner, out var denied);
                report.Reach = $"Tysha {Level(ownIntegrity)}, Discord {owner} {(denied ? "does not tell its level" : Level(level))}";
                if (!DiscordAccess.CanReach(ownIntegrity, level, denied)) return Unknown(UnknownReason.DiscordElevated);
            }
            if (places.Count == 0) return Unknown(UnknownReason.ButtonsNotVisible);
            if (!Ready()) return new DiscordLook(new DiscordReading(UnknownReason.DiscordNotAnswering));

            foreach (var place in places)
            {
                var started = scope.Elements;
                var page = session!.Page(place.Handle, scope);
                if (page == null)
                {
                    report.Tries.Add($"{WindowView.Hex(place.Handle)}: no page");
                    continue;
                }
                var panel = FreshPanel(page);
                if (panel == null)
                {
                    report.Tries.Add($"{WindowView.Hex(place.Handle)}: no panel in {scope.Elements - started} elements");
                    continue;
                }
                report.Tries.Add($"{WindowView.Hex(place.Handle)}: the panel, {scope.Elements - started} elements");
                LastFound = place.Handle;
                ReadyProcess = place.ProcessId;
                OnPanel?.Invoke(panel);
                var reading = new DiscordReading(panel.Switches.Select(element => element.Signs()).ToList(), panel.IsInVoice);
                var button = panel.Switches.Count == 2 ? new UiaButton(panel.Switches[0], panel.Switches[1], onProblem) : null;
                return new DiscordLook(reading, reading.Headphones.Kind == HeadphonesStateKind.Unknown ? null : button);
            }
            Forget();
            return Unknown(UnknownReason.ButtonsNotVisible);
        }

        /// <summary>A window that is not visible shows its state one change late, until something asks it to catch up.</summary>
        private DiscordPanel<UiaElement>? FreshPanel(UiaElement page)
        {
            var panel = settings.FindPanel(page);
            if (panel == null) return null;
            CatchUp(panel);
            System.Threading.Thread.Sleep(TimeSpan.FromSeconds(settings.RefreshSeconds));
            var fresh = settings.ReadPanel(panel.Element);
            // Otherwise the panel itself was replaced meanwhile.
            return fresh.Switches.Count == panel.Switches.Count ? fresh : settings.FindPanel(page);
        }

        private static void CatchUp(DiscordPanel<UiaElement> panel)
        {
            try
            {
                panel.Switches.FirstOrDefault()?.ScrollIntoView();
            }
            catch (InvalidOperationException)
            {
                // Then the state may be one change late; the signs of the button tell whether they agree.
            }
        }

        private DiscordLook Unknown(UnknownReason reason)
        {
            if (reason != UnknownReason.DiscordNotAnswering) Forget();
            return new DiscordLook(new DiscordReading(reason));
        }

        private void Forget()
        {
            ReadyProcess = null;
        }

        /// <summary>UI Automation is made at the first look, on the thread that looks.</summary>
        private bool Ready()
        {
            if (session != null) return true;
            try
            {
                session = new UiaSession(settings);
                return true;
            }
            catch (Exception failure)
            {
                onProblem($"cannot start UI Automation: {failure.Message}");
                return false;
            }
        }

        private static string Level(int? level) => level is int known ? IntegrityLevels.Name(known) : "of an unknown level";
    }
}
