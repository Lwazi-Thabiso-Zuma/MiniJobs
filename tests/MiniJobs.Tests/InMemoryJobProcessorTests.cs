using System;
namespace MiniJobs.Tests;

public class InMemoryJobProcessorTests
{
	[Fact]
	public void Constructor_rejects_zero_workers()
	{
		//Arrage: set up the situation
		var options = new JobProcessorOptions { WorkerCount = 0 };

		//Act + Assert: do the thing, and check what happended
		Assert.Throws<ArgumentOutOfRangeException>(() => new InMemoryJobProcessor(options));
	}

	[Fact]
	public void Constructor_rejects_QueueCapacity()
	{
		//Arrange 
		var options = new JobProcessorOptions { QueueCapacity = 0 };

		//Act + Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new InMemoryJobProcessor(options));


	}

	[Fact]
	public async Task Enqueued_job_runs_after_start()
	{
		//Arrange 
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1 });

		var jobRan = new TaskCompletionSource();

		//Act 
		processor.Start();
		await processor.EnqueueAsync(_ =>
		{
			jobRan.SetResult();
			return Task.CompletedTask;
		});
		//Assert
		await jobRan.Task.WaitAsync(TimeSpan.FromSeconds(5));
	}
	[Fact]
	public async Task A_failing_job_does_not_stop_its_worker()
	{
		// Arrange: only ONE worker, so if it dies, nothing else can run
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1 });
		var nextJobRan = new TaskCompletionSource();
		processor.Start();

		// Act: a job that crashes, then a normal job behind it
		await processor.EnqueueAsync(_ => throw new InvalidOperationException("boom"));
		await processor.EnqueueAsync(_ =>
		{
			nextJobRan.SetResult();
			return Task.CompletedTask;
		});

		// Assert: the second job still ran
		await nextJobRan.Task.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public async Task StopAsync_finishes_queued_jobs()
	{
		//Arrange: 2 workers, 20 jobs that each take a moment
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 2 });
		processor.Start();
		var finished = 0;

		for (var i = 0; i < 20; i++)
		{
			await processor.EnqueueAsync(async ct =>
			{
				await Task.Delay(100);
				Interlocked.Increment(ref finished);
			});
		}

		//Act: stop, and wait for it to finish
		await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		//Assert: every job finished before StopAsync returned
		Assert.Equal(20, finished);
	}

	[Fact]
	public async Task EnqueueAsync_after_stop_throws()
	{
		//Arrange: start, then stop
		var processor = new InMemoryJobProcessor();
		processor.Start();
		await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		//Act + Assert: adding a job now must be rejected
		await Assert.ThrowsAsync<InvalidOperationException>(() => processor.EnqueueAsync(_ => Task.CompletedTask).AsTask());
	}

	[Fact]
	public async Task Every_job_runs_exaclty_once_under_load()
	{
		//Arrange
		const int jobCount = 10_000;
		var runs = new int[jobCount]; // one counter per job
		var ids = new HashSet<JobId>();
		var processor = new InMemoryJobProcessor(new JobProcessorOptions
		{
			WorkerCount = 8

		});
		processor.Start();

        // Act
        for (var i = 0; i < jobCount; i++)
        {
            var index = i;
            ids.Add(await processor.EnqueueAsync(async _ =>
            {
                await Task.Yield();
                Interlocked.Increment(ref runs[index]);
            }));
        }
        await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(30));

        // Assert
        Assert.Equal(jobCount, ids.Count);                    // every JobId was unique
        Assert.All(runs, count => Assert.Equal(1, count));    // every job ran exactly once
    }
}