using MiniJobs;

var a = JobId.New();
var b = JobId.New();

Console.WriteLine(a);
Console.WriteLine(b);
Console.WriteLine(a == b);
Console.WriteLine(a== new JobId(a.Value));