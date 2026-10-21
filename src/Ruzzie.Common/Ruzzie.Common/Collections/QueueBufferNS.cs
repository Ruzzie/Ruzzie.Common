using System.Buffers;
using System.Runtime.CompilerServices;

namespace Ruzzie.Common.Collections;

/// <summary>
/// A Buffer (queue) that supports
/// multiple concurrent writers  (MPSC)
/// ,single reader, that reads in batches
///   the reader should only read every N messages, otherwise another
///   data-structure is more appropriate.
///
/// This data-structure is optimized for multiple-write, single batch reader and
///   trades it for increased memory usage (capacity * 2).
/// </summary>
///
/// In a scenario where there a multiple produces that produce messages that
///   need be consumed by a single consumer, this could be an efficient
///   data-structure to use.
///
/// <typeparam name="T"></typeparam>
/// <remarks>
///
/// A double buffer (front / back ) is used to separate the reading from the
///   writing this is optimized for lots of single concurrent fast writes and
///   a single Batch Read every N writes.
///
/// This implementation uses a compare-exchange lock that spins without ever
///   reaching Thread.Sleep, so it has no millisecond stalls under contention.
///   A producer preempted while holding the lock spins every other producer,
///   so prefer <see cref="QueueBufferSL{T}"/> where a writer may be descheduled
///   for a long time.
/// </remarks>
public sealed class QueueBufferNS<T> : IQueueBuffer<T>
{
    private readonly ArrayPool<T>? _arrayPool;
    private readonly T[][]         _doubleBuffers;
    private readonly int           _capacity;

    /// contains in which buffer to write (front or back) and the nat. index of the buffer
    private volatile int _writeHeader;

    /// 0 when free, 1 when held
    private          int        _lockState;
    private readonly AtomicBool _lockedForReading = new AtomicBool();


    /// <summary>
    /// Creates a new <see cref="QueueBufferNS{T}"/>
    /// </summary>
    /// <param name="capacity">the fixed max. capacity of the buffer</param>
    /// <param name="arrayPool">optional <see cref="ArrayPool{T}"/> to allocate the arrays from</param>
    /// <exception cref="ArgumentOutOfRangeException">when <paramref name="capacity"/> is 0 or less</exception>
    public QueueBufferNS(int capacity = 1024, ArrayPool<T>? arrayPool = null)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "too small");
        }

        if (capacity >= QueueBufferNS.BufferSelectionMask)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "too large");
        }

        _arrayPool     = arrayPool;
        _doubleBuffers = new T[2][];

        _doubleBuffers[0] = arrayPool?.Rent(capacity) ?? new T[capacity];
        _doubleBuffers[1] = arrayPool?.Rent(capacity) ?? new T[capacity];

        _capacity = capacity;
    }


    /// Add an item to the queue, this is thread-safe
    [SkipLocalsInit]
    public bool TryAdd(in T value)
    {
        // fast path
        if (QueueBufferNS.SelectIndex(_writeHeader) >= _capacity)
        {
            //full
            return false;
        }

        Enter();

        try
        {
            // since we increment first
            //   we subtract 1. When we start at 0
            //   the increment will set it to 1.
            //   however we need write in Index 0;
            // since we hold the lock, we omit atomic operations

            // ReSharper disable once ConvertToCompoundAssignment
            _writeHeader = _writeHeader + 1;
            var nextWriteHeader = _writeHeader - 1;

            // removes the buffer selection mask
            //  such that we can index the array by its natural index
            var nextIndex = QueueBufferNS.SelectIndex(nextWriteHeader);

            if (nextIndex >= _capacity)
            {
                //full
                return false;
            }

            // write to the front buffer
            _doubleBuffers
                [
                 // 0 or 1, depending on the front or back-buffer
                 // select the current 'write' buffer
                 QueueBufferNS.SelectBuffer(nextWriteHeader)][nextIndex] = value;
        }
        finally
        {
            Exit();
        }

        return true;
    }


    /// Snapshots the writes up until now and returns a ReadHandle from which
    ///   you can read all the items.
    /// The ReadHandle should be disposed after use to free the ReadHandle.
    /// Supports only one ReadHandle at a time.
    /// <remarks>
    /// Effectively this method swaps the front and back buffer to snapshot
    ///   (and let writers continue writing).
    /// </remarks>
    [SkipLocalsInit]
    public IQueueBuffer<T>.ReadHandle ReadBuffer()
    {
        if (_lockedForReading.ReadAtomic())
        {
            // no swap, the lock is not freed by the reader yet,
            //   a ReadHandle is still in use
            throw new
                InvalidOperationException("Tried to create a ReadHandle for the Buffer, but another ReadHandle was already given. Maybe the previous ReadHandle was not freed yet?");
        }

        Enter();

        try
        {
            _lockedForReading.WriteUnfenced(true); // no volatile / atomic write needed since we lock

            var currentWriteHeader = _writeHeader;

            // the natural index can be reset to 0 and swap the front and back buffer
            var swappedWriteHeader = QueueBufferNS.SwapAndResetWriteHeader(currentWriteHeader);

            // since we use a 'lock' we need not compare-exchange and the sorts
            _writeHeader = swappedWriteHeader;

            // so now we have swapped the buffers, and we know how many items are in the 'back-buffer'
            // due to optimization (and concurrency) the _index could be larger than the
            //   length, so we need to take that into account when calculating the length
            var numberOfItems = Math.Min(QueueBufferNS.SelectIndex(currentWriteHeader), _capacity);

            var data = new ReadOnlySpan<T>(_doubleBuffers[QueueBufferNS.SelectBuffer(currentWriteHeader)]
                                         , 0
                                         , numberOfItems);


            return new IQueueBuffer<T>.ReadHandle(data, _lockedForReading);
        }
        finally
        {
            Exit();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Enter()
    {
        if (Interlocked.CompareExchange(ref _lockState, 1, 0) == 0)
        {
            return;
        }

        var spinWait = new SpinWait();

        do
        {
            // -1 keeps SpinWait off Thread.Sleep, which is what this type is for
            spinWait.SpinOnce(-1);
        } while (Interlocked.CompareExchange(ref _lockState, 1, 0) != 0);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Exit()
    {
        Volatile.Write(ref _lockState, 0);
    }

    /// Returns the backing arrays to the array pool if they were allocated
    public void Dispose()
    {
        try
        {
            _arrayPool?.Return(_doubleBuffers[0]);
        }
        finally
        {
            _arrayPool?.Return(_doubleBuffers[1]);
        }
    }
}

internal static class QueueBufferNS
{
    // this indicates whether to write to the first or the second buffer (front or back)
    //  front and back-buffer are swapped by flipping this bit
    //   we should guard against the max size which is capped by this
    internal const int BufferSelectionMask = 0b1 << 30;
    internal const int SelectIndexMask     = 0b00111111_11111111_11111111_11111111;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SelectBuffer(int writeHeader)
    {
        return (writeHeader & BufferSelectionMask) >> 30;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SelectIndex(int writeHeader)
    {
        return writeHeader & SelectIndexMask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SwapAndResetWriteHeader(int writeHeader)
    {
        // the natural index can be reset to 0 and swap the front and back buffer
        return (writeHeader ^ BufferSelectionMask) & ~SelectIndexMask;
    }
}
