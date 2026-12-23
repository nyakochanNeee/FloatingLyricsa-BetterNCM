using System;
using System.Runtime.InteropServices;

namespace FloatingLyrics;

/// <summary>
/// 零依赖 Windows Core Audio 实时音频电平读取器（IAudioMeterInformation）。
/// 用于驱动频谱柱、像素小猫节拍律动和背景粒子能量响应。
/// </summary>
public sealed class AudioMeterService : IDisposable
{
    private IAudioMeterInformation? _meter;
    private bool _initAttempted = false;
    private double _smoothedPeak = 0;
    private double _beatEnergy = 0;

    public double Peak { get; private set; }
    public double SmoothedPeak => _smoothedPeak;
    public double BeatEnergy => _beatEnergy;
    public bool IsAvailable => _meter != null;

    public void Sample(bool enabled)
    {
        if (!enabled)
        {
            Peak = 0;
            _smoothedPeak *= 0.85;
            _beatEnergy *= 0.85;
            return;
        }

        if (!_initAttempted)
        {
            _initAttempted = true;
            TryInitialize();
        }

        float raw = 0;
        if (_meter != null)
        {
            try
            {
                _meter.GetPeakValue(out raw);
            }
            catch
            {
                _meter = null;
                raw = 0;
            }
        }

        Peak = Math.Clamp(raw, 0.0, 1.0);
        double prev = _smoothedPeak;
        _smoothedPeak += (Peak - _smoothedPeak) * (Peak > _smoothedPeak ? 0.52 : 0.14);
        double rise = Math.Max(0, Peak - prev);
        _beatEnergy = Math.Clamp(_beatEnergy * 0.82 + rise * 2.4, 0.0, 1.0);
    }

    private void TryInitialize()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            int hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);
            if (hr != 0 || device == null) return;

            Guid iid = typeof(IAudioMeterInformation).GUID;
            hr = device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out var obj);
            if (hr == 0 && obj is IAudioMeterInformation meter)
            {
                _meter = meter;
            }
        }
        catch
        {
            _meter = null;
        }
    }

    public void Dispose()
    {
        _meter = null;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        int GetPeakValue(out float peak);
    }
}
