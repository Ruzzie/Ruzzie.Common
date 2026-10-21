using System.Buffers;
using System.Runtime.CompilerServices;
using Ruzzie.Common.Collections;

namespace Ruzzie.Common.Threading;

/// <summary>
/// Interface to execute actions in an ObjectPool
/// </summary>
/// <typeparam name="T"></typeparam>
public interface IObjectPool<T> : IDisposable
{
    /// <summary>
    /// Executes the method the on an available object. The implementation is expected to be thread safe.
    /// </summary>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <param name="funcToExecuteInPool">The function to execute in pool.</param>
    /// <returns>The result from the executed method.</returns>
    TResult ExecuteOnAvailableObject<TResult>(in Func<T, TResult> funcToExecuteInPool);

    /// <summary>
    /// The PoolSize
    /// </summary>
    int PoolSize { get; }
}

/// <summary>
///
/// </summary>
public struct DefaultAllocator : IAllocator
{
    /// <summary>
    ///
    /// </summary>
    /// <param name="minimumLength"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T[] AllocateArray<T>(int minimumLength)
    {
        return ArrayPool<T>.Shared.Rent(minimumLength);
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="array"></param>
    /// <typeparam name="T"></typeparam>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReleaseArray<T>(T[] array)
    {
        ArrayPool<T>.Shared.Return(array, true);
    }
}

/// <summary>
///
/// </summary>
/// <typeparam name="TUniqueContext"></typeparam>
/// <typeparam name="TAllocator"></typeparam>
public static class MyResizableApp<TUniqueContext, TAllocator> where TAllocator : IAllocator, new()
{
    private static readonly TAllocator Allocator    = new TAllocator(); // yes this sucks
    private const           short      DEFAULT_SIZE = short.MaxValue;


    internal static class InstanceContainer<T>
    {
        public static readonly DynamicBuffer<T, TAllocator> Data =
            new DynamicBuffer<T, TAllocator>(DEFAULT_SIZE, Allocator);
    }
}

/// <summary>
/// A very specialized array type, has a global shared array per TUniqueContext, TAllocator
/// </summary>
/// <typeparam name="TUniqueContext"></typeparam>
/// <typeparam name="TAllocator"></typeparam>
public class TypeMappedMultiFastList<TUniqueContext, TAllocator> where TAllocator : IAllocator, new()
{
    /// <summary>
    ///
    /// </summary>
    /// <param name="id"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public ref T Get<T>(int id)
    {
        return ref MyResizableApp<TUniqueContext, TAllocator>.InstanceContainer<T>.Data[id];
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="id"></param>
    /// <param name="value"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public bool Insert<T>(int id, T value)
    {
        MyResizableApp<TUniqueContext, TAllocator>.InstanceContainer<T>.Data[id] = value;
        return true;
    }

    /// <summary>
    ///
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public ReadOnlySpan<T> AsReadOnlySpan<T>()
    {
        return MyResizableApp<TUniqueContext, TAllocator>.InstanceContainer<T>.Data.AsReadOnlySpan();
    }

    /// <summary>
    ///
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public Span<T> AsSpan<T>()
    {
        return MyResizableApp<TUniqueContext, TAllocator>.InstanceContainer<T>.Data.AsSpan();
    }
}

[System.Runtime.CompilerServices.InlineArray(short.MaxValue)]
internal struct FixedBuffer<TUniqueContext, T> where T : struct
{
    public static FixedBuffer<TUniqueContext, T> Data;

    private T _element0;
}

/// <summary>
/// A very specialized array type, has a global shared array per TUniqueContext, TAllocator
/// </summary>
/// <typeparam name="TUniqueContext"></typeparam>
public class TypeMappedMultiFixedArray<TUniqueContext>
{
    /// <summary>
    ///
    /// </summary>
    /// <param name="id"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public ref T Get<T>(int id) where T : struct
    {
        return ref FixedBuffer<TUniqueContext, T>.Data[id];
    }

    /// <summary>
    ///
    /// </summary>
    /// <param name="index"></param>
    /// <param name="value"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public bool Insert<T>(int index, T value) where T : struct
    {
        ref var buffer = ref FixedBuffer<TUniqueContext, T>.Data;
        buffer[index] = value;
        return true;
    }

    /// <summary>
    ///
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public ReadOnlySpan<T> AsReadOnlySpan<T>() where T : struct
    {
        return FixedBuffer<TUniqueContext, T>.Data;
    }

    /// <summary>
    ///
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public Span<T> AsSpan<T>() where T : struct
    {
        return FixedBuffer<TUniqueContext, T>.Data;
    }
}