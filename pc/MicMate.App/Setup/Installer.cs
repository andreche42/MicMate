using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MicMate.App;

/// <summary>
/// Puts MicMate on the PC and takes it off again. The downloaded file is the program itself
/// with everything else packed inside, so installing means copying it and unpacking the rest.
/// </summary>
public static class Installer
{
    public const int StepFiles = 1;
    public const int StepDriver = 2;
    public const int StepFinish = 3;

    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MicMate";

    public static string InstallFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MicMate");

    public static string InstalledExe { get; } = Path.Combine(InstallFolder, "MicMate.exe");

    private static bool HasPayload =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains("payload.zip");

    /// <summary>True for the file downloaded from GitHub, false once installed or in development.</summary>
    public static bool ShouldInstall => HasPayload && !IsInstalled;

    /// <summary>True when this is the copy in Program Files.</summary>
    public static bool IsInstalled =>
        string.Equals(Environment.ProcessPath, InstalledExe, StringComparison.OrdinalIgnoreCase);

    [SupportedOSPlatform("windows")]
    public static int Install(Action<int> report)
    {
        try
        {
            report(StepFiles);
            StopRunningCopies();
            Directory.CreateDirectory(InstallFolder);
            File.Copy(Environment.ProcessPath!, InstalledExe, overwrite: true);
            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")!)
                ZipFile.ExtractToDirectory(payload, InstallFolder, overwriteFiles: true);

            report(StepDriver);
            var driver = VirtualMic.Install(InstallFolder);

            report(StepFinish);
            foreach (var shortcut in Shortcuts()) CreateShortcut(shortcut);
            Register();
            // Without the driver the app still opens, and offers to install it again.
            return driver;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException)
        {
            Log(e);
            return ExitCodes.Failed;
        }
    }

    [SupportedOSPlatform("windows")]
    /// <param name="window">The uninstall window, which runs from the installed file too.</param>
    public static int Uninstall(int? window)
    {
        try
        {
            StopRunningCopies(window);
            foreach (var shortcut in Shortcuts()) File.Delete(shortcut);
            StartWithWindows.IsOn = false;
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

            // This very file is in the folder, so it can only go once this process has ended.
            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c for /l %i in (1,1,15) do @if exist \"{InstallFolder}\" (ping -n 2 127.0.0.1 >nul & rmdir /s /q \"{InstallFolder}\" 2>nul)")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetTempPath(),
            })?.Dispose();
            return ExitCodes.Ok;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log(e);
            return ExitCodes.Failed;
        }
    }

    private static void Log(Exception e) =>
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "MicMate-setup.log"), $"{DateTime.Now:s} {e}");

    /// <summary>Stops the installed MicMate and its adb, which would keep their files locked.</summary>
    private static void StopRunningCopies(int? exceptProcess = null)
    {
        foreach (var process in Process.GetProcessesByName("MicMate").Concat(Process.GetProcessesByName("adb")))
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId ||
                        process.MainModule?.FileName.StartsWith(InstallFolder + @"\", StringComparison.OrdinalIgnoreCase) != true ||
                        process.Id == exceptProcess) continue;
                    process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Already gone, or not ours to touch.
                }
            }
        }
    }

    private static IEnumerable<string> Shortcuts() =>
        new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory }
            .Select(folder => Path.Combine(Environment.GetFolderPath(folder), "MicMate.lnk"));

    [SupportedOSPlatform("windows")]
    private static void CreateShortcut(string path)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        var shortcut = shell.CreateShortcut(path);
        shortcut.TargetPath = InstalledExe;
        shortcut.WorkingDirectory = InstallFolder;
        shortcut.Description = "Use your phone as the PC's microphone";
        shortcut.Save();
    }

    [SupportedOSPlatform("windows")]
    private static void Register()
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "MicMate");
        key.SetValue("DisplayVersion", Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));
        key.SetValue("DisplayIcon", InstalledExe);
        key.SetValue("Publisher", "MicMate");
        key.SetValue("URLInfoAbout", "https://github.com/andreche42/MicMate");
        key.SetValue("InstallLocation", InstallFolder);
        key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{InstalledExe}\" --remove");
        key.SetValue("NoModify", 1);
        key.SetValue("NoRepair", 1);
        key.SetValue("EstimatedSize", (int)(new DirectoryInfo(InstallFolder)
            .EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1024));
    }
}
