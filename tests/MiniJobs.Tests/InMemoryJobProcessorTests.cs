using System;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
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
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1, MaxAttempts = 1 });   // ← CHANGED
		var nextJobRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);           // ← tidied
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

	[Fact]
	public async Task Never_runs_more_jobs_at_once_than_WorkerCount()
	{
		//Arrange 
		const int workerCount = 4;
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = workerCount });
		processor.Start();
		var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var allWorkersBusy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var running = 0;

		//Act 1: guve every worker a job that waits at the gate 
		for (var i = 0; i < workerCount; i++)
		{
			await processor.EnqueueAsync(async _ =>
			{
				Interlocked.Increment(ref running);
				if (running == workerCount)
				{
					allWorkersBusy.SetResult();
				}
				await gate.Task;

			});
		}
		//Assert 1: all 4 started, so they really run at the same time 
		await allWorkersBusy.Task.WaitAsync(TimeSpan.FromSeconds(5));

		//Act 2: one extra job while every worker is busy 
		var extraStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		await processor.EnqueueAsync(_ =>
		{
			extraStarted.SetResult();
			return Task.CompletedTask;
		});
		await Task.Delay(300);

		// Assert 2: the extra job must Not have started yet 
		Assert.False(extraStarted.Task.IsCompleted, "The extra job started while all workers were busy");

		//Act 3: open the gate 
		gate.SetResult();

		//Assert 3: now a worker is free, so the extra job runs
		await extraStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public async Task EnqueuedAsync_waits_while_the_queue_is_full()
	{
		//arrange: room for 2 jobs, and Not started, so nothing takes jobs out
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1, QueueCapacity = 2 });
		await processor.EnqueueAsync(_ => Task.CompletedTask);
		await processor.EnqueueAsync(_ => Task.CompletedTask);

		//Act 1: a third job, but the queue is full 
		var third = processor.EnqueueAsync(_ => Task.CompletedTask).AsTask();
		await Task.Delay(200);

		//assert 1: its still waiting for space 
		Assert.False(third.IsCompleted, "The queue was full, so EnqueueAsync should still be waiting.");

		// Act 2: Start the workers, which  take jobs out and make space
		processor.Start();

		// Assert 2: now the third job gets in
		await third.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public async Task Shutdown_deadline_cancels_running_jobs_queued_ones()
	{
		//Arrange: one worker,busy with a job that would run forever on its own
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1 });
		processor.Start();
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var sawCancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var queuedJobRan = false;

		await processor.EnqueueAsync(async ct =>
		{
			started.SetResult();
			try
			{
				await Task.Delay(Timeout.Infinite, ct);
			}
			catch (OperationCanceledException)
			{
				sawCancellation.SetResult();
				throw;
			}
		});
		// A second job, stuck in the queue behind the first
		await processor.EnqueueAsync(ct =>
		{
			queuedJobRan = true;
			return Task.CompletedTask;
		});
		await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

		//Act: stop, with a 200 ms deadline 

		using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
		await processor.StopAsync(deadline.Token).WaitAsync(TimeSpan.FromSeconds(5));

		//Assert
		Assert.True(sawCancellation.Task.IsCompleted, "The running job should have seen the cancellation token.");
		Assert.False(queuedJobRan, "The queued job should not have run, because the processor was stopped before it could start.");
		Assert.Empty(processor.DeadLetters);//Cancelled jobs are NOT failures
	}

	[Fact]
	public void Constructor_rejects_zero_max_attempts()
	{
		//Arrange 
		var options = new JobProcessorOptions { MaxAttempts = 0 };

		//Act + Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new InMemoryJobProcessor(options));
	}

	[Fact]
	public void Contructor_rejects_negative_retry_base_delay()
	{
		//Arrange 
		var options = new JobProcessorOptions { RetryBaseDelay = TimeSpan.FromSeconds(-1) };
		//Act + Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => new InMemoryJobProcessor(options));
	}
	[Fact]
	public async Task A_failing_job_is_retried_until_it_succeeds()
	{
		//Arrange: up to 3 attempts. no waiting in between 
		var processor = new InMemoryJobProcessor(new JobProcessorOptions
		{
			WorkerCount = 1,
			MaxAttempts = 3,
			RetryBaseDelay = TimeSpan.Zero


		});
		processor.Start();
		var attempts = 0;
		var succeeded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		//Act: a job that fails the first 2 times, then works
		await processor.EnqueueAsync(_ =>
		{
			attempts++;
			if (attempts < 3)
			{
				throw new InvalidOperationException("boom");

			}

			succeeded.SetResult();
			return Task.CompletedTask;
		});

		//Assert: it eventually succeeded, on exaclty the 3rd attempt
		await succeeded.Task.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.Equal(3, attempts);
	}

	[Fact]
	public async Task A_job_that_always_fails_ends_up_in_Deadletters()
	{
		//Arrange 
		var processor = new InMemoryJobProcessor(new JobProcessorOptions
		{
			WorkerCount = 1,
			MaxAttempts = 3,
			RetryBaseDelay = TimeSpan.Zero
		});

		processor.Start();
		var attempts = 0;


		//Act: a job that fails every signle time 
		var id = await processor.EnqueueAsync(_ =>
		{
			attempts++;
			throw new InvalidOperationException("WhatsApp is down");
		});
		await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		//Assert
		Assert.Equal(3, attempts);
		var failed = Assert.Single(processor.DeadLetters);
		Assert.Equal(id, failed.Id);
		Assert.Equal(3, failed.Attempts);
		Assert.Equal("WhatsApp is down", failed.LastError.Message);
	}

	[Fact]
	public async Task Waits_between_attempts_grow()
	{
		//Arrange: 3 Attempts, starting with a 100 ms wait
		var processor = new InMemoryJobProcessor(new JobProcessorOptions
		{
			WorkerCount = 1,
			MaxAttempts = 3,
			RetryBaseDelay = TimeSpan.FromMilliseconds(100)
		});
		processor.Start();
		var stopwatch = Stopwatch.StartNew();
		var attemptTimes = new List<TimeSpan>();

		//Act: a job that always fail, recording WHEN Each attempt happened
		await processor.EnqueueAsync(_ =>
		{
			attemptTimes.Add(stopwatch.Elapsed);
			throw new InvalidOperationException("Still down");


		});
		await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		//Assert
		Assert.Equal(3, attemptTimes.Count);
		var firstWait = attemptTimes[1] - attemptTimes[0];
		var secondWait = attemptTimes[2] - attemptTimes[1];
		Assert.True(firstWait >= TimeSpan.FromMilliseconds(90), $"First wait was only {firstWait.TotalMilliseconds:F0} ms");
		Assert.True(secondWait >= TimeSpan.FromMilliseconds(180), $"Second wait was only {secondWait.TotalMilliseconds:F0} ms");
		Assert.True(secondWait > firstWait, "The second wait should be longer than the first");
	}
	[Fact]
	public async Task Shutdown_headline_interrupts_a_retry_wait()
	{
		//Arrange: a failing job with a long wait before its retry
		var processor = new InMemoryJobProcessor(new JobProcessorOptions
		{
			WorkerCount = 1,
			MaxAttempts = 3,
			RetryBaseDelay = TimeSpan.FromSeconds(30)
		});

		processor.Start();
		var firstAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		await processor.EnqueueAsync(_ =>
		{
			firstAttempt.TrySetResult();
			throw new InvalidOperationException("Down");
		});

		await firstAttempt.Task.WaitAsync(TimeSpan.FromSeconds(5));

		//Act + Assert: stop with a 200 ms deadline. It must NOT sit Through the 30s wait.
		using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
		await processor.StopAsync(deadline.Token).WaitAsync(TimeSpan.FromSeconds(5));
	}
	[Fact]
	public async Task EnqueueAsync_runs_a_method_on_a_service_from_dependency_injection()
	{
		// Arrange: a processor that has a DI container
		var reminders = new ReminderService();
		using var services = new ServiceCollection()
			.AddSingleton(reminders)
			.BuildServiceProvider();
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1 }, services);
		processor.Start();
		var bookingId = 42;

		// Act: enqueue a service call, not a Func
		await processor.EnqueueAsync<ReminderService>(s => s.SendReminder(bookingId));
		await processor.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		// Assert: the worker really called SendReminder(42)
		Assert.Equal(new[] { 42 }, reminders.SentBookingIds);
	}
	[Fact]
	public async Task Shutdown_deadline_cancels_a_running_service_job()
	{
		// Arrange
		var reminders = new ReminderService();
		using var services = new ServiceCollection()
			.AddSingleton(reminders)
			.BuildServiceProvider();
		var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 1 }, services);
		processor.Start();

		// Act: start a service job that would hang forever, then stop with a 200 ms deadline
		await processor.EnqueueAsync<ReminderService>(s => s.SendSlowReminder(1, CancellationToken.None));
		await reminders.SlowReminderStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

		using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
		await processor.StopAsync(deadline.Token).WaitAsync(TimeSpan.FromSeconds(5));

		// Assert: it stopped, and stopping isn't treated as a failure
		Assert.Empty(processor.DeadLetters);
	}
}
