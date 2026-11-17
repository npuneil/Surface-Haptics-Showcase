using Microsoft.UI.Dispatching;
using Windows.Devices.Haptics;
using Windows.Foundation.Metadata;

namespace HapticsShowcase.App;

/// <summary>
/// Plays the bus's pulses on Windows' input haptics: <see cref="InputHapticsManager"/> routes each pulse to whichever haptic
/// device (touchpad, pen or mouse) most recently gave input to this thread, so every call is made on the UI thread. The conventions
/// follow Microsoft's Sensory Studio sample, re-implemented here:
/// <list type="bullet">
/// <item>raw waveform IDs with fallback 0, so Windows may substitute a waveform of the same kind when a device lacks one;</item>
/// <item>intensity only where the controller supports it, and a retry without it when a scaled send is refused;</item>
/// <item>a bounded warm-up (a Stop every 100 ms until the device answers, at most 20 times) so the first real pulse isn't lost;</item>
/// <item>any exception switches haptics off for the session instead of failing every input event after it.</item>
/// </list>
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416", Justification = "Every InputHapticsManager call is guarded at runtime by ApiInformation.IsTypePresent and IsSupported, which the analyzer can't see.")]
internal sealed class InputHapticsOutput : IHapticOutput
{
    private const string ManagerType = "Windows.Devices.Haptics.InputHapticsManager";

    /// <summary>Warm-up tries, 100 ms apart, before giving up until the next window activation.</summary>
    internal const int WarmUpLimit = 20;

    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private InputHapticsManager? _manager;
    private DispatcherQueueTimer? _warmUp;

    /// <param name="simulateNoDevice">Probe the API for real, but act as if no haptic device is connected (--simulate-no-device).</param>
    public InputHapticsOutput(bool simulateNoDevice = false)
    {
        Simulated = simulateNoDevice;
        ApiPresent = Probe(() => ApiInformation.IsTypePresent(ManagerType));
        Supported = ApiPresent && Probe(InputHapticsManager.IsSupported);
        DevicePresent = !simulateNoDevice && Supported && Probe(InputHapticsManager.IsHapticDevicePresent);
        Available = DevicePresent;
    }

    /// <summary>Started with --simulate-no-device: the device is hidden on purpose.</summary>
    public bool Simulated { get; }

    /// <summary>This Windows has the InputHapticsManager API (Windows 11 24H2 and later).</summary>
    public bool ApiPresent { get; }

    public bool Supported { get; }

    /// <summary>A haptic input device (touchpad, pen or mouse) is connected.</summary>
    public bool DevicePresent { get; }

    /// <summary>Pulses go to the device. False with no device, or after an exception switched haptics off.</summary>
    public bool Available { get; private set; }

    public int Attempts { get; private set; }

    public int Accepted { get; private set; }

    public int Refused { get; private set; }

    public int Exceptions { get; private set; }

    /// <summary>Errors from the Lab's continuous and pen waveforms, which many devices don't implement: logged, but haptics stay on.</summary>
    public int OptionalErrors { get; private set; }

    public string? LastError { get; private set; }

    public HapticDeviceType LastDeviceType { get; private set; }

    public bool? IntensitySupported { get; private set; }

    public int WarmUpAttempts { get; private set; }

    /// <summary>True once the warm-up's Stop was accepted: a device with recent input is listening.</summary>
    public bool WarmedUp { get; private set; }

    public string DeviceName => LastDeviceType switch
    {
        HapticDeviceType.Touchpad => "Touchpad",
        HapticDeviceType.Pen => "Pen",
        HapticDeviceType.Mouse => "Mouse",
        HapticDeviceType.Generic => "Haptic device",
        _ => "None yet",
    };

