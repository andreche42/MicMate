using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MicMate.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace MicMate.App;

/// <summary>
/// The virtual microphone is VB-CABLE: what is played into "CABLE Input" comes out of
/// "CABLE Output", which every other program sees as a microphone.
/// </summary>
[SupportedOSPlatform("windows")]
public static class VirtualMic
{
    private const string InputName = "CABLE Input";
    private const string OutputName = "CABLE Output";
    public static bool IsInstalled => Find(DataFlow.Render, InputName) is not null;

    public static MMDevice? FindInput() => Find(DataFlow.Render, InputName);

    private static MMDevice? Find(DataFlow flow, string name)
    {
        using var devices = new MMDeviceEnumerator();
        return devices.EnumerateAudioEndPoints(flow, DeviceState.Active)
            .FirstOrDefault(d => d.FriendlyName.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Runs VB-CABLE's own setup. Needs administrator rights. Windows may make a new sound
    /// device the default one, which would leave the user without sound, so put that back.
    /// </summary>
    public static int Install(string appFolder)
    {
        if (IsInstalled) return ExitCodes.Ok;
        var setupPath = Path.Combine(appFolder, "vbcable", "VBCABLE_Setup_x64.exe");
        var speakers = DefaultId(DataFlow.Render);
        var microphone = DefaultId(DataFlow.Capture);

        using (var setup = Process.Start(new ProcessStartInfo(setupPath, "-i -h")
               {
                   UseShellExecute = false,
                   WorkingDirectory = Path.GetDirectoryName(setupPath)!,
               }))
        {
            if (setup is null || !setup.WaitForExit(TimeSpan.FromMinutes(5))) return ExitCodes.Failed;
        }

        for (var i = 0; i < 20; i++)
        {
            if (Find(DataFlow.Render, InputName) is not null && Find(DataFlow.Capture, OutputName) is not null)
            {
                // Windows picks the new default a moment after the device appears.
                Thread.Sleep(3000);
                RestoreDefault(DataFlow.Render, speakers);
                RestoreDefault(DataFlow.Capture, microphone);
                return ExitCodes.Ok;
            }
            Thread.Sleep(1000);
        }
        return ExitCodes.RestartNeeded;
    }

    private static string? DefaultId(DataFlow flow)
    {
        using var devices = new MMDeviceEnumerator();
        return devices.HasDefaultAudioEndpoint(flow, Role.Console)
            ? devices.GetDefaultAudioEndpoint(flow, Role.Console).ID
            : null;
    }

    private static void RestoreDefault(DataFlow flow, string? id)
    {
        if (id is null || DefaultId(flow) == id) return;
        try
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications })
                policy.SetDefaultEndpoint(id, role);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            // Undocumented Windows interface: if it ever goes away, the user picks the
            // speakers again in the sound settings.
        }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        // Only the position of these matters: they are the ten entries before the one used here.
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, Role role);
    }
}

public sealed record OutputDevice(string Id, string Name);

