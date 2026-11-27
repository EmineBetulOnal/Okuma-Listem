using Dapper;
using OkumaListem.Reading;
using OkumaListem.Reading.Endpoints;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;

DapperAyarlari.Uygula();

var builder = WebApplication.CreateBuilder(args);
builder.AddOkumaDefaults();
// Olaylar (#15): transaction içinde olay kutusuna yazılır, aktarıcı RabbitMQ'ya yayınlar.
builder.AddOkumaOlaylari();
// Transaction senaryoları (#13). Hata noktası production'da boştur; testler kendi enjektörünü verir.
builder.Services.AddSingleton<IHataNoktasi>(HataNoktasiYok.Ornek);
builder.Services.AddSingleton<OkumaIslemleri>();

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
okuyucu.MapOneriler();

// Yönetici uç noktaları: Review Moderasyonu (#13).
var yonetici = api.MapGroup("").AddEndpointFilter(Oturum.YoneticiFiltre);
yonetici.MapModerasyon();
yonetici.MapOneriYonetimi();

app.Run();
