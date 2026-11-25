// API Gateway: tüm /api/* istekleri buradan ilgili servise yönlendirilir.
// JWT doğrulama #3 (identity-gateway) issue'sunda eklenecek.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddHealthChecks();

var app = builder.Build();

app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");
app.MapReverseProxy();

app.Run();
