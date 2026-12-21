using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// Discord stays in the background: Tysha.exe must not even be able to raise a window, move the focus or press a key.
    /// These tests read the functions of Windows that Tysha.exe declares, without starting it, so they run on the Mac too.
    /// The Mac has no such rule in a test: see windows/tests-on-one-system.md.
    /// </summary>
    public class ProgramBoundaryTests
    {
        /// <summary>Everything that shows, moves, raises or activates a window, or sends input or messages to one.</summary>
        private static readonly string[] Forbidden =
        {
            "SetForegroundWindow", "AllowSetForegroundWindow", "LockSetForegroundWindow", "SetActiveWindow", "SetFocus",
            "BringWindowToTop", "SwitchToThisWindow", "ShowWindow", "ShowWindowAsync", "ShowOwnedPopups", "OpenIcon",
            "SetWindowPos", "MoveWindow", "SetWindowPlacement", "BeginDeferWindowPos", "DeferWindowPos", "EndDeferWindowPos",
            "FlashWindow", "FlashWindowEx", "AttachThreadInput", "SendInput", "keybd_event", "mouse_event", "SetCursorPos",
            "SendMessage", "SendMessageTimeout", "SendNotifyMessage", "PostMessage", "PostThreadMessage", "SetWindowLong",
            "SetWindowLongPtr", "EnableWindow", "SetParent", "DwmSetWindowAttribute",
        };

        [Fact]
        public void TheProgramCannotRaiseAWindowOrPressAKey()
        {
            var declared = Imports().Select(import => import.Function).ToList();
            Assert.NotEmpty(declared);
            // Compared with an empty list, so that a failure names the functions.
            Assert.Equal(new string[0], declared.Where(function => Forbidden.Contains(WithoutCharacterSet(function))).ToArray());
        }

        /// <summary>What WPF and Windows Forms offer to take the focus: a window of their own, a message box, the keyboard
        /// focus. The menu is a popup of WPF, which Windows never activates, with buttons that cannot be focused
        /// (DM-APP-005). Windows Forms is not used at all: its icon next to the clock activates its window for its menu.</summary>
        private static readonly string[] FocusTypes =
        {
            "System.Windows.Window", "System.Windows.MessageBox", "System.Windows.Input.Keyboard", "System.Windows.Input.FocusManager",
            "System.Windows.Controls.ContextMenu", "System.Windows.Controls.ToolTip", "System.Windows.Interop.WindowInteropHelper",
        };

        private static readonly string[] FocusMembers = { "Focus", "Activate", "ShowDialog", "MoveFocus" };

        [Fact]
        public void TheMenuCannotTakeTheFocus()
        {
            var types = new List<string>();
            var members = new List<string>();
            using (var file = File.OpenRead(Program()))
            using (var pe = new PEReader(file))
            {
                var metadata = pe.GetMetadataReader();
                foreach (var handle in metadata.TypeReferences)
                {
                    var type = metadata.GetTypeReference(handle);
                    types.Add($"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}");
                }
                foreach (var handle in metadata.MemberReferences)
                {
                    var member = metadata.GetMemberReference(handle);
                    var parent = member.Parent.Kind == HandleKind.TypeReference
                        ? metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name)
                        : "";
                    members.Add($"{parent}.{metadata.GetString(member.Name)}");
                }
            }
            // The menu is there: otherwise this test would prove nothing.
            Assert.Contains("System.Windows.Controls.Primitives.Popup", types);
            Assert.Equal(new string[0], types.Where(type => FocusTypes.Contains(type) || type.StartsWith("System.Windows.Forms.", StringComparison.Ordinal)).ToArray());
            Assert.Equal(new string[0], members.Where(member => FocusMembers.Any(name => member.EndsWith("." + name, StringComparison.Ordinal))).ToArray());
        }

        [Fact]
        public void TheProgramAsksUiAutomationForNoFocus()
        {
            // The only way UI Automation moves the focus is a method of an element. Its slot keeps its place in the table of
            // the interface, under a name that says it must never be called.
            var methods = ComMethods().ToList();
            Assert.Contains("IUIAutomationElement.Slot01_SetFocus_NeverCalled", methods);
            Assert.Equal(new string[0], methods.Where(method => method.EndsWith(".SetFocus", StringComparison.Ordinal)).ToArray());
            Assert.Contains("IUIAutomation2.SetAutoSetFocus", methods);
        }

        [Fact]
        public void TheProgramSeesTheMicrophoneOnlyThroughWindows()
        {
            // The check on GitHub gives Tysha a fake microphone (windows/FakeMicrophone). Tysha.exe must have no such way:
            // its only microphone is the audio sessions of Windows, and only its Program.cs picks one.
            var microphones = new List<string>();
            using (var file = File.OpenRead(Program()))
            using (var pe = new PEReader(file))
            {
                var metadata = pe.GetMetadataReader();
                foreach (var typeHandle in metadata.TypeDefinitions)
                {
                    var type = metadata.GetTypeDefinition(typeHandle);
                    foreach (var implementation in type.GetInterfaceImplementations())
                    {
                        var handle = metadata.GetInterfaceImplementation(implementation).Interface;
                        if (handle.Kind == HandleKind.TypeDefinition
                            && metadata.GetString(metadata.GetTypeDefinition((TypeDefinitionHandle)handle).Name) == "IMicrophoneSource")
                            microphones.Add(metadata.GetString(type.Name));
                    }
                }
            }
            Assert.Equal(new[] { "AudioSessions" }, microphones.ToArray());
            Assert.DoesNotContain("TyshaWithFakeMicrophone", File.ReadAllText(Path.Combine(Windows(), "Tysha", "Tysha.csproj")));
        }

        private static string WithoutCharacterSet(string function) =>
            function.Length > 1 && (function.EndsWith("W", StringComparison.Ordinal) || function.EndsWith("A", StringComparison.Ordinal))
                && char.IsLower(function[function.Length - 2])
                ? function.Substring(0, function.Length - 1)
                : function;

        private static IEnumerable<(string Library, string Function)> Imports()
        {
            using var file = File.OpenRead(Program());
            using var pe = new PEReader(file);
            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.MethodDefinitions)
            {
                var method = metadata.GetMethodDefinition(handle);
                if ((method.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) == 0) continue;
                var import = method.GetImport();
                var library = metadata.GetString(metadata.GetModuleReference(import.Module).Name);
                yield return (library, metadata.GetString(import.Name));
            }
        }

        private static IEnumerable<string> ComMethods()
        {
            using var file = File.OpenRead(Program());
            using var pe = new PEReader(file);
            var metadata = pe.GetMetadataReader();
            foreach (var typeHandle in metadata.TypeDefinitions)
            {
                var type = metadata.GetTypeDefinition(typeHandle);
                if ((type.Attributes & System.Reflection.TypeAttributes.Interface) == 0) continue;
                var name = metadata.GetString(type.Name);
                foreach (var methodHandle in type.GetMethods())
                    yield return $"{name}.{metadata.GetString(metadata.GetMethodDefinition(methodHandle).Name)}";
            }
        }

        /// <summary>Tysha.exe of the same configuration, built by `dotnet test` before the tests.</summary>
        private static string Program()
        {
            var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var configuration = output.Parent!.Name;
            var program = Path.Combine(Windows(), "Tysha", "bin", configuration, "net48", "Tysha.exe");
            Assert.True(File.Exists(program), $"no {program}");
            return program;
        }

        /// <summary>The folder windows/ of the repository.</summary>
        private static string Windows() =>
            new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Parent!.Parent!.Parent!.Parent!.FullName;
    }
}
