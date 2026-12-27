using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;

namespace MicMate.App;

/// <summary>How a run without a window ended. The last two are Windows' own codes.</summary>
public static class ExitCodes
{
    public const int Ok = 0;
    public const int Failed = 1;
    public const int Declined = 1223;
    public const int RestartNeeded = 3010;
}

/// <summary>
/// Runs this program again as administrator for the parts that need it. The window itself
/// stays a normal program, so what it opens afterwards is not running as administrator.
/// </summary>
public static class Elevation
{
    /// <param name="onStep">Receives the number of each step the elevated copy starts.</param>
    public static async Task<int> RunAsync(string command, Action<int>? onStep = null)
    {
        var name = $"MicMate-{Guid.NewGuid():N}";
        await using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{command} {name} {Environment.ProcessId}")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            if (process is null) return ExitCodes.Failed;

            using var stop = new CancellationTokenSource();
            var steps = ReadStepsAsync(pipe, onStep, stop.Token);
            await process.WaitForExitAsync();
            // Let the last step through before giving up on the pipe.
            stop.CancelAfter(TimeSpan.FromSeconds(1));
            await steps;
            return process.ExitCode;
        }
        catch (Win32Exception e)
        {
            return e.NativeErrorCode == ExitCodes.Declined ? ExitCodes.Declined : ExitCodes.Failed;
        }
    }

    private static async Task ReadStepsAsync(NamedPipeServerStream pipe, Action<int>? onStep, CancellationToken ct)
    {
        try
        {
            await pipe.WaitForConnectionAsync(ct);
            var step = new byte[1];
            while (await pipe.ReadAsync(step, ct) == 1) onStep?.Invoke(step[0]);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException)
        {
            // Progress is only decoration; the exit code says how it went.
        }
    }

    /// <summary>The other end, inside the elevated copy. Without a pipe name it reports nowhere.</summary>
    public static Action<int> ConnectReporter(string? pipeName)
    {
        if (pipeName is null) return _ => { };
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
        try
        {
            pipe.Connect(2000);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return _ => { };
        }
        return step =>
        {
            try { pipe.WriteByte((byte)step); }
            catch (IOException) { }
        };
    }
}
