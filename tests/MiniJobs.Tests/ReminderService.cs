using System;
using System.Collections.Generic;
using System.Text;

namespace MiniJobs.Tests
{
    public class ReminderService
    {
        public List<int> SentBookingIds { get; } = [];

        public TaskCompletionSource SlowReminderStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
          public Task SendReminder(int bookingId)
        {
            SentBookingIds.Add(bookingId);
            return Task.CompletedTask;
        }

        public async Task SendSlowReminder(int bookingId, CancellationToken cancellationToken)
        {
            SlowReminderStarted.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken); //waits forever, unless cancelled
        }
    }
}
