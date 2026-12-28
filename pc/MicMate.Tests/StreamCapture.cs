using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace MicMate.Tests;

/// <summary>
/// Records everything the PC is playing, on any device, except what one program plays. Windows
/// calls it process loopback; it is how a program shares the PC's sound without its own.
/// https://learn.microsoft.com/windows/win32/api/audioclientactivationparams/
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class StreamCapture : IDisposable
{
    private readonly AudioClient _client;
    private readonly EventWaitHandle _ready = new(false, EventResetMode.AutoReset);
    private readonly Thread _thread;
    private volatile bool _stopping;
    private volatile int _peak;

    private StreamCapture(AudioClient client)
    {
        _client = client;
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback,
            2_000_000, 0, new WaveFormat(48000, 16, 2), Guid.Empty);
        client.SetEventHandle(_ready.SafeWaitHandle.DangerousGetHandle());
        _thread = new Thread(Run) { IsBackground = true };
    }

    /// <summary>The loudest sample so far, 0 to 1.</summary>
    public float Peak => _peak / 32768f;

    public static async Task<StreamCapture> StartAsync(int exceptProcess)
    {
        var parameters = Marshal.AllocHGlobal(Marshal.SizeOf<ActivationParams>());
        var variant = Marshal.AllocHGlobal(Marshal.SizeOf<BlobVariant>());
        try
        {
            Marshal.StructureToPtr(new ActivationParams { Type = 1, ProcessId = exceptProcess, Mode = 1 }, parameters, false);
            Marshal.StructureToPtr(new BlobVariant
            {
                Type = 65, // VT_BLOB
                Size = Marshal.SizeOf<ActivationParams>(),
                Data = parameters,
            }, variant, false);

            var handler = new Handler();
            ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", typeof(IAudioClient).GUID, variant, handler, out _);
            var capture = new StreamCapture(new AudioClient(await handler.Client.WaitAsync(TimeSpan.FromSeconds(10))));
            capture._client.Start();
            capture._thread.Start();
            return capture;
        }
        finally
        {
            Marshal.FreeHGlobal(variant);
            Marshal.FreeHGlobal(parameters);
        }
    }

    private void Run()
    {
        var source = _client.AudioCaptureClient;
        while (!_stopping)
        {
            _ready.WaitOne(100);
            while (source.GetNextPacketSize() > 0)
            {
                var data = source.GetBuffer(out var frames, out var flags);
                if ((flags & AudioClientBufferFlags.Silent) == 0)
                    for (var i = 0; i < frames * 2; i++)
                        _peak = Math.Max(_peak, Math.Abs((int)Marshal.ReadInt16(data, i * 2)));
                source.ReleaseBuffer(frames);
            }
        }
    }

    public void Dispose()
    {
        _stopping = true;
        _thread.Join();
        _client.Dispose();
        _ready.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParams
    {
        public int Type; // 1: process loopback
        public int ProcessId;
        public int Mode; // 1: everything except that process and its children
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlobVariant
    {
        public ushort Type;
        public ushort Reserved1, Reserved2, Reserved3;
        public int Size;
        public nint Data;
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string device, [MarshalAs(UnmanagedType.LPStruct)] Guid iid,
        nint parameters, ICompletionHandler handler, out IAsyncOperation operation);

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAsyncOperation
    {
        void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object activated);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompletionHandler
    {
        void ActivateCompleted(IAsyncOperation operation);
    }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject;

    private sealed class Handler : ICompletionHandler, IAgileObject
    {
        private readonly TaskCompletionSource<IAudioClient> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IAudioClient> Client => _done.Task;

        public void ActivateCompleted(IAsyncOperation operation)
        {
            try
            {
                operation.GetActivateResult(out var result, out var activated);
                Marshal.ThrowExceptionForHR(result);
                _done.SetResult((IAudioClient)activated);
            }
            catch (Exception e)
            {
                _done.SetException(e);
            }
        }
    }
}
