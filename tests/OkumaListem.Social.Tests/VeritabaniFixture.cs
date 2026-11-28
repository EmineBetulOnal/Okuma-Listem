using Dapper;
using Npgsql;
using OkumaListem.Shared;
using Testcontainers.PostgreSql;

namespace OkumaListem.Social.Tests;

/// <summary>
/// Boş bir PostgreSQL veritabanı açar ve db/migrations'ı (ad sırasıyla, DbUp gibi) uygular.
/// Varsayılan: Testcontainers ile geçici postgres:16-alpine. OKUMA_TEST_POSTGRES verilirse o
/// sunucuda geçici bir veritabanı açılır ve sonunda silinir (reading testleriyle aynı düzen).
/// </summary>
public sealed class VeritabaniFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _sunucuCs;
    private string _dbAdi = "";
    private int _sayac;

    public NpgsqlDataSource DataSource { get; private set; } = null!;
    public Db Db { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;

        string cs;
        _sunucuCs = Environment.GetEnvironmentVariable("OKUMA_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(_sunucuCs))
        {
            _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
            await _container.StartAsync();
            cs = _container.GetConnectionString();
        }
        else
        {
            _dbAdi = $"okuma_test_{Guid.NewGuid():N}";
            await using (var c = new NpgsqlConnection(_sunucuCs))
            {
                await c.OpenAsync();
                await c.ExecuteAsync($"CREATE DATABASE {_dbAdi}");
            }
            cs = new NpgsqlConnectionStringBuilder(_sunucuCs) { Database = _dbAdi }.ConnectionString;
        }

        DataSource = NpgsqlDataSource.Create(cs);
        Db = new Db(DataSource);

        await using var conn = await DataSource.OpenConnectionAsync();
        foreach (var dosya in Directory.GetFiles(Path.Combine(DepoKoku(), "db", "migrations"), "V*.sql")
                                       .OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            try
            {
                await conn.ExecuteAsync(await File.ReadAllTextAsync(dosya));
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"{Path.GetFileName(dosya)} uygulanamadı: {ex.Message}", ex);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DataSource.DisposeAsync();
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
        else if (_sunucuCs is not null)
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(_sunucuCs);
            await c.OpenAsync();
            await c.ExecuteAsync($"DROP DATABASE IF EXISTS {_dbAdi} WITH (FORCE)");
        }
    }

    private static string DepoKoku()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "OkumaListem.slnx")))
                return d.FullName;
        throw new InvalidOperationException("Depo kökü (OkumaListem.slnx) bulunamadı.");
    }

    // -------------------------------------------------------------------------
    // Test verisi
    // -------------------------------------------------------------------------

    public SosyalIslemler Islemler() => new(Db);
    public SosyalSorgular Sorgular() => new(Db, TimeProvider.System);

    public Task<int> OkuyucuAsync(string? adSoyad = null, bool gizli = false) => KullaniciAsync("okuyucu", adSoyad, gizli);
    public Task<int> YoneticiAsync() => KullaniciAsync("yonetici", null, false);

    public async Task<string> KullaniciAdiAsync(int id) =>
        await TekAsync<string>("SELECT kullanici_adi FROM kullanici WHERE kullanici_id = @id", new { id });

    // Kullanıcı ve alt sınıf satırı aynı transaction'da (tam katılım kontrolü COMMIT'te, #2).
    private async Task<int> KullaniciAsync(string altSinif, string? adSoyad, bool gizli)
    {
        var ad = $"s{Interlocked.Increment(ref _sayac)}_{Guid.NewGuid():N}"[..20];
        await using var conn = await DataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash, ad_soyad)
            VALUES (@ad, @ad || '@test.local', 'x', @adSoyad) RETURNING kullanici_id
            """, new { ad, adSoyad }, tx);
        if (altSinif == "okuyucu")
            await conn.ExecuteAsync("INSERT INTO okuyucu (kullanici_id, profil_gizli) VALUES (@id, @gizli)", new { id, gizli }, tx);
        else
            await conn.ExecuteAsync("INSERT INTO yonetici (kullanici_id) VALUES (@id)", new { id }, tx);
        await tx.CommitAsync();
        return id;
    }

    public Task<int> KitapAsync(string baslik = "Test Kitabı", int? sayfa = null) => TekAsync<int>(
        "INSERT INTO kitap (baslik, sayfa_sayisi) VALUES (@baslik, @sayfa) RETURNING kitap_id", new { baslik, sayfa });

    public Task<int> TurAsync(string? ad = null) => TekAsync<int>(
        "INSERT INTO tur (ad) VALUES (@ad) RETURNING tur_id", new { ad = ad ?? $"Tür {Guid.NewGuid():N}" });

    public Task KitapTuruAsync(int kitap, int tur) =>
        CalistirAsync("INSERT INTO kitap_tur (kitap_id, tur_id) VALUES (@kitap, @tur)", new { kitap, tur });

    /// <summary>Rafa koyar; guncelleme_tarihi açıkça verilir (INSERT'te trigger çalışmaz) ki akış sırası belli olsun.</summary>
    public Task RafAsync(int okur, int kitap, string durum, DateTime tarih, DateOnly? bitis = null) => CalistirAsync(
        """
        INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, bitis_tarihi, eklenme_tarihi, guncelleme_tarihi)
        VALUES (@okur, @kitap, @durum, @bitis, @tarih, @tarih)
        """, new { okur, kitap, durum, bitis = bitis?.ToDateTime(TimeOnly.MinValue), tarih });

    public Task<int> ReviewAsync(int okur, int kitap, short puan, DateTime tarih, string? metin = null) => TekAsync<int>(
        """
        INSERT INTO review (kullanici_id, kitap_id, puan, metin, olusturma_tarihi, guncelleme_tarihi)
        VALUES (@okur, @kitap, @puan, @metin, @tarih, @tarih) RETURNING review_id
        """, new { okur, kitap, puan, metin, tarih });

    public async Task CalistirAsync(string sql, object? param = null)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        await conn.ExecuteAsync(sql, param);
    }

    public async Task<T> TekAsync<T>(string sql, object? param = null)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<T>(sql, param) ?? default!;
    }

    /// <summary>Kullanıcının ürettiği sosyal olaylar (tür, JSON), yazılma sırasıyla.</summary>
    public async Task<(string Tur, string Veri)[]> OlaylarAsync(int kullaniciId)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        return (await conn.QueryAsync<(string, string)>(
            """
            SELECT tur, veri::text FROM olay_kutusu
             WHERE coalesce(veri->>'kullaniciId', veri->>'takipEdenId')::int = @kullaniciId
             ORDER BY olusturma_tarihi
            """, new { kullaniciId })).ToArray();
    }
}

[CollectionDefinition(Ad)]
public sealed class VeritabaniKoleksiyonu : ICollectionFixture<VeritabaniFixture>
{
    public const string Ad = "veritabani";
}
