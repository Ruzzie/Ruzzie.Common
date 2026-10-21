using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Ruzzie.Common.Collections;
using Xunit;

namespace Ruzzie.Common.UnitTests.Collections;

public class QueueBufferNSTests
{
    [Fact]
    public void MaskWriteHeaderTests()
    {
        int writeHeader = 0; // buffer select 0, nat. index 0
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(0);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(0);

        //swap
        writeHeader = QueueBufferNS.SwapAndResetWriteHeader(writeHeader);
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(1);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(0);

        //swap
        writeHeader = QueueBufferNS.SwapAndResetWriteHeader(writeHeader);
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(0);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(0);

        //increment and swap
        writeHeader++;
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(0);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(1);

        writeHeader++;
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(0);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(2);

        //swap
        writeHeader = QueueBufferNS.SwapAndResetWriteHeader(writeHeader);
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(1);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(0);

        //increment and swap
        writeHeader++;
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(1);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(1);

        writeHeader++;
        QueueBufferNS.SelectBuffer(writeHeader).Should().Be(1);
        QueueBufferNS.SelectIndex(writeHeader).Should().Be(2);
    }

    [Fact]
    public void ReadBufferSpanIsSizeOfItemCount()
    {
        //Arrange
        var queue = new QueueBufferNS<string>();
        //Act
        queue.TryAdd("first").Should().BeTrue();
        queue.TryAdd("second").Should().BeTrue();

        //Assert
        using var readHandle = queue.ReadBuffer();
        var       items      = readHandle.Data;
        items.Length.Should().Be(2);
    }

    [Fact]
    public void ReadsAddedItem()
    {
        //Arrange
        var queue = new QueueBufferNS<string>();
        //Act
        queue.TryAdd("first").Should().BeTrue();

        //Assert
        using var readHandle = queue.ReadBuffer();
        var       items      = readHandle.Data;
        items.Length.Should().Be(1);
        items[0].Should().Be("first");
    }

    [Fact]
    public void AddsAndReadsInOrder()
    {
        //Arrange
        var queue = new QueueBufferNS<string>();
        //Act
        queue.TryAdd("first").Should().BeTrue();
        queue.TryAdd("second").Should().BeTrue();

        //Assert
        using var readHandle = queue.ReadBuffer();
        var       items      = readHandle.Data;

        items[0].Should().Be("first");
        items[1].Should().Be("second");
    }

    [Fact]
    public void TryAddReturnsFalseWhenFull()
    {
        //Arrange
        var queue = new QueueBufferNS<string>(1);
        queue.TryAdd("first").Should().BeTrue();

        //Act & Assert
        queue.TryAdd("second").Should().BeFalse();
    }

    [Fact]
    public void CanAddToWhenReading()
    {
        //Arrange
        var queue = new QueueBufferNS<string>(2);
        queue.TryAdd("first").Should().BeTrue();

        using var readHandle = queue.ReadBuffer();

        //Act & Assert
        queue.TryAdd("second").Should().BeTrue();
    }

    [Fact]
    public void OnlyOneConsumer()
    {
        //Arrange
        using var queue = new QueueBufferNS<string>(1);
        queue.TryAdd("first").Should().BeTrue();
        using var readHandleOne = queue.ReadBuffer();

        //Act & Assert
        Assert.Throws<InvalidOperationException>(() => queue.ReadBuffer());
    }

    [Fact]
    public void CanDisposeWhenNotReading()
    {
        //Arrange
        var queue = new QueueBufferNS<string>(2);
        queue.TryAdd("first").Should().BeTrue();

        //Act & Assert
        //  no exceptions
        queue.Dispose();
    }

    [Fact]
    public void MultipleProducersSingleConsumerCheckAllData()
    {
        //Arrange
        using var       queue                 = new QueueBufferNS<string>();
        HashSet<string> uniqueItemsToValidate = new HashSet<string>();

        int itemsPerProducer = 512;

        var writeTaskOne = new Task(() =>
                                    {
                                        for (int i = 0; i < itemsPerProducer; i++)
                                        {
                                            queue.TryAdd("one-" + i).Should().BeTrue();
                                        }
                                    }
                                   );

        var writeTaskTwo = new Task(() =>
                                    {
                                        for (int i = 0; i < itemsPerProducer; i++)
                                        {
                                            queue.TryAdd("two-" + i).Should().BeTrue();
                                        }
                                    }
                                   );

        //Act
        writeTaskOne.Start();
        writeTaskTwo.Start();

        //  read while the writers are writing
        while (!writeTaskOne.IsCompleted || !writeTaskTwo.IsCompleted)
        {
            ReadAvailableItems();
        }

        writeTaskOne.Wait();
        writeTaskTwo.Wait();

        // they are done
        //  final read
        ReadAvailableItems();

        //Assert
        uniqueItemsToValidate.Count.Should().Be(1024);

        void ReadAvailableItems()
        {
            using var readHandle = queue.ReadBuffer();
            var       items      = readHandle.Data;
            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i];
                uniqueItemsToValidate.Add(item);
            }
        }
    }

    [Theory]
    [InlineData(4)]
    [InlineData(16)]
    public void ManyProducersLoseAndDuplicateNothing(int producers)
    {
        //Arrange
        const int       itemsPerProducer = 512;
        using var       queue            = new QueueBufferNS<string>(producers * itemsPerProducer);
        HashSet<string> seen             = new HashSet<string>();
        var             writeTasks       = new Task[producers];

        for (var p = 0; p < producers; p++)
        {
            var producer = p;

            writeTasks[p] = new Task(() =>
                                     {
                                         for (var i = 0; i < itemsPerProducer; i++)
                                         {
                                             while (!queue.TryAdd(producer + "-" + i))
                                             {
                                                 Thread.SpinWait(1);
                                             }
                                         }
                                     });
        }

        //Act
        foreach (var task in writeTasks)
        {
            task.Start();
        }

        while (Array.Exists(writeTasks, t => !t.IsCompleted))
        {
            ReadAvailableItems();
        }

        Task.WaitAll(writeTasks);
        ReadAvailableItems();

        //Assert
        seen.Count.Should().Be(producers * itemsPerProducer);

        void ReadAvailableItems()
        {
            using var readHandle = queue.ReadBuffer();
            var       items      = readHandle.Data;
            for (var i = 0; i < items.Length; i++)
            {
                seen.Add(items[i]).Should().BeTrue("no item may be read twice");
            }
        }
    }
}
