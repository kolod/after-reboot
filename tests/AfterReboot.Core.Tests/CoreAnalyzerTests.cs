using System.Text;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Events;
using AfterReboot.Core.Hardware;
using static AfterReboot.Core.Tests.EventFactory;

namespace AfterReboot.Core.Tests;

public sealed class CoreAnalyzerTests
{
    private const string DumpPath = @"C:\WINDOWS\Minidump\110126-11796-01.dmp";
    private const string ParityError = "0x8000004000050005";

    private static readonly CpuCore P0 = new(0, CoreType.Performance, [0, 1], [0, 1]);
    private static readonly CpuCore P1 = new(1, CoreType.Performance, [2, 3], [8, 9]);
    private static readonly CpuCore E2 = new(2, CoreType.Efficiency, [4], [64]);
    private static readonly CpuTopology Topology = new([P0, P1, E2]);

    private static LogEvent Whea(DateTime time, int apicId, string status = ParityError, int id = 19) =>
        Ev(Providers.Whea, id, time, ("ApicId", apicId.ToString()), ("MciStat", status)) with { Level = 3 };

    private static BootRecord Crash(uint code, ulong p4 = 0, string? dump = DumpPath, int day = 0) => new()
    {
        BootTimeUtc = Day.AddDays(day),
        BootType = BootType.Cold,
        Kind = RebootKind.BlueScreen,
        BugCheck = new BugCheckInfo(code, [0, 0, 0, p4], dump, null),
    };

    private static DumpFileInfo Dump(uint code, int? processor, string path = DumpPath) =>
        new(path, DumpKind.Minidump, Day, 1, code, [], false, processor);

    [Fact]
    public void Dump_processor_is_mapped_to_its_physical_core()
    {
        var evidence = Assert.Single(CoreAnalyzer.Locate(Crash(0x3B), [Dump(0x3B, 3, DumpPath.ToUpperInvariant())], Topology));

        Assert.Equal(CoreEvidenceKind.DumpProcessor, evidence.Kind);
        Assert.Same(P1, evidence.Location.Core);
        Assert.Empty(CoreAnalyzer.Locate(Crash(0x3B), [Dump(0x50, 3)], Topology));
        Assert.Empty(CoreAnalyzer.Locate(Crash(0x3B), [Dump(0x3B, null)], Topology));
    }

    [Fact]
    public void Clock_watchdog_names_the_hung_processor_not_the_reporting_one()
    {
        var evidence = Assert.Single(CoreAnalyzer.Locate(Crash(0x101, p4: 4), [Dump(0x101, 0)], Topology));

        Assert.Equal(CoreEvidenceKind.HungProcessor, evidence.Kind);
        Assert.Same(E2, evidence.Location.Core);
        Assert.Empty(CoreAnalyzer.Locate(Crash(0x101), [Dump(0x101, 0)], Topology));
    }

    [Fact]
    public void Both_threads_of_a_core_are_counted_together()
    {
        var stats = CoreAnalyzer.Summarize([Crash(0x3B)], [Dump(0x3B, 0)], [Whea(Day, 8), Whea(Day, 9), Whea(Day.AddHours(1), 8)], Topology);

        Assert.Equal(2, stats.Cores.Count);
        Assert.Same(P1, stats.Cores[0].Location.Core);
        Assert.Equal(3, stats.Cores[0].HardwareErrors);
        Assert.Equal(Day.AddHours(1), stats.Cores[0].LastUtc);
        Assert.Equal(1, stats.LocatedCrashes);
        Assert.Same(stats.Cores[0], stats.Suspect);
    }

    [Fact]
    public void Suspect_needs_repeated_crashes_on_one_core()
    {
        BootRecord[] history = [Crash(0x3B, dump: "a", day: 1), Crash(0x3B, dump: "b", day: 2), Crash(0x3B, dump: "c", day: 3)];

        var same = CoreAnalyzer.Summarize(history, [Dump(0x3B, 2, "a"), Dump(0x3B, 3, "b"), Dump(0x3B, 2, "c")], [], Topology);
        var spread = CoreAnalyzer.Summarize(history, [Dump(0x3B, 0, "a"), Dump(0x3B, 3, "b"), Dump(0x3B, 4, "c")], [], Topology);

        Assert.Same(P1, same.Suspect?.Location.Core);
        Assert.Null(spread.Suspect);
    }

