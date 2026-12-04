using MoHud.Server.State;

namespace MoHud.Server.Diagnostics;

/// <summary>
/// 固定容量内存环形缓冲（黑匣子）：常驻最近 N 帧快照，零磁盘开销，支持发现异常后立即导出上下文。
/// </summary>
public sealed class SnapshotRingBuffer
{
    private readonly object _lock = new();
    private SnapshotRecord[] _items;
    private int _head;
    private int _count;

    public SnapshotRingBuffer(int capacity = 60)
    {
        _items = new SnapshotRecord[Math.Clamp(capacity, 10, 240)];
    }

    public int Count
    {
        get { lock (_lock) return _count; }
    }

    public int Capacity
    {
        get { lock (_lock) return _items.Length; }
    }

    public void Push(in SnapshotRecord record)
    {
        lock (_lock)
        {
            int idx = (_head + _count) % _items.Length;
            if (_count == _items.Length)
            {
                _items[_head] = record;
                _head = (_head + 1) % _items.Length;
            }
            else
            {
                _items[idx] = record;
                _count++;
            }
        }
    }

    public void Resize(int newCapacity)
    {
        int clamped = Math.Clamp(newCapacity, 10, 240);
        lock (_lock)
        {
            if (clamped == _items.Length) return;
            var current = SnapshotUnsafe();
            _items = new SnapshotRecord[clamped];
            _head = 0;
            int skip = Math.Max(0, current.Length - clamped);
            _count = current.Length - skip;
            for (int i = 0; i < _count; i++)
                _items[i] = current[skip + i];
        }
    }

    public SnapshotRecord[] ToArray()
    {
        lock (_lock) return SnapshotUnsafe();
    }

    public bool TryGetLatest(out SnapshotRecord latest)
    {
        lock (_lock)
        {
            if (_count == 0)
            {
                latest = default;
                return false;
            }
            int idx = (_head + _count - 1) % _items.Length;
            latest = _items[idx];
            return true;
        }
    }

    private SnapshotRecord[] SnapshotUnsafe()
    {
        var result = new SnapshotRecord[_count];
        for (int i = 0; i < _count; i++)
            result[i] = _items[(_head + i) % _items.Length];
        return result;
    }
}
