using Dapper;
using Npgsql;
using OkumaListem.Reading.Islemler;
using OkumaListem.Shared;
using Testcontainers.PostgreSql;

namespace OkumaListem.Reading.Tests;

/// <summary>
/// Testler için boş bir PostgreSQL veritabanı açar ve db/migrations'ı uygular.
///
/// * Varsayılan: Testcontainers ile geçici bir postgres:16-alpine container'ı (Docker gerekir).
/// * OKUMA_TEST_POSTGRES ortam değişkeni verilirse (bağlantı dizesi) o sunucuda geçici bir
///   veritabanı oluşturulur ve testler bitince silinir.
///
/// Tüm test sınıfları aynı koleksiyonda (<see cref="VeritabaniKoleksiyonu"/>) olduğu için
/// sırayla çalışır, paralel çalışmaz: ROLLBACK testleri veritabanının TAMAMININ anlık
/// görüntüsünü karşılaştırır.
/// </summary>
public sealed class VeritabaniFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _container;
    private string? _sunucuCs;
    private string _dbAdi = "";
    private int _sayac;

    public string BaglantiDizesi { get; private set; } = "";
    public NpgsqlDataSource DataSource { get; private set; } = null!;
    public Db Db { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        DapperAyarlari.Uygula();

        _sunucuCs = Environment.GetEnvironmentVariable("OKUMA_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(_sunucuCs))
        {
            _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
            await _container.StartAsync();
            BaglantiDizesi = _container.GetConnectionString();
        }
        else
        {
            _dbAdi = $"okuma_test_{Guid.NewGuid():N}";
            await using (var c = new NpgsqlConnection(_sunucuCs))
            {
                await c.OpenAsync();
                await c.ExecuteAsync($"CREATE DATABASE {_dbAdi}");
            }
            BaglantiDizesi = new NpgsqlConnectionStringBuilder(_sunucuCs) { Database = _dbAdi }.ConnectionString;
        }

        DataSource = NpgsqlDataSource.Create(BaglantiDizesi);
        Db = new Db(DataSource);
        await SemaUygulaAsync();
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

    /// <summary>Migration'lar ada göre sıralı (DbUp ile aynı); V2xx'ten önce önkoşul tabloları.</summary>
    private async Task SemaUygulaAsync()
    {
        var migrations = Directory.GetFiles(Path.Combine(DepoKoku(), "db", "migrations"), "V*.sql")
                                  .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                                  .ToList();
        var onKosul = Path.Combine(AppContext.BaseDirectory, "Sql", "on-kosullar.sql");

        var sira = migrations.Where(f => string.CompareOrdinal(Path.GetFileName(f), "V200") < 0)
                             .Append(onKosul)
                             .Concat(migrations.Where(f => string.CompareOrdinal(Path.GetFileName(f), "V200") >= 0));

        await using var conn = await DataSource.OpenConnectionAsync();
        foreach (var dosya in sira)
        {
            await using var tx = await conn.BeginTransactionAsync();
            try
            {
                await conn.ExecuteAsync(await File.ReadAllTextAsync(dosya), transaction: tx);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"{Path.GetFileName(dosya)} uygulanamadı: {ex.Message}", ex);
            }
            await tx.CommitAsync();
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

    public OkumaIslemleri Islemler(IHataNoktasi? hata = null) => new(Db, hata ?? HataNoktasiYok.Ornek);

    public Task<int> OkuyucuAsync() => KullaniciAsync("okuyucu");
    public Task<int> YoneticiAsync() => KullaniciAsync("yonetici");

    // Kullanıcı ve alt sınıf satırı aynı transaction'da (tam katılım kontrolü COMMIT'te, #2).
    private async Task<int> KullaniciAsync(string altSinif)
    {
        var ad = $"t{Interlocked.Increment(ref _sayac)}_{Guid.NewGuid():N}"[..20];
        await using var conn = await DataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        var id = await conn.ExecuteScalarAsync<int>(
            """
            INSERT INTO kullanici (kullanici_adi, eposta, sifre_hash)
            VALUES (@ad, @ad || '@test.local', 'x') RETURNING kullanici_id
            """, new { ad }, tx);
        await conn.ExecuteAsync($"INSERT INTO {altSinif} (kullanici_id) VALUES (@id)", new { id }, tx);
        await tx.CommitAsync();
        return id;
    }

    // NOT: kitap tablosunun sütunları #6'da kesinleşecek; gerekirse bu INSERT güncellenmeli.
    public async Task<int> KitapAsync(string baslik = "Test Kitabı")
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        return await conn.ExecuteScalarAsync<int>(
            "INSERT INTO kitap (baslik) VALUES (@baslik) RETURNING kitap_id", new { baslik });
    }

    public async Task<int> ListeAsync(int sahip, params int[] kitaplar)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        var id = await conn.ExecuteScalarAsync<int>(
            "INSERT INTO okuma_listesi (kullanici_id, ad) VALUES (@sahip, @ad) RETURNING liste_id",
            new { sahip, ad = $"Liste {Guid.NewGuid():N}" });
        await conn.ExecuteAsync(
            """
            INSERT INTO liste_kitap (liste_id, kitap_id, sira)
            SELECT @id, k, s FROM unnest(@kitaplar::int[]) WITH ORDINALITY AS t(k, s)
            """, new { id, kitaplar });
        return id;
    }

    // kullanici_ilgi.tur_id → tur FK'si (#6, V101): tür yoksa önce test türü olarak eklenir.
    public Task IlgiAsync(int okur, params int[] turler) => CalistirAsync(
        """
        INSERT INTO tur (tur_id, ad) SELECT t, 'Test türü ' || t FROM unnest(@turler::int[]) t ON CONFLICT DO NOTHING;
        INSERT INTO kullanici_ilgi (kullanici_id, tur_id) SELECT @okur, unnest(@turler::int[]);
        """, new { okur, turler });

    public Task ReviewAsync(int okur, int kitap, short puan) => CalistirAsync(
        "INSERT INTO review (kullanici_id, kitap_id, puan) VALUES (@okur, @kitap, @puan)", new { okur, kitap, puan });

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

    /// <summary>Kullanıcıyla ilgili olay kutusu kayıtları (tür, JSON), yazılma sırasıyla.</summary>
    public async Task<(string Tur, string Veri)[]> OlaylarAsync(int kullaniciId)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        return (await conn.QueryAsync<(string, string)>(
            """
            SELECT tur, veri::text FROM olay_kutusu
             WHERE (veri->>'kullaniciId')::int = @kullaniciId
             ORDER BY olusturma_tarihi
            """, new { kullaniciId })).ToArray();
    }

    public async Task<int[]> ListeSirasiAsync(int listeId)
    {
        await using var conn = await DataSource.OpenConnectionAsync();
        return (await conn.QueryAsync<int>(
            "SELECT kitap_id FROM liste_kitap WHERE liste_id = @listeId ORDER BY sira", new { listeId })).ToArray();
    }

    /// <summary>
    /// Senaryoların dokunduğu tüm tabloların (bütün satırlar, bütün sütunlar) JSON görüntüsü.
    /// ROLLBACK testlerinde öncesi ve sonrası birebir aynı olmalıdır. olay_kutusu da dahildir:
    /// geri alınan bir değişikliğin olayı da kalmamalı (#15).
    /// </summary>
    public Task<string> AnlikGoruntuAsync() => TekAsync<string>(
        """
        SELECT json_build_object(
            'kitap',         (SELECT json_agg(t ORDER BY kitap_id)                FROM kitap t),
            'okuma_durumu',  (SELECT json_agg(t ORDER BY kullanici_id, kitap_id)  FROM okuma_durumu t),
            'review',        (SELECT json_agg(t ORDER BY review_id)               FROM review t),
            'review_begeni', (SELECT json_agg(t ORDER BY kullanici_id, review_id) FROM review_begeni t),
            'okuma_listesi', (SELECT json_agg(t ORDER BY liste_id)                FROM okuma_listesi t),
            'liste_kitap',   (SELECT json_agg(t ORDER BY liste_id, kitap_id)      FROM liste_kitap t),
            'olay_kutusu',   (SELECT json_agg(t ORDER BY olay_id)                 FROM olay_kutusu t)
        )::text
        """);
}

[CollectionDefinition(Ad)]
public sealed class VeritabaniKoleksiyonu : ICollectionFixture<VeritabaniFixture>, ICollectionFixture<RabbitFixture>
{
    public const string Ad = "veritabani";
}
