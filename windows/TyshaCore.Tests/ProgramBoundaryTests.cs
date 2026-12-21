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
            var windows = output.Parent.Parent!.Parent!.Parent!.FullName;
            var program = Path.Combine(windows, "Tysha", "bin", configuration, "net48", "Tysha.exe");
            Assert.True(File.Exists(program), $"no {program}");
            return program;
        }
    }
}
