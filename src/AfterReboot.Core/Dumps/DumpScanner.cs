using System.Buffers.Binary;
using AfterReboot.Core.Analysis;

namespace AfterReboot.Core.Dumps;

public enum DumpKind
{
    Minidump,
    FullMemoryDump,
    LiveKernelReport,
}

public sealed record DumpFileInfo(
    string Path,
    DumpKind Kind,
    DateTime LastWriteUtc,
    long Size,
    uint? BugCheckCode,
    IReadOnlyList<ulong> Parameters,
    bool AccessDenied,
    int? Processor = null)
{
    public BugCheckDescriptor? Descriptor => BugCheckCode is { } code ? BugCheckCatalog.Describe(code) : null;
}

/// <summary>Finds kernel crash dumps and reads the stop code from their header.</summary>
public static class DumpScanner
{
    public static IReadOnlyList<DumpFileInfo> Scan()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var result = new List<DumpFileInfo>();
        AddFolder(result, Path.Combine(windows, "Minidump"), "*.dmp", DumpKind.Minidump, SearchOption.TopDirectoryOnly);
        AddFile(result, Path.Combine(windows, "MEMORY.DMP"), DumpKind.FullMemoryDump);
        AddFolder(result, Path.Combine(windows, "LiveKernelReports"), "*.dmp", DumpKind.LiveKernelReport, SearchOption.AllDirectories);
        return [.. result.OrderByDescending(d => d.LastWriteUtc)];
    }

    /// <summary>
    /// The folder exists but cannot be listed without administrator rights (the default for <c>Minidump</c>).
    /// </summary>
    public static bool MinidumpFolderDenied()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Minidump");
        try
        {
            _ = Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void AddFolder(List<DumpFileInfo> result, string folder, string pattern, DumpKind kind, SearchOption option)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(folder, pattern, new EnumerationOptions
            {
                RecurseSubdirectories = option == SearchOption.AllDirectories,
                IgnoreInaccessible = true,
            }))
            {
                AddFile(result, file, kind);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
        }
    }

    private static void AddFile(List<DumpFileInfo> result, string path, DumpKind kind)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return;
            }

            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var header = new byte[0x60];
                var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
                var parsed = ParseHeader(header.AsSpan(0, read));
                result.Add(new DumpFileInfo(path, kind, info.LastWriteTimeUtc, info.Length, parsed?.Code, parsed?.Parameters ?? [], false,
                    parsed is null ? null : ReadProcessor(stream)));
            }
            catch (UnauthorizedAccessException)
            {
                result.Add(new DumpFileInfo(path, kind, info.LastWriteTimeUtc, info.Length, null, [], true));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
        }
    }

    /// <summary>
    /// Reads a 64-bit kernel dump header (<c>DUMP_HEADER64</c>, signature "PAGEDU64"): the stop code is at 0x38 and its
    /// four parameters start at 0x40.
    /// </summary>
    internal static (uint Code, IReadOnlyList<ulong> Parameters)? ParseHeader(ReadOnlySpan<byte> header)
    {
        if (header.Length < 0x60 || !header[..8].SequenceEqual("PAGEDU64"u8))
        {
            return null;
        }

        var code = BinaryPrimitives.ReadUInt32LittleEndian(header[0x38..]);
        var parameters = new ulong[4];
        for (var i = 0; i < 4; i++)
        {
            parameters[i] = BinaryPrimitives.ReadUInt64LittleEndian(header[(0x40 + i * 8)..]);
        }

        return (code, parameters);
    }

    /// <summary>
    /// Reads the logical processor that raised the stop error from an x64 minidump. The triage block
    /// (<c>TRIAGE_DUMP64</c>) follows the 0x2000-byte header and holds the file offset of that processor's KPRCB at 0x1C;
    /// in the KPRCB, LegacyNumber is at 0x04 and Number at 0x24. Full memory dumps have no such block.
    /// </summary>
    internal static int? ReadProcessor(Stream stream)
    {
        const uint machineAmd64 = 0x8664;
        const uint dumpTypeTriage = 4;

        var header = new byte[0x2020];
        stream.Position = 0;
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
            || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x30)) != machineAmd64
            || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0xF98)) != dumpTypeTriage)
        {
            return null;
        }

        var processorCount = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x34));
        var prcbOffset = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x201C));
        var prcb = new byte[0x28];
        if (prcbOffset < header.Length || prcbOffset + prcb.Length > stream.Length)
        {
            return null;
        }

        stream.Position = prcbOffset;
        stream.ReadExactly(prcb);
        var number = BinaryPrimitives.ReadUInt32LittleEndian(prcb.AsSpan(0x24));

        // The two copies of the number must agree; otherwise this is not the expected structure.
        return number < processorCount && (number >= 64 || prcb[4] == number) ? (int)number : null;
    }
}
