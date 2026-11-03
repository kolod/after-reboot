using System.Globalization;

namespace AfterReboot.Core.Analysis;

/// <summary>Broad groups of stop codes; each has a localized explanation and advice.</summary>
public enum BugCheckCategory
{
    Unknown,
    Driver,
    Memory,
    Storage,
    Hardware,
    Video,
    Power,
    SystemProcess,
    Hypervisor,
    Manual,
}

public sealed record BugCheckDescriptor(uint Code, string Name, BugCheckCategory Category);

/// <summary>Names of the common Windows stop codes (bug checks).</summary>
public static class BugCheckCatalog
{
    private static readonly Dictionary<uint, BugCheckDescriptor> Known = new BugCheckDescriptor[]
    {
        new(0x00000004, "INVALID_DATA_ACCESS_TRAP", BugCheckCategory.Driver),
        new(0x0000000A, "IRQL_NOT_LESS_OR_EQUAL", BugCheckCategory.Driver),
        new(0x00000019, "BAD_POOL_HEADER", BugCheckCategory.Driver),
        new(0x0000001A, "MEMORY_MANAGEMENT", BugCheckCategory.Memory),
        new(0x0000001E, "KMODE_EXCEPTION_NOT_HANDLED", BugCheckCategory.Driver),
        new(0x00000024, "NTFS_FILE_SYSTEM", BugCheckCategory.Storage),
        new(0x0000003B, "SYSTEM_SERVICE_EXCEPTION", BugCheckCategory.Driver),
        new(0x0000003D, "INTERRUPT_EXCEPTION_NOT_HANDLED", BugCheckCategory.Driver),
        new(0x00000044, "MULTIPLE_IRP_COMPLETE_REQUESTS", BugCheckCategory.Driver),
        new(0x0000004E, "PFN_LIST_CORRUPT", BugCheckCategory.Memory),
        new(0x00000050, "PAGE_FAULT_IN_NONPAGED_AREA", BugCheckCategory.Memory),
        new(0x0000007A, "KERNEL_DATA_INPAGE_ERROR", BugCheckCategory.Storage),
        new(0x0000007B, "INACCESSIBLE_BOOT_DEVICE", BugCheckCategory.Storage),
        new(0x0000007E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", BugCheckCategory.Driver),
        new(0x0000007F, "UNEXPECTED_KERNEL_MODE_TRAP", BugCheckCategory.Hardware),
        new(0x0000009C, "MACHINE_CHECK_EXCEPTION", BugCheckCategory.Hardware),
        new(0x0000009F, "DRIVER_POWER_STATE_FAILURE", BugCheckCategory.Power),
        new(0x000000A0, "INTERNAL_POWER_ERROR", BugCheckCategory.Power),
        new(0x000000BE, "ATTEMPTED_WRITE_TO_READONLY_MEMORY", BugCheckCategory.Driver),
        new(0x000000C1, "SPECIAL_POOL_DETECTED_MEMORY_CORRUPTION", BugCheckCategory.Driver),
        new(0x000000C2, "BAD_POOL_CALLER", BugCheckCategory.Driver),
        new(0x000000C4, "DRIVER_VERIFIER_DETECTED_VIOLATION", BugCheckCategory.Driver),
        new(0x000000C5, "DRIVER_CORRUPTED_EXPOOL", BugCheckCategory.Driver),
        new(0x000000CE, "DRIVER_UNLOADED_WITHOUT_CANCELLING_PENDING_OPERATIONS", BugCheckCategory.Driver),
        new(0x000000D1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", BugCheckCategory.Driver),
        new(0x000000D5, "DRIVER_PAGE_FAULT_IN_FREED_SPECIAL_POOL", BugCheckCategory.Driver),
        new(0x000000E2, "MANUALLY_INITIATED_CRASH", BugCheckCategory.Manual),
        new(0x000000EA, "THREAD_STUCK_IN_DEVICE_DRIVER", BugCheckCategory.Video),
        new(0x000000ED, "UNMOUNTABLE_BOOT_VOLUME", BugCheckCategory.Storage),
        new(0x000000EF, "CRITICAL_PROCESS_DIED", BugCheckCategory.SystemProcess),
        new(0x000000F4, "CRITICAL_OBJECT_TERMINATION", BugCheckCategory.SystemProcess),
        new(0x000000FC, "ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", BugCheckCategory.Driver),
        new(0x00000101, "CLOCK_WATCHDOG_TIMEOUT", BugCheckCategory.Hardware),
        new(0x00000109, "CRITICAL_STRUCTURE_CORRUPTION", BugCheckCategory.Memory),
        new(0x0000010D, "WDF_VIOLATION", BugCheckCategory.Driver),
        new(0x00000113, "VIDEO_DXGKRNL_FATAL_ERROR", BugCheckCategory.Video),
        new(0x00000116, "VIDEO_TDR_FAILURE", BugCheckCategory.Video),
        new(0x00000117, "VIDEO_TDR_TIMEOUT_DETECTED", BugCheckCategory.Video),
        new(0x00000119, "VIDEO_SCHEDULER_INTERNAL_ERROR", BugCheckCategory.Video),
        new(0x00000124, "WHEA_UNCORRECTABLE_ERROR", BugCheckCategory.Hardware),
        new(0x0000012B, "FAULTY_HARDWARE_CORRUPTED_PAGE", BugCheckCategory.Memory),
        new(0x00000133, "DPC_WATCHDOG_VIOLATION", BugCheckCategory.Driver),
        new(0x00000135, "REGISTRY_FILTER_DRIVER_EXCEPTION", BugCheckCategory.Driver),
        new(0x00000139, "KERNEL_SECURITY_CHECK_FAILURE", BugCheckCategory.Driver),
        new(0x0000013A, "KERNEL_MODE_HEAP_CORRUPTION", BugCheckCategory.Driver),
        new(0x00000141, "VIDEO_ENGINE_TIMEOUT_DETECTED", BugCheckCategory.Video),
        new(0x00000144, "BUGCODE_USB3_DRIVER", BugCheckCategory.Driver),
        new(0x00000154, "UNEXPECTED_STORE_EXCEPTION", BugCheckCategory.Storage),
        new(0x0000015F, "CONNECTED_STANDBY_WATCHDOG_TIMEOUT_LIVEDUMP", BugCheckCategory.Power),
        new(0x0000018B, "SECURE_KERNEL_ERROR", BugCheckCategory.Hypervisor),
        new(0x000001C8, "MANUALLY_INITIATED_POWER_BUTTON_HOLD", BugCheckCategory.Manual),
        new(0x000001CA, "SYNTHETIC_WATCHDOG_TIMEOUT", BugCheckCategory.Hypervisor),
        new(0x00020001, "HYPERVISOR_ERROR", BugCheckCategory.Hypervisor),
        new(0xDEADDEAD, "MANUALLY_INITIATED_CRASH1", BugCheckCategory.Manual),
    }.ToDictionary(d => d.Code);

    public static BugCheckDescriptor Describe(uint code) =>
        Known.TryGetValue(code, out var descriptor)
            ? descriptor
            : new BugCheckDescriptor(code, "", BugCheckCategory.Unknown);

    public static string FormatCode(uint code) => "0x" + code.ToString("X8", CultureInfo.InvariantCulture);
}
