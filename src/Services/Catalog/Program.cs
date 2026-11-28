using Dapper;
using OkumaListem.Catalog;
using OkumaListem.Catalog.Endpoints;
using OkumaListem.Shared;

// Sütun adları (kitap_id) C# adlarına (KitapId) eşlenir.
DefaultTypeMap.MatchNamesWithUnderscores = true;

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();

var app = builder.Build();
app.MapOkumaDefaults();

var api = app.MapGroup("/api/catalog");

// İskelet uç noktası: servisin ayakta ve ortak DB'ye bağlı olduğunu gösterir.
api.MapGet("/ping", async (Db db, CancellationToken ct) =>
{
    await using var conn = await db.OpenAsync(ct);
    var dbTime = await conn.ExecuteScalarAsync<DateTime>("SELECT now()");
    return Results.Ok(new { service = "catalog", dbTime });
});

// Kitap Ara, Kitap Detayı: oturum açmış her kullanıcı (okuyucu ve yönetici).
api.MapGroup("").RequireAuthorization().AddEndpointFilter(Oturum.Filtre).MapKatalog();

// Katalog Yönetimi (#9) ve İstatistik Raporları (#10): yalnızca yönetici (rol veritabanından okunur).
api.MapGroup("").RequireAuthorization().AddEndpointFilter(Oturum.YoneticiFiltre)
    .MapKatalogYonetimi()
    .MapIstatistik();

app.Run();
