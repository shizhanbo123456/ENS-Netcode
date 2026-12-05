using System;
using System.Threading;

/// <summary>
/// 单生产者单消费者环形队列。
/// 写线程只修改 _writeIndex，读线程只修改 _readIndex，索引通过 Volatile 发布。
/// 容量固定；队列满时 Write 返回 false（丢弃本次写入，不阻塞、不扩容）。
/// </summary>
public class CircularQueue<T>
{
    private readonly T[] _array;
    private readonly int _capacity;
    private uint _readIndex;
    private uint _writeIndex;

    private const int DefaultCapacity = 300;

    public CircularQueue() : this(DefaultCapacity) { }

    public CircularQueue(int capacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }
        _capacity = capacity;
        _array = new T[capacity];
    }

    public int Capacity => _capacity;
    public int ReadIndex => unchecked((int)Volatile.Read(ref _readIndex));
    public int WriteIndex => unchecked((int)Volatile.Read(ref _writeIndex));
    public int Count => ClampCount(unchecked((int)(Volatile.Read(ref _writeIndex) - Volatile.Read(ref _readIndex))));

    private int ClampCount(int count)
    {
        if (count < 0) return 0;
        if (count > _capacity) return _capacity;
        return count;
    }

    private int Slot(uint index) => (int)(index % (uint)_capacity);

    /// <summary>
    /// 生产者调用：队列满时返回 false，成功返回 true。
    /// </summary>
    public bool Write(T data)
    {
        uint w = Volatile.Read(ref _writeIndex);
        uint r = Volatile.Read(ref _readIndex);
        if (unchecked((int)(w - r)) >= _capacity) return false;

        _array[Slot(w)] = data;
        // 先写数据，再发布写索引；读线程 acquire 该索引后可见完整数据。
        Volatile.Write(ref _writeIndex, unchecked(w + 1));
        return true;
    }

    /// <summary>
    /// 消费者调用：removeAfterRead=false 时只窥视，不移动读索引。
    /// </summary>
    public bool Read(out T data, bool removeAfterRead = true)
    {
        uint r = Volatile.Read(ref _readIndex);
        uint w = Volatile.Read(ref _writeIndex);
        if (r == w)
        {
            data = default(T);
            return false;
        }

        int slot = Slot(r);
        data = _array[slot];
        if (removeAfterRead)
        {
            _array[slot] = default(T);
            Volatile.Write(ref _readIndex, unchecked(r + 1));
        }
        return true;
    }

    /// <summary>
    /// 消费者调用：丢弃队首元素。
    /// </summary>
    public bool RemoveNext()
    {
        uint r = Volatile.Read(ref _readIndex);
        uint w = Volatile.Read(ref _writeIndex);
        if (r == w) return false;

        int slot = Slot(r);
        _array[slot] = default(T);
        Volatile.Write(ref _readIndex, unchecked(r + 1));
        return true;
    }

    /// <summary>
    /// 消费者调用：窥视队首元素。
    /// </summary>
    public bool Top(out T data)
    {
        uint r = Volatile.Read(ref _readIndex);
        uint w = Volatile.Read(ref _writeIndex);
        if (r == w)
        {
            data = default(T);
            return false;
        }
        data = _array[Slot(r)];
        return true;
    }

    public bool Empty() => Volatile.Read(ref _writeIndex) == Volatile.Read(ref _readIndex);

    public bool Full() => unchecked((int)(Volatile.Read(ref _writeIndex) - Volatile.Read(ref _readIndex))) >= _capacity;

    /// <summary>
    /// 只读访问：相对当前读索引的第 index 个元素。
    /// </summary>
    public T this[int index]
    {
        get
        {
            if (index < 0 || index >= Count)
                throw new IndexOutOfRangeException();

            uint r = Volatile.Read(ref _readIndex);
            return _array[Slot(unchecked(r + (uint)index))];
        }
    }
}
