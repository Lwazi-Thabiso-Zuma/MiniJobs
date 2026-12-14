using System.Threading.Channels;
using System.Collections.Concurrent;
namespace MiniJobs;

public sealed class InMemoryJobProcessor
{
   private sealed record QueuedJob(JobId Id, Func<CancellationToken, Task> Work);

    private readonly Channel<QueuedJob> _queue;
    private readonly int _workerCount;
    private readonly int _maxAttempts;
    private readonly CancellationTokenSource _shutdown = new();

    private readonly ConcurrentQueue<FailedJob> _deadLetters = new();
    private Task[] _workers = [];
    public InMemoryJobProcessor(JobProcessorOptions? options = null)
    {

        options ??= new JobProcessorOptions();

        ArgumentOutOfRangeException.ThrowIfLessThan(options.WorkerCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.QueueCapacity, 1);

        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RetryBaseDelay, TimeSpan.Zero);

        _workerCount = options.WorkerCount;
        _maxAttempts = options.MaxAttempts;
        _queue = Channel.CreateBounded<QueuedJob>(options.QueueCapacity); }

        public IReadOnlyCollection<FailedJob> DeadLetters => _deadLetters.ToArray();
    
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
        var job = new QueuedJob(JobId.New(), work);
        try
        {await _queue.Writer.WriteAsync(job, cancellationToken);
        
        }
        catch(ChannelClosedException)
        {
            throw new InvalidOperationException("The job processor is not accepting new jobs. It may have been stopped.");
        }
        return job.Id;
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
       _queue.Writer.Complete();  //1. close the entrance: no new jobs 

        using var registration = cancellationToken.Register(() => _shutdown.Cancel()); //2. if the caller cancels, we will cancel our shutdown token
        
        await Task.WhenAll(_workers);//4. wait until every worker has finished and gone home
    }

    private async Task RunWorkerAsync()
    {
        var token = _shutdown.Token;

        await foreach (var job in _queue.Reader.ReadAllAsync())
        {
            if(token.IsCancellationRequested)
            {
                continue;

            }
          

                await RunWithRetriesAsync(job, token);

            }
            
        }

    private async Task RunWithRetriesAsync(QueuedJob job, CancellationToken token)
    {
        for (var attempt = 1; attempt <= _maxAttempts; attempt++)
        {
            try
            {
                await job.Work(token);
                return;
            }
            catch (Exception ex)
            {
                if (attempt == _maxAttempts)
                {
                    _deadLetters.Enqueue(new FailedJob(job.Id, attempt, ex));
                }
              
            }
        }
    }
    }
// the class's closing brace comes after the method
