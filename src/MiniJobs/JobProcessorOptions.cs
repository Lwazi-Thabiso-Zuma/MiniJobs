using System;
namespace MiniJobs;

public sealed class JobProcessorOptions
{
    public int WorkerCount { get; init; } = Environment.ProcessorCount;

    public int QueueCapacity { get; init; } = 1_000;

}

