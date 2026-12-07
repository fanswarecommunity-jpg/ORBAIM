namespace ORBAIM.Core;

public sealed class HighPrecisionTimer
{
    private readonly long _frequency;
    private long _lastTicks;

    public HighPrecisionTimer()
    {
        _frequency = System.Diagnostics.Stopwatch.Frequency;
        _lastTicks = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    public double StepSeconds()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        double dt = (double)(now - _lastTicks) / _frequency;
        _lastTicks = now;
        return Math.Clamp(dt, 0.0, 0.25);
    }

    public static long NowMilliseconds()
        => System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency;
}

public sealed class ObjectPool<T> where T : class
{
    private readonly Stack<T> _pool;
    private readonly Func<T> _factory;
    private readonly Action<T>? _onReturn;

    public ObjectPool(int prewarmCount, Func<T> factory, Action<T>? onReturn = null)
    {
        _factory = factory;
        _onReturn = onReturn;
        _pool = new Stack<T>(prewarmCount);
        for (int i = 0; i < prewarmCount; i++)
        {
            _pool.Push(_factory());
        }
    }

    public T Rent() => _pool.Count > 0 ? _pool.Pop() : _factory();

    public void Return(T item)
    {
        _onReturn?.Invoke(item);
        _pool.Push(item);
    }
}
