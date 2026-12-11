using System;
namespace MiniJobs;

public sealed class JobProcessorOptions
{
    public int WorkerCount { get; init; } = Environment.ProcessorCount;

    public int QueueCapacity { get; init; } = 1_000;

    public int MaxAttempts { get; init; } = 3;

    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(1);
}


