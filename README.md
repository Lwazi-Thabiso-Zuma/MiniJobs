\# MiniJobs



A background job runner built from scratch in C#, test-first. Jobs go into a bounded in-memory queue and are run by a fixed pool of workers, with backpressure, crash isolation and graceful shutdown with a deadline.



Built to practise the parts of C# that everyday CRUD apps rarely need: async/await, concurrency, cancellation and testing code that runs on other threads.



\## Features (milestone 1)



\- \*\*Bounded queue with backpressure.\*\* When the queue is full, `EnqueueAsync` waits (without blocking a thread) until there's space, so a fast producer can't exhaust memory.

\- \*\*Fixed worker pool.\*\* Never more than `WorkerCount` jobs run at once, which matters when jobs call rate-limited APIs.

\- \*\*Crash isolation.\*\* A job that throws doesn't take its worker down with it.

\- \*\*Graceful shutdown.\*\* `StopAsync` stops accepting new jobs and finishes everything already queued.

\- \*\*Shutdown deadline.\*\* If the deadline passes, running jobs are cancelled through their `CancellationToken`, and queued jobs that haven't started are skipped.

\- \*\*Clear errors.\*\* Invalid settings are rejected immediately, and adding a job after shutdown throws an `InvalidOperationException` instead of leaking internal channel exceptions.

\- \*\*Strongly typed job IDs.\*\* `JobId` wraps a time-ordered version 7 GUID, so a job ID can't be mixed up with any other kind of ID.



\## Usage



```csharp

var processor = new InMemoryJobProcessor(new JobProcessorOptions

{

&#x20;   WorkerCount = 4,      // max jobs running at once

&#x20;   QueueCapacity = 100,  // max jobs waiting before EnqueueAsync waits

});

processor.Start();



JobId id = await processor.EnqueueAsync(async ct =>

{

&#x20;   await SendReminderAsync(customer, ct);   // pass the token on so the job can be cancelled

});



// Finish queued work, but give up after 10 seconds

using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));

await processor.StopAsync(deadline.Token);

```



\## Design decisions



| Question | Decision | Trade-off |

|---|---|---|

| What is a job? | Code: `Func<CancellationToken, Task>` | Flexible, but lives only in memory and is lost if the app crashes |

| Jobs arrive faster than they run? | The caller waits (backpressure) | Memory stays bounded, but producers slow down |

| Shutting down with work left? | Finish within a deadline, then cancel | The app can't hang forever, but jobs must honour their token |

| How many run at once? | A fixed number set by the user | Only the user knows what the work and external APIs can handle |

| What does `EnqueueAsync` return? | A `JobId`, immediately | Jobs can be tracked later without waiting for them to finish |



\## Tests



Written test-first (red → green → refactor). Every concurrency test was also checked by deliberately breaking the code and confirming the test failed, so none of them pass by accident.



Covered behaviours:

\- Invalid `WorkerCount` and `QueueCapacity` values are rejected

\- An enqueued job runs after `Start`

\- A failing job doesn't stop its worker

\- `StopAsync` finishes queued jobs

\- Adding a job after stopping is rejected

\- 10,000 jobs across 8 workers each run exactly once, with unique IDs

\- Never more jobs run at once than `WorkerCount`

\- A full queue makes `EnqueueAsync` wait

\- A shutdown deadline cancels running jobs and skips queued ones



\## Running it



Requires the \[.NET 10 SDK](https://dotnet.microsoft.com/download).



```bash

dotnet build

dotnet test

dotnet run --project samples/MiniJobs.Playground

```



\## Project structure



```

src/MiniJobs/                 the library

tests/MiniJobs.Tests/         xUnit tests

samples/MiniJobs.Playground/  console app for watching it run

```



\## Known limitations



These are deliberate for now and planned for later milestones:

\- Jobs live in memory only, so a crash loses anything still queued.

\- Failed jobs are swallowed silently, with no record of what failed or why.

\- Calling `Start` or `StopAsync` more than once isn't guarded yet.



\## Roadmap



\- \[x] \*\*Milestone 1:\*\* in-memory queue, worker pool, graceful shutdown

\- \[ ] \*\*Milestone 2:\*\* retries with exponential backoff, failure tracking, dead-letter list

\- \[ ] \*\*Milestone 3:\*\* `Enqueue<T>(x => x.Method(args))` using expression trees

\- \[ ] \*\*Milestone 4:\*\* persistence in SQLite (raw `Microsoft.Data.Sqlite`)

\- \[ ] \*\*Milestone 5:\*\* delayed and recurring (cron) jobs

\- \[ ] \*\*Milestone 6:\*\* `IHostedService` hosting and a minimal-API dashboard



\## What I learned



\- \*\*`using` + `return` can break async code.\*\* My `StopAsync` returned `Task.WhenAll(...)` instead of awaiting it, so the `using` block cleaned up the cancellation link before the deadline could fire, and shutdown hung forever. If a method has `using` or `try/finally`, await the task instead of returning it.

\- \*\*`count++` isn't safe across threads.\*\* It's three steps (read, add, write), so two workers can both read 5 and both write 6, which loses an update. `Interlocked.Increment` does it as one atomic step.

\- \*\*Never trust a test you haven't seen fail.\*\* Several of my concurrency tests passed on the first run, so I sabotaged the code on purpose (duplicating jobs, adding an extra worker, removing the queue limit) to prove each test would actually catch that bug.

\- \*\*Lambdas capture variables, not values.\*\* Inside a `for` loop, jobs that ran later all saw the loop's latest `i`. Copying it into a new variable each round (`var index = i;`) fixed it.

\- \*\*Cancellation in .NET is cooperative.\*\* You can't force-stop a running task. You can only signal it through a `CancellationToken`, and the job has to pass that token on to whatever it awaits.

\- \*\*Don't leak implementation details through exceptions.\*\* I catch the internal `ChannelClosedException` and throw an `InvalidOperationException` instead, so users of the library don't depend on how the queue is built inside.

