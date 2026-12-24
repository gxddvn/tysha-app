using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Measure
{
    /// <summary>What a process has cost so far.</summary>
    internal readonly struct Cost
    {
        public Cost(ulong cycles, long workingSet, long privateWorkingSet, long privateBytes)
        {
            Cycles = cycles;
            WorkingSet = workingSet;
            PrivateWorkingSet = privateWorkingSet;
            PrivateBytes = privateBytes;
        }

        /// <summary>Of the processor, by all threads since the start. Exact, unlike the processor time of Windows, which
        /// counts in steps of 15.6 ms.</summary>
        public ulong Cycles { get; }

        /// <summary>In memory now, together with what other programs share, such as the libraries of Windows.</summary>
        public long WorkingSet { get; }

        /// <summary>The part of it that is this program's alone: the column Memory of the Task Manager.</summary>
        public long PrivateWorkingSet { get; }

        /// <summary>What Windows has promised to the program alone, in memory or in the page file.</summary>
        public long PrivateBytes { get; }
    }

    internal static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);

        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);

        /// <summary>Lets a wait of 1 ms last 1 ms and not 15.6.</summary>
        [DllImport("winmm.dll")]
        public static extern uint timeBeginPeriod(uint milliseconds);

        /// <summary>PROCESS_MEMORY_COUNTERS_EX2: Windows 11 22H2 and Windows Server 2025 have it.</summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryCounters
        {
            public uint Size;
            public uint PageFaults;
            public UIntPtr PeakWorkingSet;
            public UIntPtr WorkingSet;
            public UIntPtr PeakPagedPool;
            public UIntPtr PagedPool;
            public UIntPtr PeakNonPagedPool;
            public UIntPtr NonPagedPool;
            public UIntPtr PageFile;
            public UIntPtr PeakPageFile;
            public UIntPtr PrivateBytes;
            public UIntPtr PrivateWorkingSet;
            public ulong SharedCommit;
        }

        public static ulong Cycles(IntPtr process) =>
            QueryProcessCycleTime(process, out var cycles) ? cycles : throw new Win32Exception();

        public static Cost CostOf(IntPtr process)
        {
            var counters = new MemoryCounters { Size = (uint)Marshal.SizeOf(typeof(MemoryCounters)) };
            if (!GetProcessMemoryInfo(process, ref counters, counters.Size)) throw new Win32Exception();
            return new Cost(Cycles(process), (long)counters.WorkingSet, (long)counters.PrivateWorkingSet, (long)counters.PrivateBytes);
        }
    }
}
