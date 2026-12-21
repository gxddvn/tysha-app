using System;
using System.IO;
using System.Linq;
using System.Text;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// Real files in a temporary folder. Twins of four tests of Tests/TyshaCoreTests/LogLimitTests.swift, for LogFile, which
    /// writes the log itself where the Mac lets launchd do it. Every line ends with "\r\n", so the sizes are those of
    /// the lines and two bytes more each. The tests about descriptors and pipes stay on the Mac, see
    /// windows/tests-on-one-system.md.
    /// </summary>
    public class LogLimitTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "tysha-tests-" + Guid.NewGuid());

        public LogLimitTests()
        {
            Directory.CreateDirectory(folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private string Log => Path.Combine(folder, "Tysha.log");

        private string Text(string name) => File.ReadAllText(Path.Combine(folder, name), Encoding.UTF8);

        private string[] Files => Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray()!;

        [Fact]
        public void AFileWithinTheLimitStays()
        {
            // "12345" and its line end are 7 bytes, exactly the limit.
            var log = new LogFile(Log, 7);
            log.Write("12345");
            log.Write("6");
            Assert.Equal("12345\r\n6\r\n", Text("Tysha.log"));
            Assert.Equal(new[] { "Tysha.log" }, Files);
        }

        [Fact]
        public void ALargerFileBecomesTheOldOne()
        {
            var log = new LogFile(Log, 4);
            log.Write("first");
            log.Write("second");
            Assert.Equal("first\r\n", Text("Tysha.old.log"));
            Assert.Equal("second\r\n", Text("Tysha.log"));
            // Somebody empties the log while Tysha is running.
            File.WriteAllText(Log, "");
            log.Write("third");
            Assert.Equal("third\r\n", Text("Tysha.log"));
        }

        [Fact]
        public void ThereAreNeverMoreThanTwoFiles()
        {
            var log = new LogFile(Log, 100);
            for (var number = 1000; number < 2000; number++) log.Write(number.ToString());
            Assert.Equal(new[] { "Tysha.log", "Tysha.old.log" }, Files);
            // Nothing is lost or written twice between the two.
            var lines = (Text("Tysha.old.log") + Text("Tysha.log"))
                .Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse)
                .ToArray();
            Assert.Equal(Enumerable.Range(2000 - lines.Length, lines.Length), lines);
            // A line is 6 bytes: the file is moved once it has 17 of them, which is 102 bytes, more than the limit.
            Assert.InRange(Text("Tysha.log").Length, 0, 102);
            Assert.Equal(102, Text("Tysha.old.log").Length);
        }

        [Fact]
        public void GoesOnInTheSameFileWhenItCannotStartANewOne()
        {
            // A folder that is not empty can neither be deleted nor be replaced by a file, on the Mac and on Windows.
            var old = Path.Combine(folder, "Tysha.old.log");
            Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "in-the-way"), "x");
            var log = new LogFile(Log, 4);
            log.Write("first");
            log.Write("second");
            Assert.Equal("first\r\nsecond\r\n", Text("Tysha.log"));
            Assert.Equal(new[] { "Tysha.log" }, Files);
            Assert.True(Directory.Exists(old));
        }
    }
}
