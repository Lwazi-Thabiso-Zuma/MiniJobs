using MiniJobs;

var processor = new InMemoryJobProcessor(new JobProcessorOptions { WorkerCount = 4, QueueCapacity = 10 });
processor.Start();

for(var i = 1; i <= 20; i++)
{
    var number = i;
    var id = await processor.EnqueueAsync(async ct =>
    {
    await Task.Delay(Random.Shared.Next(100, 600), ct);
        if(Random.Shared.Next(5) == 0)
        {

            throw new InvalidOperationException($"Job {number} failed.");

        }
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  thread {Environment.CurrentManagedThreadId,2}  sent reminder #{number}");
    });
    Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  queued reminder #{number}  (job {id})");
}

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
await processor.StopAsync(deadline.Token);
Console.WriteLine("All done.");