/// <summary>
/// Plays the phone's audio into a Windows sound device. The virtual microphone is opened in
/// exclusive mode, which bypasses the Windows mixer. Programs that record what the PC is playing,
/// like Discord when it shares the screen with sound, take it from the mixer: in shared mode they
/// would pick up the voice too, and muting the microphone would not stop it.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsOutput : IAudioSink
{
    // Set when exclusive mode starts but then breaks at once, or it would be retried for ever.
    private static volatile bool _exclusiveBreaks;

    private readonly MMDevice _device;
    private readonly bool _exclusive;
    private WasapiOut? _output;
    private volatile bool _failed;

    private WindowsOutput(MMDevice device, bool exclusive)
    {
        _device = device;
        _exclusive = exclusive;
        SampleRate = device.AudioClient.MixFormat.SampleRate;
    }

    public int SampleRate { get; }

    public bool HasFailed => _failed;

    /// <summary>The active outputs, except the virtual microphone, which is always offered first.</summary>
    public static IReadOnlyList<OutputDevice> List()
    {
        using var devices = new MMDeviceEnumerator();
        var cable = VirtualMic.FindInput()?.ID;
        return devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
            .Where(d => d.ID != cable)
            .Select(d => new OutputDevice(d.ID, d.FriendlyName))
            .ToList();
    }

    /// <summary>Where the settings say the voice should go. Devices that won't open are left out.</summary>
    public static IReadOnlyList<IAudioSink> Open(Settings settings)
    {
        using var devices = new MMDeviceEnumerator();
        var cable = VirtualMic.FindInput();
        var chosen = Get(devices, settings.OutputId) ?? cable;
        var speakers = settings.HearYourself && devices.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            ? devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : null;

        var outputs = new List<IAudioSink>();
        if (TryOpen(chosen, exclusive: chosen?.ID == cable?.ID) is { } main) outputs.Add(main);
        if (speakers?.ID != chosen?.ID && TryOpen(speakers, exclusive: false) is { } monitor) outputs.Add(monitor);
        return outputs;
    }

    private static MMDevice? Get(MMDeviceEnumerator devices, string? id)
    {
        if (id is null) return null;
        try
        {
            return devices.GetDevice(id) is { State: DeviceState.Active } device ? device : null;
        }
        catch (COMException)
        {
            return null; // unplugged for good
        }
    }

    private static WindowsOutput? TryOpen(MMDevice? device, bool exclusive)
    {
        try
        {
            return device is null ? null : new WindowsOutput(device, exclusive);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public void Start(AudioBuffer buffer)
    {
        // Exclusive mode can be turned off in Windows' sound settings, or taken by another program.
        // The voice still has to reach the microphone then.
        if (_exclusive && !_exclusiveBreaks && TryPlay(buffer, AudioClientShareMode.Exclusive)) return;
        _failed = !TryPlay(buffer, AudioClientShareMode.Shared);
    }

    private bool TryPlay(AudioBuffer buffer, AudioClientShareMode mode)
    {
        var exclusive = mode == AudioClientShareMode.Exclusive;
        WasapiOut? output = null;
        try
        {
            // Without the mixer nothing converts the samples, so they must suit the driver.
            var format = exclusive
                ? new WaveFormatExtensible(SampleRate, 16, 2)
                : WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
            if (exclusive && !_device.AudioClient.IsFormatSupported(mode, format)) return false;

            // In exclusive mode the driver holds two buffers of this length, in shared mode one.
            output = new WasapiOut(_device, mode, useEventSync: true, latency: exclusive ? 20 : 30);
            output.Init(new StereoSource(buffer, format));
            var started = Environment.TickCount64;
            output.PlaybackStopped += (_, e) =>
            {
                if (e.Exception is null) return;
                if (exclusive && Environment.TickCount64 - started < 5000) _exclusiveBreaks = true;
                _failed = true;
            };
            output.Play();
            _output = output;
            return true;
        }
        catch (Exception e) when (e is COMException or ArgumentException or UnauthorizedAccessException)
        {
            output?.Dispose();
            return false;
        }
    }

    public void Dispose() => _output?.Dispose();

    /// <summary>The voice on both channels, as 16-bit or floating point samples.</summary>
    private sealed class StereoSource(AudioBuffer buffer, WaveFormat format) : IWaveProvider
    {
        private float[] _mono = [];

        public WaveFormat WaveFormat => format;

        public int Read(byte[] bytes, int offset, int count)
        {
            var frames = count / format.BlockAlign;
            if (_mono.Length < frames) _mono = new float[frames];
            buffer.Read(_mono.AsSpan(0, frames));
            var output = bytes.AsSpan(offset, frames * format.BlockAlign);
            if (format.BitsPerSample == 16)
            {
                var stereo = MemoryMarshal.Cast<byte, short>(output);
                for (var i = 0; i < frames; i++) stereo[2 * i] = stereo[2 * i + 1] = (short)(_mono[i] * 32767);
            }
            else
            {
                var stereo = MemoryMarshal.Cast<byte, float>(output);
                for (var i = 0; i < frames; i++) stereo[2 * i] = stereo[2 * i + 1] = _mono[i];
            }
            return output.Length;
        }
    }
}
