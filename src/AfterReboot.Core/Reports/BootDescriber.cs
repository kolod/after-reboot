using AfterReboot.Core.Analysis;
using AfterReboot.Core.Events;
using AfterReboot.Core.Localization;

namespace AfterReboot.Core.Reports;

/// <summary>Turns a <see cref="BootRecord"/> into localized, human-readable explanations and advice.</summary>
public static class BootDescriber
{
    public static string Title(RebootKind kind) => T.Get("Kind_" + kind);

    public static string BootTypeText(BootType type) => T.Get("BootType_" + type);

    public static string CategoryText(BugCheckCategory category) => T.Get("Cat_" + category);

    public static string BugCheckTitle(BugCheckInfo bugCheck) =>
        bugCheck.Descriptor.Name.Length > 0 ? $"{bugCheck.CodeText} {bugCheck.Descriptor.Name}" : bugCheck.CodeText;

    public static string CoreName(CoreLocation location) => location switch
    {
        { Core: { } core } => T.F("Core_" + core.Type, core.Index),
        { LogicalProcessor: { } number } => T.F("Core_Processor", number),
        _ => T.F("Core_Apic", location.ApicId),
    };

    /// <summary>Core name with its logical processors, as numbered in Task Manager.</summary>
    public static string CoreText(CoreLocation location) => location.Core is { } core
        ? T.F("Core_WithProcessors", CoreName(location), string.Join(", ", core.LogicalProcessors))
        : CoreName(location);

    public static string CoreEvidenceText(CoreEvidence evidence) => evidence.Kind == CoreEvidenceKind.Whea
        ? T.F("Core_ErrorCount", CoreText(evidence.Location), evidence.Count)
        : CoreText(evidence.Location);

    /// <summary>Points at the core that stands out in the whole period.</summary>
    public static string? SuspectCoreNote(CoreStatistics cores) => cores.Suspect is { } suspect
        ? T.F(suspect.HardwareErrors > 0 ? "Core_SuspectErrors" : "Core_SuspectCrashes",
            CoreName(suspect.Location), suspect.HardwareErrors, suspect.Crashes)
        : null;

    public static string Summary(BootRecord record)
    {
        var initiator = record.Initiation?.ProcessFileName ?? T.Get("Unknown_Process");
        var user = record.Initiation?.User ?? T.Get("Unknown_User");
        var text = record.Kind switch
        {
            RebootKind.WindowsUpdate => T.F("Sum_WindowsUpdate", initiator),
            RebootKind.UserRestart => record.Initiation is null ? T.Get("Sum_UserRestartUnknown") : T.F("Sum_UserRestart", initiator, user),
            RebootKind.ShutdownAndPowerOn => record.Initiation is null ? T.Get("Sum_PowerOnUnknown") : T.F("Sum_PowerOn", initiator, user),
            RebootKind.ResumeFromHibernation => T.Get("Sum_Hibernate"),
            RebootKind.BlueScreen => T.F("Sum_BlueScreen", record.BugCheck is { } b ? BugCheckTitle(b) : "?"),
            RebootKind.CriticalProcessFailure => T.F("Sum_CriticalProcess", record.Initiation?.Comment ?? ""),
            RebootKind.PowerButtonForced => T.Get("Sum_PowerButton"),
            RebootKind.UnexpectedShutdown => T.Get("Sum_Unexpected"),
            _ => T.Get("Sum_Unknown"),
        };

        if (record.BootType == BootType.FastStartup && record.Kind == RebootKind.ShutdownAndPowerOn)
        {
            text += " " + T.Get("Sum_FastStartup");
        }

        if (record.Unclean is { SleepInProgress: not 0 })
        {
            text += " " + T.Get("Sum_DuringSleep");
        }

        if (record.HungDuringShutdown && record.Initiation is { } request)
        {
            text += " " + T.F(record.UpdateInitiated ? "Sum_HungDuringUpdate" : "Sum_HungDuringShutdown", request.ProcessFileName);
        }

        return text;
    }

    public static IReadOnlyList<string> Advice(BootRecord record)
    {
        var advice = new List<string>();
        switch (record.Kind)
        {
            case RebootKind.BlueScreen when record.BugCheck is { } bugCheck:
                advice.Add(T.Get("Adv_Cat_" + bugCheck.Descriptor.Category));
                advice.Add(T.Get("Adv_Bsod_Analyze"));
                break;
            case RebootKind.UnexpectedShutdown:
                advice.Add(T.Get("Adv_Unexpected_Power"));
                advice.Add(T.Get("Adv_Unexpected_Heat"));
                advice.Add(T.Get("Adv_Unexpected_Overclock"));
                advice.Add(T.Get("Adv_Unexpected_Dump"));
                break;
            case RebootKind.PowerButtonForced:
                advice.Add(T.Get("Adv_Hang"));
                advice.Add(T.Get("Adv_Unexpected_Dump"));
                break;
            case RebootKind.CriticalProcessFailure:
                advice.Add(T.Get("Adv_Sfc"));
                advice.Add(T.Get("Adv_Malware"));
                break;
            case RebootKind.WindowsUpdate:
                advice.Add(T.Get("Adv_ActiveHours"));
                break;
        }

        if (record.Unclean is { SleepInProgress: not 0 })
        {
            advice.Add(T.Get("Adv_Sleep"));
        }

        if (record.HungDuringShutdown)
        {
            advice.Add(T.Get("Adv_HungShutdown"));
        }

        if (record.IsCrash)
        {
            if (record.Signals.Any(e => e.IsFrom(Providers.Whea)) || record.Unclean is { WheaBootErrorCount: > 0 })
            {
                advice.Add(T.Get("Adv_Whea"));
            }

            if (record.Signals.Any(e => e.Is(Providers.Display, 4101)))
            {
                advice.Add(T.Get("Adv_Gpu"));
            }

            if (record.Signals.Any(e => e.IsFrom(Providers.Disk) || e.IsFrom(Providers.Ntfs)))
            {
                advice.Add(T.Get("Adv_Disk"));
            }

            if (record.Signals.Any(e => e.IsFrom(Providers.VolMgr)) && record.BugCheck?.DumpPath is null)
            {
                advice.Add(T.Get("Adv_DumpFailed"));
            }
        }

        return advice;
    }

    /// <summary>A short note when the same stop code keeps coming back.</summary>
    public static string? RepeatNote(BootRecord record, IReadOnlyList<BootRecord> history)
    {
        if (record.BugCheck is not { } bugCheck)
        {
            return null;
        }

        var count = history.Count(r => r.BugCheck?.Code == bugCheck.Code);
        return count > 1 ? T.F("Note_RepeatedBugCheck", bugCheck.CodeText, count) : null;
    }
}
