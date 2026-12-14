using System;
using System.Collections.Generic;
using System.Text;

namespace MiniJobs
{
    public sealed record FailedJob(JobId Id, int Attempts, Exception LastError)
    {

    }
}
