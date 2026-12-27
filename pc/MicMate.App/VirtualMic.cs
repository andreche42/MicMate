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

/// <summary>Plays the phone's audio into a Windows sound device.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsOutput : IAudioSink
{
    private readonly WasapiOut _output;
    private volatile bool _failed;

    private WindowsOutput(MMDevice device)
    {
        SampleRate = device.AudioClient.MixFormat.SampleRate;
        _output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 30);
        _output.PlaybackStopped += (_, e) => _failed |= e.Exception is not null;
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
        var chosen = Get(devices, settings.OutputId) ?? VirtualMic.FindInput();
        var speakers = settings.HearYourself && devices.HasDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            ? devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia)
            : null;

        var outputs = new List<IAudioSink>();
        if (TryOpen(chosen) is { } main) outputs.Add(main);
        if (speakers?.ID != chosen?.ID && TryOpen(speakers) is { } monitor) outputs.Add(monitor);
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

    private static WindowsOutput? TryOpen(MMDevice? device)
    {
        try
        {
            return device is null ? null : new WindowsOutput(device);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public void Start(AudioBuffer buffer)
    {
        try
        {
            _output.Init(new StereoSource(buffer, SampleRate));
            _output.Play();
        }
        catch (COMException)
        {
            _failed = true;
        }
    }

    public void Dispose() => _output.Dispose();

    private sealed class StereoSource(AudioBuffer buffer, int sampleRate) : IWaveProvider
    {
        private float[] _mono = [];

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);

        public int Read(byte[] bytes, int offset, int count)
        {
            var frames = count / 8;
            if (_mono.Length < frames) _mono = new float[frames];
            buffer.Read(_mono.AsSpan(0, frames));
            var stereo = MemoryMarshal.Cast<byte, float>(bytes.AsSpan(offset, frames * 8));
            for (var i = 0; i < frames; i++) stereo[2 * i] = stereo[2 * i + 1] = _mono[i];
            return frames * 8;
        }
    }
}
