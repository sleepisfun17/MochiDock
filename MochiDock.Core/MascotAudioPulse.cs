using System;

namespace MochiDock.Core;

/// <summary>One frame of audio-reactive music motion derived from the smoothed output peak.</summary>
public readonly record struct MascotAudioFrame(double OffsetY, double ScaleX, double ScaleY, bool Active);

/// <summary>
/// Smooths raw WASAPI peak meter readings (0..1) into a crisp upward bounce and subtle squash for Mochi's Music mood.
/// Pure, so attack/decay and clamping are unit-tested without COM audio hardware.
/// </summary>
public sealed class MascotAudioPulse
{
    public const double Attack = 0.65;
    public const double Decay = 0.22;
    public const double NoiseFloor = 0.02;
    public const double MaxBounceDip = 3.0;
    public const double MaxSquashX = 0.06;
    public const double MaxSquashY = 0.05;

    private double _level;

    public double Level => _level;

    public void Reset() => _level = 0;

    public MascotAudioFrame Step(double rawPeak)
    {
        double clamped = double.IsFinite(rawPeak) ? Math.Clamp(rawPeak, 0, 1) : 0;
        double rate = clamped > _level ? Attack : Decay;
        _level += (clamped - _level) * rate;
        if (_level < NoiseFloor)
        {
            _level = 0;
            return new MascotAudioFrame(0, 1.0, 1.0, Active: false);
        }
        double y = -Math.Clamp(_level * MaxBounceDip, 0, MaxBounceDip);
        double sx = 1.0 + _level * MaxSquashX;
        double sy = 1.0 - _level * MaxSquashY;
        return new MascotAudioFrame(Math.Round(y, 3), Math.Round(sx, 4), Math.Round(sy, 4), Active: true);
    }
}
