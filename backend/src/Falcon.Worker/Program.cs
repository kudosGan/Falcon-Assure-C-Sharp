using Falcon.Data;
using Falcon.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(AppSettings.Load(builder.Environment.ContentRootPath));
builder.Services.AddHostedService<HeartbeatWorker>();
builder.Build().Run();
