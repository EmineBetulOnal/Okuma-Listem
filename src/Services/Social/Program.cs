using Dapper;
using OkumaListem.Shared;
using OkumaListem.Social;
using OkumaListem.Social.Endpoints;

// Sütun adları (kullanici_id) C# adlarına (KullaniciId) eşlenir.
DefaultTypeMap.MatchNamesWithUnderscores = true;

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();
// Olaylar (#15): takip / ilgi değişiklikleri transaction içinde olay kutusuna yazılır,
// aktarıcı RabbitMQ'ya yayınlar (social.follow.changed, social.interest.changed).
builder.AddOkumaOlaylari();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<SosyalIslemler>();
builder.Services.AddSingleton<SosyalSorgular>();

var app = builder.Build();
app.MapOkumaDefaults();

var api = app.MapGroup("/api/social");

// Servisin ayakta ve ortak DB'ye bağlı olduğunu gösterir.
api.MapGet("/ping", async (Db db, CancellationToken ct) =>
{
    await using var conn = await db.OpenAsync(ct);
    var dbTime = await conn.ExecuteScalarAsync<DateTime>("SELECT now()");
    return Results.Ok(new { service = "social", dbTime });
});

api.MapSosyal();

app.Run();
