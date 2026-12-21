using System;
using System.IO;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>The real file, in a temporary folder. A twin of Tests/TyshaCoreTests/TurnedOffMarkTests.swift.</summary>
    public class TurnedOffMarkTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "tysha-tests-" + Guid.NewGuid());

        public TurnedOffMarkTests()
        {
            Directory.CreateDirectory(folder);
        }

        public void Dispose()
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        private TurnedOffMark Mark => new TurnedOffMark(folder);

        [Fact]
        public void IsThereOnlyBetweenSaveAndRemove()
        {
            Assert.Null(Mark.AgeSeconds());
            Mark.Save();
            Assert.NotNull(Mark.AgeSeconds());
            Mark.Remove();
            Assert.Null(Mark.AgeSeconds());
            Assert.Empty(Directory.GetFileSystemEntries(folder));
        }

        [Fact]
        public void RemovingWhatIsNotThereIsFine()
        {
            Mark.Remove();
        }

        [Fact]
        public void TellsItsAgeAndGetsYoungAgain()
        {
            Mark.Save();
            File.SetLastWriteTimeUtc(Mark.File, DateTime.UtcNow.AddSeconds(-3600));
            var old = Mark.AgeSeconds();
            Assert.NotNull(old);
            Assert.InRange(old.Value, 3540, 3660);
            Mark.Save();
            var young = Mark.AgeSeconds();
            Assert.NotNull(young);
            Assert.InRange(young.Value, -60, 60);
        }

        [Fact]
        public void SaysWhenItCannotBeSaved()
        {
            Directory.Delete(folder, true);
            Assert.ThrowsAny<Exception>(() => Mark.Save());
        }
    }
}