    [Fact]
    public void Unknown_apic_id_is_kept_as_is()
    {
        Assert.Equal(new CoreLocation(null, null, 200), CoreAnalyzer.LocateHardwareError(Whea(Day, 200), Topology));
        Assert.Null(CoreAnalyzer.LocateHardwareError(Ev(Providers.Whea, 17, Day), Topology));
    }

    [Theory]
    [InlineData(0x8000004000050005, false)] // internal parity error
    [InlineData(0xBE00000000800400, false)] // internal timer error
    [InlineData(0xBF80000000000124, false)] // cache hierarchy
    [InlineData(0x8C00004000010091, true)]  // memory controller, read, channel 1
    [InlineData(0xBEA0000000000E0B, true)]  // bus/interconnect
    [InlineData(0x8000000000001091, true)]  // memory controller with the filtering bit
    public void Shared_errors_are_not_attributed_to_a_core(ulong status, bool shared) =>
        Assert.Equal(shared, CoreAnalyzer.IsSharedError(status));

    [Fact]
    public void Fatal_error_logged_after_the_boot_belongs_to_the_crashed_session()
    {
        var fatal = Whea(Day.AddHours(5).AddMinutes(1), 8, id: Providers.WheaFatal) with { Level = 2 };
        var history = RebootAnalyzer.Analyze(
            [Boot(Day), Boot(Day.AddHours(5)), KernelPower41(Day.AddHours(5).AddSeconds(5)), fatal, OsShutdown(Day.AddHours(9)), Boot(Day.AddHours(9.01))]);

        Assert.Equal([fatal], history[1].Signals);
        Assert.Empty(history[0].Signals);
    }

    [Fact]
    public void Minidump_processor_is_read_from_the_prcb()
    {
        var dump = new byte[0x3000];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(dump, 0);
        BitConverter.GetBytes(0x8664u).CopyTo(dump, 0x30);
        BitConverter.GetBytes(32u).CopyTo(dump, 0x34);
        BitConverter.GetBytes(4u).CopyTo(dump, 0xF98);
        BitConverter.GetBytes(0x2800u).CopyTo(dump, 0x201C);
        dump[0x2804] = 14;
        BitConverter.GetBytes(14u).CopyTo(dump, 0x2824);

        Assert.Equal(14, DumpScanner.ReadProcessor(new MemoryStream(dump)));

        dump[0x2804] = 3;
        Assert.Null(DumpScanner.ReadProcessor(new MemoryStream(dump)));
        dump[0x2804] = 14;
        BitConverter.GetBytes(0xFFFFFFF0u).CopyTo(dump, 0x201C);
        Assert.Null(DumpScanner.ReadProcessor(new MemoryStream(dump)));
        Assert.Null(DumpScanner.ReadProcessor(new MemoryStream(dump, 0, 0x60)));
    }

    [Fact]
    public void Debugger_prompt_gives_the_processor()
    {
        Assert.Equal(14, DumpDebugger.Parse("14: kd> cdb: Reading initial command '!analyze -v; q'\nMODULE_NAME: nt\n", true).Processor);
        Assert.Null(DumpDebugger.Parse("MODULE_NAME: nt\n", true).Processor);
    }

    [Fact]
    public void Topology_records_are_parsed()
    {
        static byte[] Core(byte efficiency, ulong mask)
        {
            var record = new byte[48];
            BitConverter.GetBytes(48).CopyTo(record, 4);
            record[9] = efficiency;
            record[30] = 1;
            BitConverter.GetBytes(mask).CopyTo(record, 32);
            return record;
        }

        var hybrid = CpuTopology.Parse([.. Core(1, 0b11), .. Core(0, 0b100)], _ => 0, (_, bit) => (uint)bit * 2);

        Assert.Equal([CoreType.Performance, CoreType.Efficiency], hybrid.Cores.Select(c => c.Type));
        Assert.Equal([0, 1], hybrid.Cores[0].LogicalProcessors);
        Assert.Same(hybrid.Cores[1], hybrid.FindByApicId(4));
        Assert.Equal(CoreType.Uniform, CpuTopology.Parse(Core(0, 1), _ => 0, (_, _) => null).Cores[0].Type);
    }
}
