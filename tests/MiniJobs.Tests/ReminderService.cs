using System;
using System.Collections.Generic;
using System.Text;

namespace MiniJobs.Tests
{
    public class ReminderService
    {
        public List<int> SentBookingIds { get; } = [];
       
          public Task SendReminder(int bookingId)
        {
            SentBookingIds.Add(bookingId);
            return Task.CompletedTask;
        }
    }
}
