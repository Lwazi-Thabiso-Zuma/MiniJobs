using System;
namespace MiniJobs;
public sealed class InMemoryJobProcessor
{
	public InMemoryJobProcessor(JobProcessorOptions? options = null)
	{
	
		options ??= new JobProcessorOptions();

        if (options.WorkerCount < 1)
    {
            throw new  ArgumentOutOfRangeException(nameof(options.WorkerCount), "Must be at least 1.");
        }

        if(options.QueueCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options.QueueCapacity), "Must be at least 1.");
        }
    }

	public void Start()
	{
		throw new NotImplementedException();
    }

	public ValueTask<JobId> EnqueueAsync(Func<CancellationToken, ValueTask> work, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

	public Task StopAsync(CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}
