namespace Cloud9.Components.Replay;

internal sealed class ReplayClock(int[] times)
{
    public int End => times[^1];
    public int Time { get; private set; }
    public double Speed { get; set; } = 1;
    public void Seek(int ms) => Time = Math.Clamp(ms, 0, End);
    public void Advance(double elapsedMs) => Seek((int)Math.Min(End, Time + elapsedMs * Speed));
    public void Previous() => Seek(times.LastOrDefault(t => t < Time));
    public void Next() => Seek(times.FirstOrDefault(t => t > Time, End));
}
