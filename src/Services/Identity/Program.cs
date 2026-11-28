using Dapper;
using OkumaListem.Identity;
using OkumaListem.Identity.Endpoints;
using OkumaListem.Shared;

// Sütun adları (kullanici_id) C# adlarına (KullaniciId) eşlenir.
DefaultTypeMap.MatchNamesWithUnderscores = true;

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenUretici>();
builder.Services.AddHostedService<IlkYonetici>();

var app = builder.Build();
app.MapOkumaDefaults();

var api = app.MapGroup("/api/identity");

// Servisin ayakta ve ortak DB'ye bağlı olduğunu gösterir.
api.MapGet("/ping", async (Db db, CancellationToken ct) =>
{
    await using var conn = await db.OpenAsync(ct);
    var dbTime = await conn.ExecuteScalarAsync<DateTime>("SELECT now()");
    return Results.Ok(new { service = "identity", dbTime });
});

api.MapHesapEndpoints();
api.MapYonetimEndpoints();

app.Run();
