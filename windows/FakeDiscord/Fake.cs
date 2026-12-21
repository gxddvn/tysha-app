using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FakeDiscordCheck
{
    /// <summary>What the page of the fake Discord says of itself.</summary>
    internal sealed class PageState
    {
        public bool Deafened { get; set; }
        public bool Muted { get; set; }
        public bool Voice { get; set; }
        public bool Red { get; set; }
        public int Presses { get; set; }
        public int MicrophonePresses { get; set; }

        public override string ToString() =>
            $"headphones {(Deafened ? "off" : "on")}, microphone {(Muted ? "muted by hand" : "on")}, "
            + $"{(Voice ? "in voice" : "not in voice")}{(Red ? "" : ", no red look")}, presses {Presses}";
    }

    /// <summary>The fake Discord: Electron renamed to Discord.exe with app/ in its resources, driven through its pipe.</summary>
    internal sealed class Fake : IDisposable
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private readonly string program;
        private readonly string logPath;
        private Process? process;
        private NamedPipeClientStream? pipe;
        private StreamReader? reader;
        private StreamWriter? writer;

        public Fake(string program, string logPath)
        {
            this.program = program;
            this.logPath = logPath;
        }

        public IntPtr Window { get; private set; }
        public int ProcessId => process?.Id ?? 0;
        public bool IsRunning => process != null && !process.HasExited;

        public void Start(bool hidden)
        {
            var arguments = $"\"--log={logPath}\"" + (hidden ? " --start-hidden" : "");
            var start = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            process = Process.Start(start)!;
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var clock = Stopwatch.StartNew();
            while (true)
            {
                try
                {
                    Connect();
                    var state = Command("state");
                    if (state.ContainsKey("page"))
                    {
                        Window = new IntPtr(long.Parse((string)state["handle"]));
                        return;
                    }
                    if (clock.Elapsed > TimeSpan.FromSeconds(60)) throw new TimeoutException("the page of the fake Discord did not load");
                }
                catch (Exception) when (clock.Elapsed < TimeSpan.FromSeconds(60))
                {
                    Disconnect();
                }
                Thread.Sleep(250);
            }
        }

        public Dictionary<string, object> Command(string line)
        {
            if (writer == null || reader == null) throw new InvalidOperationException("the fake Discord is not connected");
            writer.WriteLine(line);
            writer.Flush();
            var answer = reader.ReadLineAsync();
            if (!answer.Wait(TimeSpan.FromSeconds(15)) || answer.Result == null)
                throw new TimeoutException($"the fake Discord did not answer \"{line}\"");
            var reply = Json.Deserialize<Dictionary<string, object>>(answer.Result);
            if (reply.TryGetValue("error", out var error)) throw new InvalidOperationException($"\"{line}\": {error}");
            return reply;
        }

        public PageState Page()
        {
            var page = (Dictionary<string, object>)Command("state")["page"];
            return new PageState
            {
                Deafened = (bool)page["deafened"],
                Muted = (bool)page["muted"],
                Voice = (bool)page["voice"],
                Red = (bool)page["red"],
                Presses = Convert.ToInt32(page["presses"]),
                MicrophonePresses = Convert.ToInt32(page["microphonePresses"]),
            };
        }

        public long LogLength => File.Exists(logPath) ? new FileInfo(logPath).Length : 0;

        public List<string> LogSince(long offset)
        {
            if (!File.Exists(logPath)) return new List<string>();
            using (var file = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                file.Seek(Math.Min(offset, file.Length), SeekOrigin.Begin);
                using (var text = new StreamReader(file, Encoding.UTF8))
                    return text.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r')).ToList();
            }
        }

        /// <summary>All of it, like a crash: Electron has several processes.</summary>
        public void Kill()
        {
            Disconnect();
            if (process == null) return;
            if (!process.HasExited)
            {
                using (var kill = Process.Start(new ProcessStartInfo("taskkill.exe", $"/F /T /PID {process.Id}")
                       {
                           UseShellExecute = false,
                           CreateNoWindow = true,
                           RedirectStandardOutput = true,
                       })!)
                {
                    kill.StandardOutput.ReadToEnd();
                    kill.WaitForExit(15000);
                }
                process.WaitForExit(15000);
            }
            process.Dispose();
            process = null;
            Window = IntPtr.Zero;
            WaitUntilGone();
        }

        public void Dispose() => Kill();

        private static void WaitUntilGone()
        {
            var clock = Stopwatch.StartNew();
            while (Process.GetProcessesByName("Discord").Length > 0 && clock.Elapsed < TimeSpan.FromSeconds(15)) Thread.Sleep(100);
        }

        private void Connect()
        {
            Disconnect();
            pipe = new NamedPipeClientStream(".", "tysha-fake-discord", PipeDirection.InOut);
            pipe.Connect(1000);
            reader = new StreamReader(pipe, new UTF8Encoding(false));
            writer = new StreamWriter(pipe, new UTF8Encoding(false)) { NewLine = "\n" };
        }

        private void Disconnect()
        {
            try
            {
                pipe?.Dispose();
            }
            catch (Exception)
            {
                // Already broken.
            }
            pipe = null;
            reader = null;
            writer = null;
        }
    }
}
