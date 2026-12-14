using MiniJobs;

var processor = new InMemoryJobProcessor(new JobProcessorOptions
{
    WorkerCount = 4,
    QueueCapacity = 10,
    MaxAttempts = 3,
    RetryBaseDelay = TimeSpan.FromMilliseconds(200),
});
processor.Start();

for (var i = 1; i <= 20; i++)
{
    var number = i;
    var attempt = 0;
    await processor.EnqueueAsync(async ct =>
    {
        attempt++;
        await Task.Delay(Random.Shared.Next(100, 400), ct);   // pretend to send a reminder
        if (Random.Shared.Next(2) == 0)                       // 50% chance this attempt fails
        {
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  reminder #{number,2}  attempt {attempt}: FAILED");
            throw new InvalidOperationException($"Reminder #{number} failed on attempt {attempt}");
        }
        Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  reminder #{number,2}  attempt {attempt}: sent");
    });
}

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
await processor.StopAsync(deadline.Token);

Console.WriteLine();
Console.WriteLine($"Dead letters: {processor.DeadLetters.Count}");
foreach (var failed in processor.DeadLetters)
{
    Console.WriteLine($"  job {failed.Id} gave up after {failed.Attempts} attempts: {failed.LastError.Message}");
}