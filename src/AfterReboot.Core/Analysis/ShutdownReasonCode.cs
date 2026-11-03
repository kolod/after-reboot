using System.Globalization;

namespace AfterReboot.Core.Analysis;

/// <summary>
/// The <c>SHTDN_REASON_*</c> code that User32 event 1074 records. Its text is localized by Windows, so the
/// classification relies on the numeric code.
/// </summary>
public readonly record struct ShutdownReasonCode(uint Value)
{
    public const uint FlagUserDefined = 0x40000000;
    public const uint FlagPlanned = 0x80000000;

    public const uint MajorHardware = 0x00010000;
    public const uint MajorOperatingSystem = 0x00020000;
    public const uint MajorSoftware = 0x00030000;
    public const uint MajorApplication = 0x00040000;
    public const uint MajorSystem = 0x00050000;
    public const uint MajorPower = 0x00060000;

    public const uint MinorInstallation = 0x02;
    public const uint MinorUpgrade = 0x03;
    public const uint MinorReconfig = 0x04;
    public const uint MinorHung = 0x05;
    public const uint MinorUnstable = 0x06;
    public const uint MinorBlueScreen = 0x0F;
    public const uint MinorServicePack = 0x10;
    public const uint MinorHotfix = 0x11;
    public const uint MinorSecurityFix = 0x12;
    public const uint MinorServicePackUninstall = 0x16;
    public const uint MinorHotfixUninstall = 0x17;
    public const uint MinorSecurityFixUninstall = 0x18;

    public uint Major => Value & 0x00FF0000;

    public uint Minor => Value & 0x0000FFFF;

    public bool IsPlanned => (Value & FlagPlanned) != 0;

    /// <summary>Operating system installation, upgrade, service pack, hotfix or security fix (and their removal).</summary>
    public bool IsUpdate =>
        Major == MajorOperatingSystem
        && Minor is MinorInstallation or MinorUpgrade or MinorServicePack or MinorHotfix or MinorSecurityFix
            or MinorServicePackUninstall or MinorHotfixUninstall or MinorSecurityFixUninstall;

    public override string ToString() => "0x" + Value.ToString("X8", CultureInfo.InvariantCulture);

    public static ShutdownReasonCode Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new(0);
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..];
        }

        return uint.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? new(value)
            : new(0);
    }
}
