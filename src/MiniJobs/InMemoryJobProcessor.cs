using System.Threading.Channels;
namespace MiniJobs;
public sealed class InMemoryJobProcessor
{
	private readonly Channel<Func<CancellationToken, Task>> _queue;
	private readonly int _workerCount;
    public InMemoryJobProcessor(JobProcessorOptions? options = null)
	{

		options ??= new JobProcessorOptions();

		ArgumentOutOfRangeException.ThrowIfLessThan(options.WorkerCount, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.QueueCapacity, 1);

        _workerCount = options.WorkerCount;
        _queue = Channel.CreateBounded<Func<CancellationToken, Task>>(options.QueueCapacity);

    }
	public void Start()
	{
		for (var i = 0; i < _workerCount; i++)
        {
            _ = Task.Run(RunWorkerAsync);
        }
    }

	public async ValueTask<JobId> EnqueueAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
      await _queue.Writer.WriteAsync(work, cancellationToken);
        return JobId.New();
    }

	public Task StopAsync(CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    private async Task RunWorkerAsync()
    {
        await foreach (var work in _queue.Reader.ReadAllAsync())
        {
            await work(CancellationToken.None);
        }
    }
}// the class's closing brace comes after the method
