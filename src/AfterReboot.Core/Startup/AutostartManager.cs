using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace AfterReboot.Core.Startup;

public enum AutostartState
{
    NotRegistered,
    Registered,

    /// <summary>The task exists but starts a different executable (the program was moved or reinstalled).</summary>
    RegisteredForOtherPath,
}

/// <summary>
/// Registers a Task Scheduler task that starts the program at the user's sign-in with the highest privileges, so it
/// can read crash dumps without a UAC prompt after every reboot. Creating or deleting the task needs elevation.
/// </summary>
public static class AutostartManager
{
    public const string TaskName = "AfterReboot";
    public const string StartupArgument = "--startup";
    public const string RegisterArgument = "--register-autostart";
    public const string UnregisterArgument = "--unregister-autostart";

    public static bool IsElevated
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public static string CurrentUserSid
    {
        get
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User?.Value ?? throw new InvalidOperationException("The current user has no SID.");
        }
    }

    public static AutostartState GetState(string executablePath)
    {
        var (exitCode, output) = RunSchtasks("/Query", "/TN", TaskName, "/XML");
        if (exitCode != 0)
        {
            return AutostartState.NotRegistered;
        }

        return output.Contains(SecurityElement.Escape(executablePath), StringComparison.OrdinalIgnoreCase)
            ? AutostartState.Registered
            : AutostartState.RegisteredForOtherPath;
    }

    /// <summary>Creates or replaces the task. Must run elevated.</summary>
    public static (bool Success, string Output) Register(string executablePath, string userSid)
    {
        var xmlPath = Path.Combine(Path.GetTempPath(), $"AfterReboot-task-{Guid.NewGuid():N}.xml");
        try
        {
            // Task Scheduler expects UTF-16 for XML definitions passed to schtasks.
            File.WriteAllText(xmlPath, BuildTaskXml(executablePath, userSid), Encoding.Unicode);
            var (exitCode, output) = RunSchtasks("/Create", "/TN", TaskName, "/XML", xmlPath, "/F");
            return (exitCode == 0, output);
        }
        finally
        {
            File.Delete(xmlPath);
        }
    }

    /// <summary>Deletes the task. Must run elevated.</summary>
    public static (bool Success, string Output) Unregister()
    {
        var (exitCode, output) = RunSchtasks("/Delete", "/TN", TaskName, "/F");
        return (exitCode == 0, output);
    }

    /// <summary>Starts this executable elevated with the given argument and waits for it; false if UAC was declined.</summary>
    public static bool RunElevated(string executablePath, params string[] arguments)
    {
        var start = new ProcessStartInfo(executablePath)
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process is null)
            {
                return false;
            }

            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // ERROR_CANCELLED: the user declined the UAC prompt.
            return false;
        }
    }

    internal static string BuildTaskXml(string executablePath, string userSid)
    {
        var command = SecurityElement.Escape(executablePath);
        var workingDirectory = SecurityElement.Escape(Path.GetDirectoryName(executablePath) ?? "");
        var sid = SecurityElement.Escape(userSid);
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Shows why Windows restarted (update, crash, power loss) after each boot.</Description>
                <URI>\{TaskName}</URI>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{sid}</UserId>
                  <Delay>PT20S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{sid}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{command}</Command>
                  <Arguments>{StartupArgument}</Arguments>
                  <WorkingDirectory>{workingDirectory}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static (int ExitCode, string Output) RunSchtasks(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output.Result + error);
    }
}
