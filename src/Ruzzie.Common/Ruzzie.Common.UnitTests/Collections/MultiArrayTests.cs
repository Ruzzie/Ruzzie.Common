using System;
using System.Buffers;
using FluentAssertions;
using Ruzzie.Common.Collections;
using Xunit;

namespace Ruzzie.Common.UnitTests.Collections;

using Id = System.Int32;

public class MultiArrayTests
{
    [Fact]
    public void Blah()
    {
        //Arrange
        var data     = new ExampleData(new Position(10, 454), new Hitpoints(5), new Level(3));
        int capacity = Int16.MaxValue;
        //var fastStorage =


        Id id = 13;
        //Act

        /*fastStorage.Insert(id, new Position(1, 434));
        fastStorage.Get<Position>(id);*/

        /*foreach (StorageValue<Position> posValue in fastStorage.GetAll<Position>())
        {
        }*/

        unsafe
        {
            int xz = sizeof(Hitpoints);

            xz.Should().Be(3);
        }

        //Assert
    }

    readonly ref struct StorageValue<T>
    {
        public readonly Id Id;
        public readonly T  Value;

        public StorageValue(Id id, T value)
        {
            Id    = id;
            Value = value;
        }
    }

    readonly struct Hitpoints
    {
        public readonly int Value;

        public Hitpoints(int value)
        {
            Value = value;
        }
    }

    readonly struct Level
    {
        public readonly int Value;

        public Level(int value)
        {
            Value = value;
        }
    }

    readonly record struct ExampleData(Position Position, Hitpoints Hitpoints, Level Level)
    {
        public readonly Position  Position  = Position;
        public readonly Hitpoints Hitpoints = Hitpoints;
        public readonly Level     Level     = Level;
    }

    public readonly struct Henk
    {
        public readonly int Hitpoints;
        public readonly int Level;

        public Henk(int hitpoints, int level)
        {
            Hitpoints = hitpoints;
            Level     = level;
        }
    }

    public readonly record struct Position(int X, int Y)
    {
        public readonly int X = X;
        public readonly int Y = Y;
    }

    public struct MultiArrayExample
    {
    }


    public struct DisruptorBuffer<T>
    {
        public WriteTicket RequestWrite()
        {
            return new WriteTicket();
        }

        public bool Write(WriteTicket writeTicket)
        {
            return true;
        }


        public readonly ref struct WriteTicket
        {

        }
    }
}