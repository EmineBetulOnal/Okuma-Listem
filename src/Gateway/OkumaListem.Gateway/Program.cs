using OkumaListem.Shared;

// API Gateway: tüm /api/* istekleri buradan ilgili servise yönlendirilir.
// JWT burada doğrulanır: "AuthorizationPolicy": "default" olan route'lar geçerli bir token ister
// (yoksa 401, servise hiç gitmez). Kayıt, giriş ve /ping route'ları "anonymous"dur (appsettings.json).
// Token servislere aynen iletilir; servisler de doğrular ve kimliği "sub" claim'inden okur.
var builder = WebApplication.CreateBuilder(args);

builder.AddOkumaKimlik();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");
app.MapReverseProxy();

app.Run();
