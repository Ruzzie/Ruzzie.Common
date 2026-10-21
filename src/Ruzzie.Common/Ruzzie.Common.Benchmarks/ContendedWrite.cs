using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Threading;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Mathematics;
using BenchmarkDotNet.Order;
using Disruptor;
using Ruzzie.Common.Collections;

namespace Ruzzie.Common.Benchmarks;

/// <summary>
/// Producer contention: <see cref="Producers"/> threads each add
/// <see cref="ItemsPerProducer"/> items, measured as one batch.
/// </summary>
/// <remarks>
/// QueueBufferWrite adds from the benchmark thread alone, so it never puts two
/// producers against each other.
///
/// Worker threads are started once and parked on a barrier, so thread creation
/// is outside the measurement. The two SignalAndWait calls per iteration cost
/// the same for every contender.
///
/// Capacity holds a whole iteration and no consumer runs, so nothing measured
/// here is a producer waiting on a reader.
///
/// The producer counts straddle this machine's boundaries: 6 fits one CCD on a
/// 12-core part, 8 and 12 span both, 16 and 24 oversubscribe.
/// </remarks>
[GcServer(true)]
[Orderer(SummaryOrderPolicy.FastestToSlowest)]
[RankColumn(NumeralSystem.Roman)]
[MemoryDiagnoser]
public class ContendedWrite
{
    [Params(1, 2, 4, 6, 8, 12, 16, 24)] public int Producers;

    private const int ItemsPerProducer = 256;

    private QueueBufferSL<int>   _sl      = null!;
    private QueueBufferNS<int>   _ns      = null!;
    private QueueBufferSW<int>   _sw      = null!;
    private ConcurrentQueue<int> _cq      = null!;
    private RingBuffer<IntEvent> _ring    = null!;
    private Barrier              _barrier = null!;
    private Thread[]             _workers = null!;

    private volatile Action _work = null!;
    private volatile bool   _stop;

    public class IntEvent
    {
        public int Value;
    }

    private int Capacity => Producers * ItemsPerProducer;

    [GlobalSetup]
    public void Setup()
    {
        var ringSize = 1;

        while (ringSize < Capacity)
        {
            ringSize <<= 1;
        }

        _sl   = new QueueBufferSL<int>(Capacity, ArrayPool<int>.Shared);
        _ns   = new QueueBufferNS<int>(Capacity, ArrayPool<int>.Shared);
        _sw   = new QueueBufferSW<int>(Capacity, ArrayPool<int>.Shared);
        _cq   = new ConcurrentQueue<int>();
        _ring = RingBuffer<IntEvent>.CreateMultiProducer(() => new IntEvent(), ringSize);

        _work    = () => { };
        _barrier = new Barrier(Producers + 1);
        _workers = new Thread[Producers];

        for (var i = 0; i < Producers; i++)
        {
            _workers[i] = new Thread(() =>
                                     {
                                         while (true)
                                         {
                                             _barrier.SignalAndWait();

                                             if (_stop)
                                             {
                                                 return;
                                             }

                                             _work();
                                             _barrier.SignalAndWait();
                                         }
                                     }) { IsBackground = true };

            _workers[i].Start();
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _stop = true;
        _barrier.SignalAndWait();

        foreach (var w in _workers)
        {
            w.Join();
        }

        _sl.Dispose();
        _ns.Dispose();
        _sw.Dispose();
    }

    /// Releases the parked producers, returns once all of them are done.
    private void RunBatch(Action work)
    {
        _work = work;
        _barrier.SignalAndWait(); // go
        _barrier.SignalAndWait(); // all done
    }

    [Benchmark(Baseline = true)]
    public void QueueBufferSL()
    {
        RunBatch(() =>
                 {
                     for (var i = 0; i < ItemsPerProducer; i++)
                     {
                         _sl.TryAdd(i);
                     }
                 });

        using var h = _sl.ReadBuffer();
    }

    [Benchmark]
    public void QueueBufferNS()
    {
        RunBatch(() =>
                 {
                     for (var i = 0; i < ItemsPerProducer; i++)
                     {
                         _ns.TryAdd(i);
                     }
                 });

        using var h = _ns.ReadBuffer();
    }

    [Benchmark]
    public void QueueBufferSW()
    {
        RunBatch(() =>
                 {
                     for (var i = 0; i < ItemsPerProducer; i++)
                     {
                         _sw.TryAdd(i);
                     }
                 });

        using var h = _sw.ReadBuffer();
    }

    [Benchmark(Description = "Disruptor RingBuffer")]
    public void DisruptorRing()
    {
        RunBatch(() =>
                 {
                     for (var i = 0; i < ItemsPerProducer; i++)
                     {
                         var seq = _ring.Next();

                         try
                         {
                             _ring[seq].Value = i;
                         }
                         finally
                         {
                             _ring.Publish(seq);
                         }
                     }
                 });
    }

    [Benchmark]
    public void ConcurrentQueue()
    {
        RunBatch(() =>
                 {
                     for (var i = 0; i < ItemsPerProducer; i++)
                     {
                         _cq.Enqueue(i);
                     }
                 });

        _cq.Clear();
    }
}
