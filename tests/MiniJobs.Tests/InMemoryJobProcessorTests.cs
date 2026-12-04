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
}