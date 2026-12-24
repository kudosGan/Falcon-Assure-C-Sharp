using Falcon.Data;
using Falcon.Worker;

var builder = Host.CreateApplicationBuilder(args);
var settings = AppSettings.Load(builder.Environment.ContentRootPath);

// "dotnet Falcon.Worker.dll --once" runs the daily jobs now and exits.
var once = args.Contains("--once");

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<Mail>();
builder.Services.AddSingleton<DailyJobs>();
if (!once)
{
    builder.Services.AddHostedService<DailyWorker>();
}
var host = builder.Build();
if (once)
{
    Console.WriteLine($"sent {await host.Services.GetRequiredService<DailyJobs>().RunAsync()} reminders");
    return;
}
host.Run();
