namespace OkumaListem.Worker;

/// <summary>appsettings "Oneri" bölümü.</summary>
public sealed class OneriAyarlari
{
    /// <summary>Son olaydan sonra bu kadar yeni olay gelmezse yenileme başlar (olayları toplar).</summary>
    public TimeSpan SessizlikSuresi { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Olaylar hiç durmasa bile ilk olaydan en geç bu kadar sonra yenilenir.</summary>
    public TimeSpan EnUzunBekleme { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Yenileme başarısız olursa mesajın kaç kez, ne kadar bekledikten sonra yeniden deneneceği.
    /// Eleman sayısı = deneme hakkı; hepsi tükenince mesaj DLQ'ya (oneri.yenile.dlq) gider.
    /// Boşsa <see cref="VarsayilanGecikmeler"/> kullanılır.
    /// NOT: varsayılan burada atanmaz; .NET config binder diziyi değiştirmez, appsettings'teki
    /// elemanları varsayılanların SONUNA ekler (3 + 3 = 6 deneme olurdu).
    /// </summary>
    public TimeSpan[] Gecikmeler { get; set; } = [];

    public static readonly TimeSpan[] VarsayilanGecikmeler =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];

    public TimeSpan[] GecerliGecikmeler => Gecikmeler.Length > 0 ? Gecikmeler : VarsayilanGecikmeler;

    /// <summary>Onaylanmadan (ack) aynı anda elde tutulabilecek en fazla mesaj (prefetch).</summary>
    public ushort OnYukleme { get; set; } = 1000;
}
