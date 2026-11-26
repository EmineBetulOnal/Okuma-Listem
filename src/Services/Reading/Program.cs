using Dapper;
using OkumaListem.Reading;
using OkumaListem.Reading.Endpoints;
using OkumaListem.Shared;

// SQL sütunları (kitap_id) C# özelliklerine (KitapId) eşlenir.
DefaultTypeMap.MatchNamesWithUnderscores = true;
SqlMapper.AddTypeHandler(new DateOnlyHandler());

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();

var app = builder.Build();
app.MapOkumaDefaults();

var api = app.MapGroup("/api/reading");

// İskelet uç noktası: servisin ayakta ve ortak DB'ye bağlı olduğunu gösterir.
api.MapGet("/ping", async (Db db, CancellationToken ct) =>
{
    await using var conn = await db.OpenAsync(ct);
    var dbTime = await conn.ExecuteScalarAsync<DateTime>("SELECT now()");
    return Results.Ok(new { service = "reading", dbTime });
});

// Okuyucu uç noktaları: oturum gerekir (bkz. Endpoints/Oturum.cs).
var okuyucu = api.MapGroup("").AddEndpointFilter(Oturum.Filtre);
okuyucu.MapKutuphane();
okuyucu.MapReviewlar();
okuyucu.MapListeler();

app.Run();
