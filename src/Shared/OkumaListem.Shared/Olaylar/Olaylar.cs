using System.Text.Json;
using System.Text.Json.Serialization;

namespace OkumaListem.Shared.Olaylar;

/// <summary>
/// Servisler arası olay sözleşmeleri (#15). Her olay "okuma.events" topic exchange'ine kendi
/// <see cref="IOlay.Tur"/> değeri routing key olarak yayınlanır. Gövde: olayın JSON'u (camelCase).
/// AMQP özellikleri: message-id = olay_id, type = tur, timestamp = olay zamanı.
///
/// Sözleşme kuralı: alan eklemek serbest, alan silmek / adını veya anlamını değiştirmek yeni bir
/// olay türü demektir (tüketiciler eski olayları okumaya devam edebilmeli).
/// </summary>
public interface IOlay
{
    [JsonIgnore] string Tur { get; }
}

/// <summary>Routing key'ler. Biçim: &lt;servis&gt;.&lt;varlık&gt;.&lt;olay&gt;</summary>
public static class OlayTurleri
{
    public const string OkumaDurumuDegisti = "reading.status.changed";
    public const string ReviewOlusturuldu = "reading.review.created";
    public const string ReviewGuncellendi = "reading.review.updated";
    public const string ReviewSilindi = "reading.review.deleted";
    public const string TakipDegisti = "social.follow.changed";
    public const string IlgiDegisti = "social.interest.changed";

    /// <summary>Gelen mesajın türüne göre doğru sözleşme tipine çözer. Bilinmeyen tür → null.</summary>
    public static IOlay? Coz(string tur, ReadOnlySpan<byte> json) => tur switch
    {
        OkumaDurumuDegisti => JsonSerializer.Deserialize<OkumaDurumuDegisti>(json, OlayJson.Secenekler),
        ReviewOlusturuldu => JsonSerializer.Deserialize<ReviewOlusturuldu>(json, OlayJson.Secenekler),
        ReviewGuncellendi => JsonSerializer.Deserialize<ReviewGuncellendi>(json, OlayJson.Secenekler),
        ReviewSilindi => JsonSerializer.Deserialize<ReviewSilindi>(json, OlayJson.Secenekler),
        TakipDegisti => JsonSerializer.Deserialize<TakipDegisti>(json, OlayJson.Secenekler),
        IlgiDegisti => JsonSerializer.Deserialize<IlgiDegisti>(json, OlayJson.Secenekler),
        _ => null,
    };
}

public static class OlayJson
{
    public static readonly JsonSerializerOptions Secenekler = new(JsonSerializerDefaults.Web);
}

// ---------------------------------------------------------------------------
// reading-service (#12, #13)
// ---------------------------------------------------------------------------

/// <summary>Raf durumu değişti. EskiDurum null = rafa yeni eklendi; YeniDurum null = raftan çıkarıldı.</summary>
public sealed record OkumaDurumuDegisti(int KullaniciId, int KitapId, string? EskiDurum, string? YeniDurum) : IOlay
{
    public string Tur => OlayTurleri.OkumaDurumuDegisti;
}

public sealed record ReviewOlusturuldu(int ReviewId, int KullaniciId, int KitapId, short Puan) : IOlay
{
    public string Tur => OlayTurleri.ReviewOlusturuldu;
}

public sealed record ReviewGuncellendi(int ReviewId, int KullaniciId, int KitapId, short EskiPuan, short YeniPuan) : IOlay
{
    public string Tur => OlayTurleri.ReviewGuncellendi;
}

/// <param name="SilenYoneticiId">Moderasyonla silindiyse yöneticinin id'si; okuyucu kendisi sildiyse null.</param>
public sealed record ReviewSilindi(int ReviewId, int KullaniciId, int KitapId, short Puan, int? SilenYoneticiId) : IOlay
{
    public string Tur => OlayTurleri.ReviewSilindi;
}

// ---------------------------------------------------------------------------
// social-service (#4). Takip / ilgi uç noktaları kendi transaction'ında
// OlayKutusu.EkleAsync(conn, tx, new TakipDegisti(...)) çağırır.
// ---------------------------------------------------------------------------

/// <param name="Takip">true = takip etmeye başladı, false = takibi bıraktı.</param>
public sealed record TakipDegisti(int TakipEdenId, int TakipEdilenId, bool Takip) : IOlay
{
    public string Tur => OlayTurleri.TakipDegisti;
}

/// <param name="Eklendi">true = ilgi türü eklendi, false = çıkarıldı.</param>
public sealed record IlgiDegisti(int KullaniciId, int TurId, bool Eklendi) : IOlay
{
    public string Tur => OlayTurleri.IlgiDegisti;
}
