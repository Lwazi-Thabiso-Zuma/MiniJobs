using System.Threading.Channels;
namespace MiniJobs;

public sealed class InMemoryJobProcessor
{
    private readonly Channel<Func<CancellationToken, Task>> _queue;
    private readonly int _workerCount;
    private Task[] _workers = [];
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
        _workers = new Task[_workerCount ];
        for (var i = 0; i < _workerCount ; i++)
        {
            _workers[i] = Task.Run(RunWorkerAsync);

        }
    }

    public async ValueTask<JobId> EnqueueAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        try
        {await _queue.Writer.WriteAsync(work, cancellationToken);
        
        }
        catch(ChannelClosedException)
        {
            throw new InvalidOperationException("The job processor is not accepting new jobs. It may have been stopped.");
        }
        return JobId.New();
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
       _queue.Writer.Complete();  //1. close the entrance: no new jobs 
        return Task.WhenAll(_workers);//4. wait until every worker has finished and gone home
    }

    private async Task RunWorkerAsync()
    {

        await foreach (var work in _queue.Reader.ReadAllAsync())
        {
            try
            {
                await work(CancellationToken.None);
               

            }
            catch (Exception)
            {
               //The job failed. for now: ignore it and move on to the next job.

            }
        }
    }
}// the class's closing brace comes after the method
