namespace OkumaListem.Social.Endpoints;

/// <param name="HedefKitap">Yıl içinde bitirilecek kitap sayısı.</param>
/// <param name="HedefSayfa">Yıl içinde okunacak sayfa sayısı. İkisinden en az biri dolu olmalı.</param>
public sealed record HedefIstegi(int? HedefKitap, int? HedefSayfa);

/// <summary>Sosyal servis uç noktaları (/api/social/...). Hepsi okuyucu oturumu ister.</summary>
public static class SosyalEndpoints
{
    public static RouteGroupBuilder MapSosyal(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("").RequireAuthorization().AddEndpointFilter(Oturum.Filtre);

        // --- Kullanıcılar -----------------------------------------------------
        g.MapGet("/kullanicilar", (string? ara, int? sayfa, int? boyut, HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            s.AraAsync(http.OkuyucuId(), ara, sayfa ?? 1, boyut ?? 20, ct)).WithTags("Kullanıcılar");

        g.MapGet("/kullanicilar/{id:int}", async (int id, int? yil, HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            await s.ProfilAsync(http.OkuyucuId(), id, yil, ct) is { } profil
                ? Results.Ok(profil)
                : Results.Problem(title: "Kullanıcı bulunamadı.", statusCode: StatusCodes.Status404NotFound))
            .WithTags("Kullanıcılar");

        // --- Takip ------------------------------------------------------------
        // PUT / DELETE idempotent: tekrar çağrı hata vermez, yalnızca değişiklik olay üretir.
        var takip = g.MapGroup("").WithTags("Takip");
        takip.MapPut("/takip/{id:int}", async (int id, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
            Results.Ok(new { degisti = await i.TakipEtAsync(http.OkuyucuId(), id, ct) }));
        takip.MapDelete("/takip/{id:int}", async (int id, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
            Results.Ok(new { degisti = await i.TakibiBirakAsync(http.OkuyucuId(), id, ct) }));
        takip.MapGet("/ben/takipciler", (HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            s.TakipcilerAsync(http.OkuyucuId(), ct));
        takip.MapGet("/ben/takip-edilenler", (HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            s.TakipEdilenlerAsync(http.OkuyucuId(), ct));

        // --- İlgi türleri -----------------------------------------------------
        var ilgi = g.MapGroup("").WithTags("İlgi türleri");
        ilgi.MapGet("/turler", (HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            s.TurlerAsync(http.OkuyucuId(), ct));
        ilgi.MapPut("/ilgilerim/{turId:int}", async (int turId, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
            Results.Ok(new { degisti = await i.IlgiEkleAsync(http.OkuyucuId(), turId, ct) }));
        ilgi.MapDelete("/ilgilerim/{turId:int}", async (int turId, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
            Results.Ok(new { degisti = await i.IlgiCikarAsync(http.OkuyucuId(), turId, ct) }));

        // --- Akış -------------------------------------------------------------
        // Sonraki sayfa: ?once=<önceki sayfanın son öğesinin tarihi>
        g.MapGet("/akis", (DateTimeOffset? once, int? limit, HttpContext http, SosyalSorgular s, CancellationToken ct) =>
            s.AkisAsync(http.OkuyucuId(), once, limit ?? 30, ct)).WithTags("Akış");

        // --- Yıllık okuma hedefi ---------------------------------------------
        var hedef = g.MapGroup("/hedefler").WithTags("Okuma hedefi");
        hedef.MapPut("/{yil:int}", async (int yil, HedefIstegi istek, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
        {
            await i.HedefKoyAsync(http.OkuyucuId(), yil, istek.HedefKitap, istek.HedefSayfa, ct);
            return Results.NoContent();
        });
        hedef.MapDelete("/{yil:int}", async (int yil, HttpContext http, SosyalIslemler i, CancellationToken ct) =>
            await i.HedefSilAsync(http.OkuyucuId(), yil, ct)
                ? Results.NoContent()
                : Results.Problem(title: "Bu yıl için hedef yok.", statusCode: StatusCodes.Status404NotFound));

        return api;
    }
}
