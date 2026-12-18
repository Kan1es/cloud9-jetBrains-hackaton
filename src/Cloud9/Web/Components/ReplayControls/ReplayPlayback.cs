namespace Cloud9.Web.Components.ReplayControls;

internal sealed class ReplayPlayback(long duration)
{
    public long Duration { get; } = Math.Max(0, duration);
    public long Time { get; private set; }
    public double Speed { get; set; } = 1;
    public void Seek(long position) => Time = Math.Clamp(position, 0, Duration);
    public void Advance(TimeSpan interval) => Seek(Time + (long)(interval.TotalMilliseconds * Speed));

    public void StepEvent(IEnumerable<long> events, bool forward) =>
        Seek(forward ? events.Where(value => value > Time).DefaultIfEmpty(Duration).Min()
            : events.Where(value => value < Time).DefaultIfEmpty(0).Max());
}
