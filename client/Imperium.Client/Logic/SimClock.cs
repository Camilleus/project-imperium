using System;

namespace Imperium.Client.Logic;

/// <summary>Turns wall-clock frame time into whole simulation ticks. Wall-clock never enters the simulation; only the tick count does.</summary>
public sealed class SimClock
{
    public const int MaxTicksPerFrame = 8;
    public const int MaxSpeed = 5;

    private static readonly int[] TicksPerSecond = { 0, 1, 2, 5, 15, 60 };
    private double _carry;
    private int _speed = 1;

    public bool Paused { get; private set; } = true;

    /// <summary>1 to 5 (days per second 1, 2, 5, 15, 60).</summary>
    public int Speed => _speed;

    public int DaysPerSecond => Paused ? 0 : TicksPerSecond[_speed];

    public void Pause() => Paused = true;

    public void Resume() => Paused = false;

    public void TogglePause() => Paused = !Paused;

    public void SetSpeed(int speed)
    {
        if (speed is < 1 or > MaxSpeed) throw new ArgumentOutOfRangeException(nameof(speed));
        _speed = speed;
        Paused = false;
    }

    public int Consume(double deltaSeconds)
    {
        if (Paused || deltaSeconds <= 0)
        {
            _carry = 0;
            return 0;
        }
        _carry += deltaSeconds * TicksPerSecond[_speed];
        int ticks = (int)_carry;
        _carry -= ticks;
        if (ticks > MaxTicksPerFrame)
        {
            ticks = MaxTicksPerFrame;
            _carry = 0;
        }
        return ticks;
    }
}
