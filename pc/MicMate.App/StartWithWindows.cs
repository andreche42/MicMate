using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MicMate.App;

/// <summary>The current user's list of programs that Windows opens after signing in.</summary>
[SupportedOSPlatform("windows")]
public static class StartWithWindows
{
    public const string MinimizedArgument = "--minimized";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "MicMate";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {MinimizedArgument}");
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
