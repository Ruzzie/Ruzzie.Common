using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ruzzie.Common.Threading;

/// <summary>
/// A structure to capture a long value on a single cache line with different read and write strategies for usage across threads.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = CACHE_LINE_SIZE_BYTES)]
public struct VolatileLong
{
    private const int CACHE_LINE_SIZE_BYTES = 64;

    [FieldOffset(CACHE_LINE_SIZE_BYTES - sizeof(long))]
    private long _value;

    private VolatileLong(long value)
    {
        _value = value;
    }

    /// <summary>
    /// Performs an implicit conversion from <see cref="long"/> to <see cref="VolatileLong"/>.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// The result of the conversion.
    /// </returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Microsoft.Usage", "CA2225:OperatorOverloadsHaveNamedAlternates")]
    public static implicit operator VolatileLong(long value)
    {
        return new VolatileLong(value);
    }

    /// <summary>
    /// Reads or writes the value with full memory-barrier, this inserts a memory barrier that prevents the processor from reordering memory operations.
    /// </summary>
    /// <value>
    /// The value.
    /// </value>
    public long VolatileValue
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get { return System.Threading.Volatile.Read(ref _value); }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set { System.Threading.Volatile.Write(ref _value, value); }
    }

    /// <summary>
    /// Reads or writes the value applying a compiler only fence, no CPU fence is applied
    /// </summary>
    /// <value>
    /// The value.
    /// </value>
    public long CompilerFencedValue
    {
        [MethodImpl(MethodImplOptions.NoOptimization)]
        get { return _value; }
        [MethodImpl(MethodImplOptions.NoOptimization)]
        set { _value = value; }
    }

    /// <summary>
    /// Reads the unfenced value.
    /// </summary>
    /// <returns>the value</returns>
    public long ReadUnfenced()
    {
        return _value;
    }

    /// <summary>
    /// Atomically set the value to the given updated value if the current value equals the comparand
    /// </summary>
    /// <param name="newValue">The new value</param>
    /// <param name="comparand">The comparand (expected value)</param>
    /// <returns>true if the comparand was equal to the current value, otherwise false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool AtomicCompareExchange(long newValue, long comparand)
    {
        return Interlocked.CompareExchange(ref _value, newValue, comparand) == comparand;
    }

    /// <summary>
    /// Atomically increment the current value and return the new value
    /// </summary>
    /// <returns>The incremented value.</returns>
    public long AtomicIncrement()
    {
        return Interlocked.Increment(ref _value);
    }

    /// Atomically reads the value
    internal long AtomicRead()
    {
        return Interlocked.Read(ref _value);
    }

    /// <summary>
    /// Atomically decrement the current value and return the new value
    /// </summary>
    /// <returns>The decremented value.</returns>
    public long AtomicDecrement()
    {
        return Interlocked.Decrement(ref _value);
    }
}