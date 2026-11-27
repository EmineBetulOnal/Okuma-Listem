using Dapper;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;

namespace OkumaListem.Reading.Endpoints;

/// <summary>Kütüphanem: okuyucunun rafı (okuma_durumu).</summary>
public static class KutuphaneEndpoints
{
    public static readonly string[] Durumlar = ["TBR", "okunuyor", "bitirildi", "DNF"];

    public sealed record RafKaydi
    {
        public int KitapId { get; init; }
        public string Baslik { get; init; } = "";
        public string Durum { get; init; } = "";
        public DateOnly? BaslamaTarihi { get; init; }
        public DateOnly? BitisTarihi { get; init; }
        public DateTime EklenmeTarihi { get; init; }
        public DateTime GuncellemeTarihi { get; init; }
        public short? BenimPuanim { get; init; }
        public decimal? OrtalamaPuan { get; init; }
    }

    /// <param name="Durum">TBR / okunuyor / bitirildi / DNF</param>
    /// <param name="BaslamaTarihi">Verilmezse: mevcut değer korunur; "okunuyor"a geçişte bugün.</param>
    /// <param name="BitisTarihi">Verilmezse: bitirildi/DNF'ye geçişte bugün. Diğer durumlarda her zaman boşaltılır.</param>
    public sealed record RafIstegi(string Durum, DateOnly? BaslamaTarihi, DateOnly? BitisTarihi);

    internal const string RafSelect =
        """
        SELECT od.kitap_id, k.baslik, od.durum, od.baslama_tarihi, od.bitis_tarihi,
               od.eklenme_tarihi, od.guncelleme_tarihi, r.puan AS benim_puanim, k.ortalama_puan
          FROM okuma_durumu od
          JOIN kitap k USING (kitap_id)
          LEFT JOIN review r ON r.kullanici_id = od.kullanici_id AND r.kitap_id = od.kitap_id
        """;

    public static RouteGroupBuilder MapKutuphane(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/kutuphanem").WithTags("Kütüphanem");

        // Raf listesi; ?durum= ile tek rafa filtrelenir. En son değişen en üstte.
        g.MapGet("", async (string? durum, HttpContext http, Db db, CancellationToken ct) =>
        {
            if (durum is not null && !Durumlar.Contains(durum))
                return GecersizDurum();

            await using var conn = await db.OpenAsync(ct);
            var satirlar = await conn.QueryAsync<RafKaydi>(
                RafSelect + """
                 WHERE od.kullanici_id = @me AND (@durum::text IS NULL OR od.durum = @durum)
                 ORDER BY od.guncelleme_tarihi DESC
                """, new { me = http.OkuyucuId(), durum });
            return Results.Ok(satirlar);
        });

        // Raf başına kitap sayısı (filtre sekmeleri için). Boş raflar 0 döner.
        g.MapGet("/ozet", async (HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var sayilar = (await conn.QueryAsync<(string Durum, int Sayi)>(
                "SELECT durum, count(*)::int FROM okuma_durumu WHERE kullanici_id = @me GROUP BY durum",
                new { me = http.OkuyucuId() })).ToDictionary(x => x.Durum, x => x.Sayi);
            return Results.Ok(Durumlar.ToDictionary(d => d, d => sayilar.GetValueOrDefault(d)));
        });

        // Tek kitabın raf durumu (kitap detay sayfası için). Rafta değilse 404.
        g.MapGet("/{kitapId:int}", async (int kitapId, HttpContext http, Db db, CancellationToken ct) =>
        {
            await using var conn = await db.OpenAsync(ct);
            var kayit = await conn.QuerySingleOrDefaultAsync<RafKaydi>(
                RafSelect + " WHERE od.kullanici_id = @me AND od.kitap_id = @kitapId",
                new { me = http.OkuyucuId(), kitapId });
            return kayit is null ? RaftaYok() : Results.Ok(kayit);
        });

        // Rafa ekle veya durumu değiştir (upsert). Durum değiştiyse reading.status.changed (#15).
        g.MapPut("/{kitapId:int}", async (int kitapId, RafIstegi istek, HttpContext http, OkumaIslemleri islem,
                                          Db db, CancellationToken ct) =>
        {
            if (!Durumlar.Contains(istek.Durum))
                return GecersizDurum();

            var me = http.OkuyucuId();
            await islem.RafaKoyAsync(me, kitapId, istek.Durum, istek.BaslamaTarihi, istek.BitisTarihi, ct);

            await using var conn = await db.OpenAsync(ct);
            var kayit = await conn.QuerySingleAsync<RafKaydi>(
                RafSelect + " WHERE od.kullanici_id = @me AND od.kitap_id = @kitapId", new { me, kitapId });
            return Results.Ok(kayit);
        });

        // Raftan çıkar.
        g.MapDelete("/{kitapId:int}", async (int kitapId, HttpContext http, OkumaIslemleri islem, CancellationToken ct) =>
        {
            await islem.RaftanCikarAsync(http.OkuyucuId(), kitapId, ct);
            return Results.NoContent();
        });

        return api;
    }

    private static IResult GecersizDurum() =>
        Results.Problem(title: $"Durum şunlardan biri olmalı: {string.Join(", ", Durumlar)}.",
                        statusCode: StatusCodes.Status400BadRequest);

    private static IResult RaftaYok() =>
        Results.Problem(title: "Kitap rafında değil.", statusCode: StatusCodes.Status404NotFound);
}
