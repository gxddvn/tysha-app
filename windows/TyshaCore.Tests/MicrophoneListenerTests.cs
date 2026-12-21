using System.Collections.Generic;
using TyshaCore;
using Xunit;

namespace TyshaCore.Tests
{
    /// <summary>
    /// The listener with a source that plays Windows. On the Mac the listener lives next to Core Audio and was checked live
    /// in DM-CORE-001, so there are no twins: see windows/tests-on-one-system.md.
    /// </summary>
    public class MicrophoneListenerTests
    {
        private sealed class PlayedSource : IMicrophoneSource
        {
            public readonly Queue<object> Readings = new Queue<object>();

            public MicrophoneReading Read()
            {
                var next = Readings.Dequeue();
                if (next is string failure) throw new MicrophoneUnreadableException(failure);
                if (next is MicrophoneReading reading) return reading;
                return new MicrophoneReading((IReadOnlyList<bool?>)next);
            }
        }

        private readonly PlayedSource source = new PlayedSource();
        private readonly List<string> heard = new List<string>();
        private readonly MicrophoneListener listener;

        public MicrophoneListenerTests()
        {
            listener = new MicrophoneListener(
                source,
                onChange: (change, why) => heard.Add($"{change} ({why})"),
                onVisible: visible => heard.Add(visible ? "visible" : "not visible"),
                onProblem: problem => heard.Add($"problem: {problem}"));
        }

        private void Look(LookSource why, object reading)
        {
            source.Readings.Enqueue(reading);
            listener.Look(why);
        }

        [Fact]
        public void TellsWhatMadeItLook()
        {
            Look(LookSource.Launch, new bool?[] { true });
            Look(LookSource.Event, new bool?[] { false });
            Look(LookSource.Poll, new bool?[] { true });
            Assert.Equal(new[] { "Started (Launch)", "Stopped (Event)", "Started (Poll)" }, heard);
        }

        [Fact]
        public void SaysNothingWhileNothingChanges()
        {
            Look(LookSource.Launch, new bool?[0]);
            Look(LookSource.Poll, new bool?[] { false });
            Look(LookSource.Event, new bool?[] { false, false });
            Assert.Empty(heard);
            Assert.False(listener.IsListening);
        }

        [Fact]
        public void AFailureKeepsTheDictationAndIsWrittenOnce()
        {
            Look(LookSource.Launch, new bool?[] { true });
            Look(LookSource.Poll, "cannot list capture devices, HRESULT 0x80070005");
            Look(LookSource.Poll, "cannot list capture devices, HRESULT 0x80070005");
            Look(LookSource.Poll, "cannot list capture devices, HRESULT 0x80070005");
            Assert.True(listener.IsListening);
            Assert.Equal(new[]
            {
                "Started (Launch)",
                "problem: cannot list capture devices, HRESULT 0x80070005",
                "not visible",
                "not visible",
            }, heard);
        }

        [Fact]
        public void OneFailureIsOnlyAMoment()
        {
            Look(LookSource.Launch, new bool?[] { false });
            Look(LookSource.Poll, "cannot list capture devices, HRESULT 0x8007001F");
            Look(LookSource.Poll, new bool?[] { false });
            Assert.Equal(new[] { "problem: cannot list capture devices, HRESULT 0x8007001F", "visible" }, heard);
        }

        [Fact]
        public void ANewReasonIsWrittenToo()
        {
            Look(LookSource.Launch, "first");
            Look(LookSource.Poll, "second");
            Look(LookSource.Poll, "second");
            Assert.Equal(new[] { "problem: first", "not visible", "problem: second", "not visible" }, heard);
        }

        [Fact]
        public void TheEndOfADictationDuringAFailureComesWithTheFirstGoodLook()
        {
            Look(LookSource.Launch, new bool?[] { true });
            Look(LookSource.Poll, "gone for a moment");
            Look(LookSource.Event, new bool?[] { false });
            Assert.Equal(new[] { "Started (Launch)", "problem: gone for a moment", "visible", "Stopped (Event)" }, heard);
        }

        [Fact]
        public void APartlyFailedLookStillSeesADictationButCannotEndIt()
        {
            const string problem = "cannot list the sessions of Headset, HRESULT 0x88890004";
            Look(LookSource.Launch, new bool?[] { false });
            Look(LookSource.Event, new MicrophoneReading(new bool?[] { true, null }, problem));
            Look(LookSource.Event, new MicrophoneReading(new bool?[] { false, null }, problem));
            Assert.True(listener.IsListening);
            Look(LookSource.Poll, new bool?[] { false });
            Assert.Equal(new[] { "problem: " + problem, "Started (Event)", "not visible", "visible", "Stopped (Poll)" }, heard);
        }

        [Fact]
        public void SeesADictationAfterClaudeRestartsWithNewProcesses()
        {
            CaptureSession Claude(uint process, SessionState state) => new CaptureSession(process, true, state);
            IReadOnlyList<bool?> Sessions(params CaptureSession[] sessions) => MicrophoneUse.PerClaudeProcess(sessions);

            Look(LookSource.Launch, Sessions(Claude(100, SessionState.Active)));
            // Claude quits in the middle: its process and its session are gone.
            Look(LookSource.Event, Sessions());
            // The new Claude has new processes; the Audio Service starts with the next dictation.
            Look(LookSource.Event, Sessions(Claude(200, SessionState.Inactive)));
            Look(LookSource.Event, Sessions(Claude(200, SessionState.Inactive), Claude(201, SessionState.Active)));
            Look(LookSource.Event, Sessions(Claude(200, SessionState.Inactive), Claude(201, SessionState.Inactive)));
            Assert.Equal(new[] { "Started (Launch)", "Stopped (Event)", "Started (Event)", "Stopped (Event)" }, heard);
        }
    }
}
