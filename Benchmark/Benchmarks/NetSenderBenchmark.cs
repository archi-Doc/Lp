// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Net;
using Arc.Collections;
using BenchmarkDotNet.Attributes;

namespace Benchmark;

/// <summary>
/// Compares <see cref="Queue{T}"/> and <see cref="ConcurrentQueue{T}"/> as the queue of the packets to be sent.
/// </summary>
[Config(typeof(BenchmarkConfig))]
public class NetSenderBenchmark
{
    /// <summary>
    /// A packet in the queue: its destination and its buffer.
    /// </summary>
    public readonly struct Item
    {
        public Item(IPEndPoint endPoint, BytePool.RentedMemory toBeShared)
        {
            this.EndPoint = endPoint;
            this.MemoryOwner = toBeShared;
        }

        public readonly IPEndPoint EndPoint;

        public readonly BytePool.RentedMemory MemoryOwner;
    }

    private IPEndPoint endPoint;
    private BytePool.RentedMemory memoryOwner;
    private Queue<Item> items = new();
    private ConcurrentQueue<Item> items2 = new();

    public NetSenderBenchmark()
    {
        this.endPoint = new(IPAddress.Loopback, 1234);
        this.memoryOwner = BytePool.RentedMemory.CreateFrom(new byte[100]);
    }

    [GlobalSetup]
    public void Setup()
    {
    }

    [GlobalCleanup]
    public void Cleanup()
    {
    }

    [Benchmark]
    public Item TestQueue()
    {
        this.items.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items.Dequeue();
        this.items.Dequeue();
        this.items.Dequeue();
        this.items.Dequeue();
        return this.items.Dequeue();
    }

    [Benchmark]
    public Item TestConcurrentQueue()
    {
        this.items2.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items2.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items2.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items2.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items2.Enqueue(new(this.endPoint, this.memoryOwner));
        this.items2.TryDequeue(out var item);
        this.items2.TryDequeue(out item);
        this.items2.TryDequeue(out item);
        this.items2.TryDequeue(out item);
        this.items2.TryDequeue(out item);
        return item;
    }
}