    /// <summary>One line for the status panel.</summary>
    public string Describe()
    {
        if (!ApiPresent) return "This Windows has no input haptics API (needs Windows 11 24H2 or later). Pulses are shown, not felt.";
        if (!DevicePresent) return Simulated
            ? "Simulating a PC with no haptic device: pulses are shown, not felt."
            : "No haptic touchpad, pen or mouse found. Pulses are shown, not felt.";
        if (!Available) return $"Haptics switched off after an error: {LastError}";
        if (Accepted > 0) return $"{DeviceName} haptics: {Accepted:N0} pulses felt.";
        return "Haptic device ready. Use the touchpad (or pen) on a prototype to feel it.";
    }

    public bool Send(Waveform waveform, double intensity) =>
        Play("send", manager =>
        {
            ushort id = (ushort)waveform;
            intensity = Math.Clamp(intensity, 0, 1);
            var controller = manager.CurrentHapticsController;
            IntensitySupported = controller?.IsIntensitySupported;
            if (intensity >= 0.999 || controller?.IsIntensitySupported == false) return manager.TrySendHapticWaveform(id, 0);
            return manager.TrySendHapticWaveform(id, 0, intensity) || manager.TrySendHapticWaveform(id, 0);
        });

    /// <summary>A continuous waveform (buzz, rumble, pen textures) held for a duration.</summary>
    public bool SendForDuration(Waveform waveform, double intensity, TimeSpan duration) =>
        Play("duration", manager => manager.TrySendHapticWaveformForDuration((ushort)waveform, 0, Math.Clamp(intensity, 0, 1), duration), optional: true);

    /// <summary>A waveform played <paramref name="count"/> times with a pause between plays.</summary>
    public bool SendPlayCount(Waveform waveform, double intensity, int count, TimeSpan pause) =>
        Play("play count", manager => manager.TrySendHapticWaveformForPlayCount((ushort)waveform, 0, Math.Clamp(intensity, 0, 1), count, pause), optional: true);

    public void Stop() => Play("stop", manager => manager.TryStopFeedback());

    /// <summary>Sends Stop every 100 ms until the device accepts it or 20 tries pass. Never runs unbounded: a looping Stop would
    /// cancel real feedback.</summary>
    public void WarmUp(DispatcherQueue queue)
    {
        if (!Available || WarmedUp || _warmUp is not null) return;
        WarmUpAttempts = 0;
        _warmUp = queue.CreateTimer();
        _warmUp.Interval = TimeSpan.FromMilliseconds(100);
        _warmUp.IsRepeating = true;
        _warmUp.Tick += (timer, _) =>
        {
            WarmUpAttempts++;
            bool ok = Play("warm-up", manager => manager.TrySendHapticWaveform((ushort)Waveform.Stop, 0), count: false);
            if (ok) WarmedUp = true;
            if (ok || WarmUpAttempts >= WarmUpLimit || !Available)
            {
                timer.Stop();
                _warmUp = null;
            }
        };
        _warmUp.Start();
    }

    private bool Play(string what, Func<InputHapticsManager, bool> play, bool count = true, bool optional = false)
    {
        if (!Available || Environment.CurrentManagedThreadId != _threadId) return false;
        try
        {
            var manager = _manager ??= InputHapticsManager.GetForCurrentThread();
            if (manager is null) return false;
            if (count) Attempts++;
            bool ok = play(manager);
            LastDeviceType = manager.CurrentHapticsControllerDeviceType;
            if (count)
            {
                if (ok) Accepted++;
                else Refused++;
            }
            return ok;
        }
        catch (Exception exception)
        {
            LastError = exception.Message.Split('\n')[0].Trim();
            AppPaths.LogError($"Haptics {what}", exception);
            if (optional)
            {
                OptionalErrors++;
                return false;
            }
            Exceptions++;
            Available = false;
            return false;
        }
    }

    private static bool Probe(Func<bool> check)
    {
        try { return check(); }
        catch (Exception exception)
        {
            AppPaths.LogError("Haptics probe", exception);
            return false;
        }
    }
}
