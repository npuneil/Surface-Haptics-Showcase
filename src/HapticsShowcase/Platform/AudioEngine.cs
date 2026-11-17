using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Render;
using WinRT;

namespace HapticsShowcase.App;

/// <summary>
/// Low-latency audio out: an AudioGraph at its smallest quantum with a frame input node the <see cref="Mixer"/> fills on the
/// audio thread. The turntable's physics advance inside that render, sample by sample, so what you hear is exactly where the
/// record is. With no audio device the app keeps working: the frame loop advances the physics instead (see <see cref="Rendering"/>).
/// </summary>
internal sealed class AudioEngine : IDisposable
{
    private static readonly Guid ByteAccessIid = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

    private readonly Mixer _mixer;
    private AudioGraph? _graph;
    private AudioFrameInputNode? _input;
    private AudioDeviceOutputNode? _output;
    private float[] _mono = new float[4096];
    private long _quanta;
    private int _errors;
    private long _seenFrames = -1;
    private double _seenAtMs = double.NegativeInfinity;

    public AudioEngine(Mixer mixer) => _mixer = mixer;

    public bool Running { get; private set; }

    public string Status { get; private set; } = "Audio not started";

    public int SampleRate { get; private set; } = Synth.Rate;

    public int Channels { get; private set; }

    public int QuantumSamples { get; private set; }

    /// <summary>Graph latency reported by Windows, in milliseconds.</summary>
    public double LatencyMs { get; private set; }

    public long Quanta => Interlocked.Read(ref _quanta);

    public int Errors => _errors;

    public async Task<bool> StartAsync()
    {
        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.GameEffects)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency,
            };
            var created = await AudioGraph.CreateAsync(settings);
            if (created.Status != AudioGraphCreationStatus.Success)
            {
                Status = $"No audio: {created.Status}";
                return false;
            }
            _graph = created.Graph;
            var device = await _graph.CreateDeviceOutputNodeAsync();
            if (device.Status != AudioDeviceNodeCreationStatus.Success)
            {
                Status = $"No audio output: {device.Status}";
                return false;
            }
            _output = device.DeviceOutputNode;
            var encoding = _graph.EncodingProperties;
            SampleRate = (int)encoding.SampleRate;
            Channels = (int)Math.Max(1, encoding.ChannelCount);
            QuantumSamples = _graph.SamplesPerQuantum;
            LatencyMs = SampleRate > 0 ? _graph.LatencyInSamples * 1000.0 / SampleRate : 0;
            _input = _graph.CreateFrameInputNode(encoding);
            _input.AddOutgoingConnection(_output);
            _input.QuantumStarted += OnQuantumStarted;
            _graph.UnrecoverableErrorOccurred += (_, e) =>
            {
                Running = false;
                Status = $"Audio stopped: {e.Error}";
                AppPaths.Log(Status);
            };
            _input.Start();
            _graph.Start();
            Running = true;
            Status = $"{SampleRate / 1000.0:0.#} kHz, {QuantumSamples} samples a quantum ({QuantumSamples * 1000.0 / Math.Max(1, SampleRate):0.#} ms), {LatencyMs:0.#} ms graph latency";
            return true;
        }
        catch (Exception exception)
        {
            Status = "No audio: " + exception.Message.Split('\n')[0].Trim();
            AppPaths.LogError("Audio start", exception);
            return false;
        }
    }

    /// <summary>
    /// True while the audio thread is rendering (and so advancing the turntable). Call from the frame loop; when it turns false,
    /// advance the deck there instead, never in both places.
    /// </summary>
    public bool Rendering(double nowMs)
    {
        long frames = _mixer.FramesRendered;
        if (frames != _seenFrames)
        {
            _seenFrames = frames;
            _seenAtMs = nowMs;
        }
        return Running && nowMs - _seenAtMs < 150;
    }

    private unsafe void OnQuantumStarted(AudioFrameInputNode sender, FrameInputNodeQuantumStartedEventArgs args)
    {
        int samples = args.RequiredSamples;
        if (samples <= 0) return;
        try
        {
            int channels = Channels;
            var frame = new AudioFrame((uint)(samples * channels * sizeof(float)));
            using (var buffer = frame.LockBuffer(AudioBufferAccessMode.Write))
            using (var reference = buffer.CreateReference())
            {
                byte* data;
                uint capacity;
                GetBuffer(reference, &data, &capacity);
                if (_mono.Length < samples) _mono = new float[samples];
                var mono = _mono.AsSpan(0, samples);
                _mixer.Render(mono, SampleRate);
                float* output = (float*)data;
                int frames = Math.Min(samples, (int)(capacity / (uint)(sizeof(float) * channels)));
                for (int i = 0; i < frames; i++)
                {
                    float v = mono[i];
                    for (int c = 0; c < channels; c++) output[i * channels + c] = v;
                }
            }
            sender.AddFrame(frame);
            Interlocked.Increment(ref _quanta);
        }
        catch (Exception exception)
        {
            if (Interlocked.Increment(ref _errors) <= 3) AppPaths.LogError("Audio quantum", exception);
        }
    }

    /// <summary>IMemoryBufferByteAccess::GetBuffer, called through the COM vtable (no runtime-generated wrappers on the audio thread).</summary>
    private static unsafe void GetBuffer(Windows.Foundation.IMemoryBufferReference reference, byte** data, uint* capacity)
    {
        IntPtr unknown = ((IWinRTObject)reference).NativeObject.ThisPtr;
        Guid iid = ByteAccessIid;
        IntPtr access;
        var queryInterface = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)(*(void***)unknown)[0];
        Marshal.ThrowExceptionForHR(queryInterface(unknown, &iid, &access));
        try
        {
            var getBuffer = (delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, int>)(*(void***)access)[3];
            Marshal.ThrowExceptionForHR(getBuffer(access, data, capacity));
        }
        finally
        {
            Marshal.Release(access);
        }
    }

    public void Dispose()
    {
        Running = false;
        try
        {
            if (_input is not null) _input.QuantumStarted -= OnQuantumStarted;
            _graph?.Stop();
            _input?.Dispose();
            _output?.Dispose();
            _graph?.Dispose();
        }
        catch (Exception exception)
        {
            AppPaths.LogError("Audio stop", exception);
        }
        _graph = null;
        _input = null;
        _output = null;
    }
}
