using OkumaListem.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHostedService<EventConsumer>();

builder.Build().Run();
