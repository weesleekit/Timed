using Microsoft.Win32;

namespace Timed;

/// <summary>Opens Timed when this user signs in to Windows, the same way most apps do.</summary>
internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Timed";

    public static void Set(bool open)
    {
#if !DEBUG // A build being worked on shouldn't replace the copy in daily use.
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (open)
        {
            key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --tray");
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
#endif
    }
}
