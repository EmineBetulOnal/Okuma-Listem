using System.Data.Common;
using Npgsql;

namespace OkumaListem.Reading.Islemler;

/// <summary>
/// Transaction senaryolarındaki her adımın sonunda çağrılır (bkz. <see cref="OkumaIslemleri"/>).
/// Production'da hiçbir şey yapmaz (<see cref="HataNoktasiYok"/>). Testler belirli bir adımda
/// hata çıkararak ROLLBACK'in o ana kadarki tüm değişiklikleri geri aldığını gösterir.
/// </summary>
public interface IHataNoktasi
{
    /// <param name="adim">Az önce tamamlanan adımın adı (ör. <see cref="Adimlar.Review"/>).</param>
    Task AdimAsync(string adim, NpgsqlConnection conn, DbTransaction tx, CancellationToken ct);
}

public sealed class HataNoktasiYok : IHataNoktasi
{
    public static readonly HataNoktasiYok Ornek = new();
    public Task AdimAsync(string adim, NpgsqlConnection conn, DbTransaction tx, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>Senaryo adımlarının adları (hata enjeksiyonu bu adlarla hedeflenir).</summary>
public static class Adimlar
{
    // Kitabı bitir ve değerlendir
    public const string Raf = "raf";
    public const string Review = "review";
    public const string Ortalama = "ortalama";

    // Review sil (Review ve Ortalama yukarıdakilerle ortak)
    public const string Begeniler = "begeniler";

    // Listeye ekle
    public const string Kaydir = "kaydir";
    public const string ListeKitap = "liste_kitap";
    public const string Tbr = "tbr";
}
