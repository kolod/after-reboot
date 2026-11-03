using System.Text;
using System.Xml.Linq;
using AfterReboot.Core.Analysis;
using AfterReboot.Core.Dumps;
using AfterReboot.Core.Events;
using AfterReboot.Core.Startup;

namespace AfterReboot.Core.Tests;

public sealed class ParsingTests
{
    private const string KernelPower41Xml = """
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System>
            <Provider Name="Microsoft-Windows-Kernel-Power" Guid="{331c3b3a-2005-44c2-ac5e-77220c37d6b4}" />
            <EventID>41</EventID><Version>11</Version><Level>1</Level>
            <TimeCreated SystemTime="2026-11-01T20:11:51.2734567Z" />
            <Channel>System</Channel><Computer>ALEXMAIN</Computer>
          </System>
          <EventData>
            <Data Name="BugcheckCode">80</Data>
            <Data Name="BugcheckParameter1">0xffffd916b92e302d</Data>
            <Data Name="PowerButtonTimestamp">0</Data>
            <Data Name="LongPowerButtonPressDetected">false</Data>
          </EventData>
        </Event>
        """;

    private const string UnexpectedXml = """
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System>
            <Provider Name="EventLog" /><EventID Qualifiers="32768">6008</EventID><Level>2</Level>
            <TimeCreated SystemTime="2026-11-03T04:26:37.0000000Z" /><Channel>System</Channel>
          </System>
          <EventData><Data>6:20:25</Data><Data>‎03.‎11.‎2026</Data><Data></Data><Data>55214</Data>
          <Binary>EA070B0002000300060014001900B800EA070B0002000300040014001900B800600900003C000000010000006009000001000000B00400000000000000000000</Binary></EventData>
        </Event>
        """;

    private const string ServicingXml = """
        <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <System><Provider Name="Microsoft-Windows-Servicing" /><EventID>2</EventID><Level>0</Level>
            <TimeCreated SystemTime="2026-11-01T19:55:45.1Z" /><Channel>Setup</Channel></System>
          <UserData>
            <CbsPackageChangeState xmlns="http://manifests.microsoft.com/win/2004/08/windows/setup_provider">
              <PackageIdentifier>KB777778</PackageIdentifier><ErrorCode>0x0</ErrorCode>
            </CbsPackageChangeState>
          </UserData>
        </Event>
        """;

    [Fact]
    public void Parses_named_event_data()
    {
        var e = EventXmlParser.Parse(KernelPower41Xml);

        Assert.True(e.Is(Providers.KernelPower, 41));
        Assert.Equal("System", e.LogName);
        Assert.Equal(1, e.Level);
        Assert.Equal(DateTimeKind.Utc, e.TimeUtc.Kind);
        Assert.Equal(new DateTime(2026, 11, 1, 20, 11, 51, DateTimeKind.Utc), e.TimeUtc.AddTicks(-(e.TimeUtc.Ticks % TimeSpan.TicksPerSecond)));
        Assert.Equal("80", e.Get("bugcheckcode"));
        Assert.Equal("0xffffd916b92e302d", e.Get("BugcheckParameter1"));
    }

    [Fact]
    public void Parses_unnamed_data_and_binary()
    {
        var e = EventXmlParser.Parse(UnexpectedXml);

        Assert.Equal("6:20:25", e.At(0));
        Assert.NotNull(e.BinaryHex);
        Assert.Equal(new DateTime(2026, 11, 3, 4, 20, 25, 184, DateTimeKind.Utc), RebootAnalyzer.ParseUnexpectedShutdownTime(e));
    }

    [Fact]
    public void Parses_user_data()
    {
        var e = EventXmlParser.Parse(ServicingXml);

        Assert.Equal("KB777778", e.Get("PackageIdentifier"));
        Assert.Equal("Setup", e.LogName);
    }

    [Theory]
    [InlineData("0x80020003", true, true)]   // Operating System: Upgrade (Planned)
    [InlineData("0x80020010", true, true)]   // Operating System: Service pack (Planned)
    [InlineData("0x80020011", true, true)]   // Hotfix
    [InlineData("0x20004", false, false)]    // Operating System: Reconfiguration (Unplanned)
    [InlineData("0x500ff", false, false)]    // No title for the reason
    [InlineData("0x80000000", false, true)]
    [InlineData("", false, false)]
    [InlineData("garbage", false, false)]
    public void Shutdown_reason_codes(string text, bool isUpdate, bool isPlanned)
    {
        var code = ShutdownReasonCode.Parse(text);

        Assert.Equal(isUpdate, code.IsUpdate);
        Assert.Equal(isPlanned, code.IsPlanned);
    }

    [Fact]
    public void Initiation_strips_the_computer_name_from_the_process()
    {
        var e = EventFactory.Initiation(EventFactory.Day, @"C:\WINDOWS\system32\winlogon.exe", "0x500ff");

        Assert.Equal("winlogon.exe", RebootAnalyzer.ParseInitiation(e).ProcessFileName);
    }

    [Fact]
    public void Dump_header_yields_stop_code_and_parameters()
    {
        var header = new byte[0x60];
        Encoding.ASCII.GetBytes("PAGEDU64").CopyTo(header, 0);
        BitConverter.GetBytes(0x133u).CopyTo(header, 0x38);
        BitConverter.GetBytes(1UL).CopyTo(header, 0x40);
        BitConverter.GetBytes(0x1E00UL).CopyTo(header, 0x48);

        var parsed = DumpScanner.ParseHeader(header);

        Assert.NotNull(parsed);
        Assert.Equal(0x133u, parsed.Value.Code);
        Assert.Equal([1UL, 0x1E00UL, 0UL, 0UL], parsed.Value.Parameters);
        Assert.Null(DumpScanner.ParseHeader(new byte[0x60]));
        Assert.Null(DumpScanner.ParseHeader(header.AsSpan(0, 0x20)));
    }

    [Fact]
    public void Debugger_output_is_parsed()
    {
        var analysis = DumpDebugger.Parse("""
            BUGCHECK_CODE:  50
            PROCESS_NAME:  System
            SYMBOL_NAME:  nvlddmkm+1a2b3c
            MODULE_NAME: nvlddmkm
            IMAGE_NAME:  nvlddmkm.sys
            FAILURE_BUCKET_ID:  AV_R_(null)_nvlddmkm!unknown_function
            """, exitedCleanly: true);

        Assert.True(analysis.Succeeded);
        Assert.Equal("nvlddmkm", analysis.ModuleName);
        Assert.Equal("nvlddmkm.sys", analysis.ImageName);
        Assert.Equal("System", analysis.ProcessName);
        Assert.Equal("AV_R_(null)_nvlddmkm!unknown_function", analysis.FailureBucket);
    }

    [Fact]
    public void Task_xml_is_valid_and_escapes_the_path()
    {
        var xml = AutostartManager.BuildTaskXml(@"C:\Program Files\A&B\AfterReboot.exe", "S-1-5-21-1-2-3-1001");
        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        Assert.Equal(@"C:\Program Files\A&B\AfterReboot.exe", doc.Descendants(ns + "Command").Single().Value);
        Assert.Equal(AutostartManager.StartupArgument, doc.Descendants(ns + "Arguments").Single().Value);
        Assert.Equal("HighestAvailable", doc.Descendants(ns + "RunLevel").Single().Value);
        Assert.Equal("S-1-5-21-1-2-3-1001", doc.Descendants(ns + "LogonTrigger").Single().Element(ns + "UserId")!.Value);
    }
}
