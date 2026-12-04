using System;
namespace MiniJobs;
public sealed class InMemoryJobProcessor
{
	public InMemoryJobProcessor(JobProcessorOptions? options = null)
	{

		options ??= new JobProcessorOptions();

		ArgumentOutOfRangeException.ThrowIfLessThan(options.WorkerCount, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.QueueCapacity, 1);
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
