using System.Linq;
using System.Reflection;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// The logic must not touch Windows, so that it can be tested anywhere. On the Mac the same rule lives
    /// only in CLAUDE.md, so these tests have no twins there: see windows/tests-on-one-system.md.
    /// </summary>
    public class LogicBoundaryTests
    {
        private static readonly Assembly Logic = typeof(LaunchCommand).Assembly;

        [Fact]
        public void TheLogicUsesNothingButNetStandard()
        {
            var references = Logic.GetReferencedAssemblies().Select(name => name.Name).ToArray();
            Assert.Equal(new[] { "netstandard" }, references);
        }

        [Fact]
        public void TheLogicDeclaresNoWindowsFunction()
        {
            const BindingFlags everything =
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            var declared = Logic.GetTypes()
                .SelectMany(type => type.GetMethods(everything))
                .Where(method => method.Attributes.HasFlag(MethodAttributes.PinvokeImpl))
                .Select(method => $"{method.DeclaringType}.{method.Name}");
            Assert.Empty(declared);
        }
    }
}
