using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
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
        /// (DM-APP-005). The only window is the one of the installation, see TheWindowIsOnlyForACopyOpenedByHand. Windows Forms is not used at all: its icon next to the clock activates its window for its menu.</summary>
        private static readonly string[] FocusTypes =
        {
            "System.Windows.MessageBox", "System.Windows.Input.Keyboard", "System.Windows.Input.FocusManager",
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
            var project = File.ReadAllText(Path.Combine(Windows(), "Tysha", "Tysha.csproj"));
            Assert.DoesNotContain("TyshaWithFakeMicrophone", project);
            // The check of DM-APP-006 gives the fake one its folder in a variable of the environment, and builds a newer
            // version to update with. Tysha.exe knows neither.
            Assert.DoesNotContain("NEWER_FOR_CHECK", project);
            Assert.DoesNotContain(Strings(), text => text.Contains("TYSHA_CHECK_CONTROL"));
        }

        [Fact]
        public void TheFileTellsItsVersion()
        {
            // The installation reads the version of the installed Tysha from here (DM-APP-006).
            var properties = System.Diagnostics.FileVersionInfo.GetVersionInfo(Program());
            Assert.Equal(TyshaVersion.Value, properties.ProductVersion);
            Assert.Equal(TyshaVersion.FileVersion, properties.FileVersion);
            Assert.Equal("Tysha", properties.FileDescription);
            Assert.Matches(@"^\d+\.\d+\.\d+$", TyshaVersion.Value);
        }

        /// <summary>
        /// The Start menu, Settings → Apps, Explorer and the taskbar take the cat from Tysha.exe itself.
        /// 1.0.0 had none, and all of them showed the empty icon of Windows.
        /// </summary>
        [Fact]
        public void TheFileHasTheIconInEverySize()
        {
            // RT_GROUP_ICON, and in it IDI_APPLICATION, the number the compiler gives it.
            var group = Resource(14, 32512);
            var sizes = Enumerable.Range(0, BitConverter.ToUInt16(group, 4)).Select(index => group[6 + 14 * index] == 0 ? 256 : group[6 + 14 * index]).ToArray();
            Assert.Equal(new[] { 16, 20, 24, 32, 40, 48, 64, 256 }, sizes);
        }

        private static byte[] Resource(int type, int name)
        {
            using var file = File.OpenRead(Program());
            using var pe = new PEReader(file);
            var root = pe.PEHeaders.PEHeader!.ResourceTableDirectory.RelativeVirtualAddress;
            var section = pe.GetSectionData(root).GetContent().ToArray();
            // Three levels: the type, the name and the language. Of the language the first one, -1.
            var place = 0;
            foreach (var wanted in new[] { type, name, -1 })
            {
                var count = BitConverter.ToUInt16(section, place + 12) + BitConverter.ToUInt16(section, place + 14);
                var entry = Enumerable.Range(0, count).Select(index => place + 16 + 8 * index)
                    .FirstOrDefault(at => wanted == -1 || BitConverter.ToInt32(section, at) == wanted);
                Assert.True(entry != 0, $"no resource {type}/{name}");
                place = BitConverter.ToInt32(section, entry + 4) & 0x7FFFFFFF;
            }
            return section.Skip(BitConverter.ToInt32(section, place) - root).Take(BitConverter.ToInt32(section, place + 4)).ToArray();
        }

        /// <summary>
        /// The window of the installation makes its thread wait for a person and takes the keyboard. The Tysha that turns off
        /// the headphones must do neither (DM-APP-006): only the copy that a person has opened shows it. Reads which types call
        /// which in the code of Tysha.exe; a lambda counts for the type it is written in.
        /// </summary>
        [Fact]
        public void TheWindowIsOnlyForACopyOpenedByHand()
        {
            var calls = Calls();
            // A window of WPF, or anything done with one.
            Assert.Equal(new[] { "SetupWindow" }, CallersOfType(calls, "System.Windows.Window"));
            Assert.Equal(new[] { "OpenedByHand" }, CallersOfType(calls, "SetupWindow"));
            // Buttons that the keyboard may come to are only in it, never in the menu.
            Assert.Equal(new[] { "SetupView" }, CallersOfType(calls, "SetupButton"));
            Assert.Equal(new[] { "SetupWindow" }, CallersOfType(calls, "SetupView"));
            Assert.Equal(new[] { "Launch" }, CallersOf(calls, "OpenedByHand.Handle"));
            Assert.Equal(new[] { "Launch" }, CallersOf(calls, "OpenedByHand.Remove"));
            // Nothing else reaches OpenedByHand at all.
            Assert.Equal(new[] { "Launch" }, CallersOfType(calls, "OpenedByHand"));
        }

        private static string[] CallersOf(List<(string Caller, string Callee)> calls, string callee) =>
            calls.Where(call => call.Callee == callee && call.Caller != callee.Split('.')[0]).Select(call => call.Caller).Distinct()
                .OrderBy(name => name, StringComparer.Ordinal).ToArray();

        /// <summary>The types that call any method of a type, without that type itself.</summary>
        private static string[] CallersOfType(List<(string Caller, string Callee)> calls, string type) =>
            calls.Where(call => call.Callee.StartsWith(type + ".", StringComparison.Ordinal) && call.Caller != type
                    // Not a type of a namespace with the same name; a constructor is called .ctor.
                    && !call.Callee.Substring(type.Length + 1).TrimStart('.').Contains('.'))
                .Select(call => call.Caller).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();

        /// <summary>Every call, newobj and ldftn in Tysha.exe, as (the outermost type of the caller, the type of the callee and
        /// the name of the method). A type of Tysha.exe is the outermost one without its namespace, any other is the full
        /// name.</summary>
        private static List<(string Caller, string Callee)> Calls()
        {
            var operandSizes = typeof(System.Reflection.Emit.OpCodes).GetFields()
                .Select(field => (System.Reflection.Emit.OpCode)field.GetValue(null)!)
                .ToDictionary(code => (ushort)code.Value, code => code.OperandType);
            var calls = new List<(string, string)>();
            using var file = File.OpenRead(Program());
            using var pe = new PEReader(file);
            var metadata = pe.GetMetadataReader();
            string Outermost(TypeDefinitionHandle handle)
            {
                var type = metadata.GetTypeDefinition(handle);
                while (type.IsNested) type = metadata.GetTypeDefinition(type.GetDeclaringType());
                return metadata.GetString(type.Name);
            }
            foreach (var typeHandle in metadata.TypeDefinitions)
            {
                var caller = Outermost(typeHandle);
                foreach (var methodHandle in metadata.GetTypeDefinition(typeHandle).GetMethods())
                {
                    var method = metadata.GetMethodDefinition(methodHandle);
                    if (method.RelativeVirtualAddress == 0) continue;
                    var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
                    for (var at = 0; at < il.Length;)
                    {
                        var value = il[at] == 0xFE ? (ushort)(0xFE00 | il[at + 1]) : il[at];
                        at += il[at] == 0xFE ? 2 : 1;
                        var operand = operandSizes[value];
                        if (operand == System.Reflection.Emit.OperandType.InlineMethod)
                        {
                            var handle = MetadataTokens.EntityHandle(BitConverter.ToInt32(il, at));
                            if (handle.Kind == HandleKind.MethodDefinition)
                            {
                                var callee = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
                                calls.Add((caller, $"{Outermost(callee.GetDeclaringType())}.{metadata.GetString(callee.Name)}"));
                            }
                            else if (handle.Kind == HandleKind.MemberReference)
                            {
                                var callee = metadata.GetMemberReference((MemberReferenceHandle)handle);
                                if (callee.Parent.Kind == HandleKind.TypeReference)
                                {
                                    var type = metadata.GetTypeReference((TypeReferenceHandle)callee.Parent);
                                    calls.Add((caller, $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}.{metadata.GetString(callee.Name)}"));
                                }
                            }
                        }
                        at += operand switch
                        {
                            System.Reflection.Emit.OperandType.InlineNone => 0,
                            System.Reflection.Emit.OperandType.ShortInlineBrTarget or System.Reflection.Emit.OperandType.ShortInlineI
                                or System.Reflection.Emit.OperandType.ShortInlineVar => 1,
                            System.Reflection.Emit.OperandType.InlineVar => 2,
                            System.Reflection.Emit.OperandType.InlineI8 or System.Reflection.Emit.OperandType.InlineR => 8,
                            System.Reflection.Emit.OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                            _ => 4,
                        };
                    }
                }
            }
            Assert.NotEmpty(calls);
            return calls;
        }

        /// <summary>The literal strings of Tysha.exe.</summary>
        private static List<string> Strings()
        {
            var strings = new List<string>();
            using var file = File.OpenRead(Program());
            using var pe = new PEReader(file);
            var metadata = pe.GetMetadataReader();
            for (var handle = MetadataTokens.UserStringHandle(1); !handle.IsNil; handle = metadata.GetNextHandle(handle))
                strings.Add(metadata.GetUserString(handle));
            Assert.NotEmpty(strings);
            return strings;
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
