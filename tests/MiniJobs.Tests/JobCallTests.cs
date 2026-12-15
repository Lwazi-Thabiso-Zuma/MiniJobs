using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace MiniJobs.Tests
{
    public class JobCallTests
    {
        [Fact]
        public void From_reads_the_class_method_and_arguments()
        {
            //arrange: a normal local variable, like real code
            var bookingId = 42;

            //Act: describe the call, without running it 
            var call = JobCall.From<ReminderService>(s => s.SendReminder(bookingId));

            //Assert: the description holds plain, saveable values
            Assert.Equal(typeof(ReminderService).AssemblyQualifiedName, call.TypeName);
            Assert.Equal("SendReminder", call.MethodName);
            Assert.Equal(new[] { "42" }, call.Arguments);
        }

        [Fact]
        public void From_From_rejects_a_lambda_that_is_not_a_method_call()
        {
            Assert.Throws<ArgumentException>(
         () => JobCall.From<ReminderService>(s => Task.CompletedTask));
        }

        [Fact]
        public void From_rejects_a_method_call_that_is_not_on_the_service()
        {
            Assert.Throws<ArgumentException>(
                () => JobCall.From<ReminderService>(s => Task.Delay(100)));
        }

        [Fact]
        public async Task InvokeAsync_calls_the_method_on_a_service_from_dependency_injection()
        {
            //Arrange: a DI container that knows how to provide a ReminderService
            var reminders = new ReminderService();
            using var services = new ServiceCollection()
                .AddSingleton(reminders)
                .BuildServiceProvider();

            var call = JobCall.From<ReminderService>(s => s.SendReminder(42));

            //Act: turn the data back into a real call 
            await call.InvokeAsync(services);

            //Assert: SendReminder(42) really ran
            Assert.Equal(new[] { 42 }, reminders.SentBookingIds);
        }

    }
    }

