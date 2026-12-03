using MiniJobs;

var options = new JobProcessorOptions { WorkerCount = 4 };
Console.WriteLine(options.WorkerCount);
Console.WriteLine(options.QueueCapacity);


