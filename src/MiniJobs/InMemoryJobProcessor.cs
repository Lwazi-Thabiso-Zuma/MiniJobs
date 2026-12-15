using System.Collections.Concurrent;
using System.Linq.Expressions;                                                       // ← NEW
using System.Threading.Channels;

namespace MiniJobs;

public sealed class InMemoryJobProcessor
{
    private sealed record QueuedJob(JobId Id, Func<CancellationToken, Task> Work);

    private readonly Channel<QueuedJob> _queue;
    private readonly int _workerCount;
    private readonly int _maxAttempts;
    private readonly TimeSpan _retryBaseDelay;
    private readonly IServiceProvider? _services;                                    // ← NEW
    private readonly CancellationTokenSource _shutdown = new();
    private readonly ConcurrentQueue<FailedJob> _deadLetters = new();
    private Task[] _workers = [];

    public InMemoryJobProcessor(JobProcessorOptions? options = null, IServiceProvider? services = null)   // ← CHANGED
    {
        options ??= new JobProcessorOptions();

        ArgumentOutOfRangeException.ThrowIfLessThan(options.WorkerCount, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.QueueCapacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.RetryBaseDelay, TimeSpan.Zero);

        _workerCount = options.WorkerCount;
        _maxAttempts = options.MaxAttempts;
        _retryBaseDelay = options.RetryBaseDelay;
        _services = services;                                                        // ← NEW
        _queue = Channel.CreateBounded<QueuedJob>(options.QueueCapacity);
    }

    public IReadOnlyCollection<FailedJob> DeadLetters => _deadLetters.ToArray();

    public void Start()
    {
        _workers = new Task[_workerCount];
        for (var i = 0; i < _workerCount; i++)
        {
            _workers[i] = Task.Run(RunWorkerAsync);
        }
    }

    public async ValueTask<JobId> EnqueueAsync(
        Func<CancellationToken, Task> work,
        CancellationToken cancellationToken = default)
    {
        var job = new QueuedJob(JobId.New(), work);

        try
        {
            await _queue.Writer.WriteAsync(job, cancellationToken);
        }
        catch (ChannelClosedException)
        {
            throw new InvalidOperationException("The processor has been stopped.");
        }

        return job.Id;
    }

    public ValueTask<JobId> EnqueueAsync<T>(                                         // ← NEW
        Expression<Func<T, Task>> call,
        CancellationToken cancellationToken = default)
    {
        var services = _services
             ?? throw new InvalidOperationException("To enqueue service calls, pass an IServiceProvider to the InMemoryJobProcessor constructor.");

        var jobCall = JobCall.From(call);                                              // code → data, NOW

        return EnqueueAsync(ct => jobCall.InvokeAsync(services, ct), cancellationToken);   // later: data → code
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        _queue.Writer.Complete();

        using var registration = cancellationToken.Register(() => _shutdown.Cancel());

        await Task.WhenAll(_workers);
    }

    private async Task RunWorkerAsync()
    {
        var token = _shutdown.Token;

        await foreach (var job in _queue.Reader.ReadAllAsync())
        {
            if (token.IsCancellationRequested)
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
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (attempt == _maxAttempts)
                {
                    _deadLetters.Enqueue(new FailedJob(job.Id, attempt, ex));
                    return;
                }
            }

            try
            {
                await Task.Delay(GetRetryDelay(attempt), token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private TimeSpan GetRetryDelay(int attempt)
    {
        var backoff = _retryBaseDelay * Math.Pow(2, attempt - 1);
        var jitter = 1 + Random.Shared.NextDouble() * 0.2;
        return backoff * jitter;
    }
}