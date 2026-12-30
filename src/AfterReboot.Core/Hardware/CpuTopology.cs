using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace AfterReboot.Core.Hardware;

public enum CoreType
{
    /// <summary>All cores of this processor are alike.</summary>
    Uniform,
    Performance,
    Efficiency,
}

/// <summary>A physical core. <see cref="Index"/> counts from 0 in Windows' own order.</summary>
public sealed record CpuCore(int Index, CoreType Type, IReadOnlyList<int> LogicalProcessors, IReadOnlyList<uint> ApicIds);

/// <summary>Maps Windows logical processor numbers and APIC IDs to the physical cores of this computer.</summary>
public sealed class CpuTopology(IReadOnlyList<CpuCore> cores)
{
    private const int RelationProcessorCore = 0;

    public static CpuTopology Empty { get; } = new([]);

    public IReadOnlyList<CpuCore> Cores { get; } = cores;

    public CpuCore? FindByLogicalProcessor(int number) => Cores.FirstOrDefault(c => c.LogicalProcessors.Contains(number));

    public CpuCore? FindByApicId(uint apicId) => Cores.FirstOrDefault(c => c.ApicIds.Contains(apicId));

    /// <summary>Reads the topology of the running system; empty when Windows does not report it.</summary>
    public static CpuTopology Read()
    {
        var length = 0u;
        GetLogicalProcessorInformationEx(RelationProcessorCore, null, ref length);
        var buffer = new byte[length];
        if (length == 0 || !GetLogicalProcessorInformationEx(RelationProcessorCore, buffer, ref length))
        {
            return Empty;
        }

        CpuTopology? result = null;
        // APIC IDs are read by moving the thread to each processor in turn, so a pool thread must not be used.
        var thread = new Thread(() => result = Parse(buffer.AsSpan(0, (int)length), GroupBase, ReadApicId)) { IsBackground = true };

        // An inherited affinity mask (a process started without a faulty core, for example) would hide the APIC IDs of
        // the excluded processors, so it is widened for the moment of reading.
        var process = GetCurrentProcess();
        var widened = GetProcessAffinityMask(process, out var original, out var system)
            && original != 0 && original != system && SetProcessAffinityMask(process, system);
        try
        {
            thread.Start();
            thread.Join();
        }
        finally
        {
            if (widened)
            {
                SetProcessAffinityMask(process, original);
            }
        }

        return result ?? Empty;
    }

    /// <summary>
    /// Parses <c>SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX</c> records of the RelationProcessorCore kind: the efficiency
    /// class is at 9, the group count at 30 and the group affinities (mask, group; 16 bytes each) start at 32.
    /// </summary>
    internal static CpuTopology Parse(ReadOnlySpan<byte> data, Func<ushort, int> groupBase, Func<ushort, int, uint?> apicId)
    {
        var raw = new List<(byte Efficiency, List<int> Processors, List<uint> ApicIds)>();
        while (data.Length >= 48)
        {
            var size = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
            if (size < 48 || size > data.Length)
            {
                break;
            }

            var processors = new List<int>();
            var apicIds = new List<uint>();
            var groups = BinaryPrimitives.ReadUInt16LittleEndian(data[30..]);
            for (var g = 0; g < groups && 32 + (g + 1) * 16 <= size; g++)
            {
                var mask = BinaryPrimitives.ReadUInt64LittleEndian(data[(32 + g * 16)..]);
                var group = BinaryPrimitives.ReadUInt16LittleEndian(data[(40 + g * 16)..]);
                for (var bit = 0; bit < 64; bit++)
                {
                    if ((mask >> bit & 1) == 0)
                    {
                        continue;
                    }

                    processors.Add(groupBase(group) + bit);
                    if (apicId(group, bit) is { } id)
                    {
                        apicIds.Add(id);
                    }
                }
            }

            raw.Add((data[9], processors, apicIds));
            data = data[size..];
        }

        if (raw.Count == 0)
        {
            return Empty;
        }

        var highest = raw.Max(c => c.Efficiency);
        var hybrid = raw.Any(c => c.Efficiency != highest);
        return new CpuTopology([.. raw.Select((c, i) => new CpuCore(
            i,
            !hybrid ? CoreType.Uniform : c.Efficiency == highest ? CoreType.Performance : CoreType.Efficiency,
            c.Processors,
            c.ApicIds))]);
    }

    private static int GroupBase(ushort group)
    {
        var first = 0;
        for (ushort g = 0; g < group; g++)
        {
            first += (int)GetActiveProcessorCount(g);
        }

        return first;
    }

    private static uint? ReadApicId(ushort group, int bit)
    {
        if (!X86Base.IsSupported)
        {
            return null;
        }

        var affinity = new GroupAffinity { Mask = (nuint)(1UL << bit), Group = group };
        if (!SetThreadGroupAffinity(GetCurrentThread(), ref affinity, out _))
        {
            return null;
        }

        // Leaf 0xB gives the full x2APIC ID; leaf 1 only its low 8 bits.
        if (X86Base.CpuId(0, 0).Eax >= 0xB && X86Base.CpuId(0xB, 0) is { Ebx: not 0 } extended)
        {
            return (uint)extended.Edx;
        }

        return (uint)X86Base.CpuId(1, 0).Ebx >> 24;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GroupAffinity
    {
        public nuint Mask;
        public ushort Group;
        public ushort Reserved0;
        public ushort Reserved1;
        public ushort Reserved2;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, byte[]? buffer, ref uint length);

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessAffinityMask(nint process, out nuint processMask, out nuint systemMask);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessAffinityMask(nint process, nuint mask);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadGroupAffinity(nint thread, ref GroupAffinity affinity, out GroupAffinity previous);
}
