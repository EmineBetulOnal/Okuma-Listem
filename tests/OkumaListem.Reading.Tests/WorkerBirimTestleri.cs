using Microsoft.Extensions.Configuration;
using OkumaListem.Shared.Olaylar;
using OkumaListem.Worker;

namespace OkumaListem.Reading.Tests;

/// <summary>#15 Worker'ın DB / RabbitMQ gerektirmeyen kuralları.</summary>
public sealed class WorkerBirimTestleri
{
    private static OneriAyarlari Bagla(Dictionary<string, string?> degerler) =>
        new ConfigurationBuilder().AddInMemoryCollection(degerler).Build()
            .GetSection("Oneri").Get<OneriAyarlari>() ?? new OneriAyarlari();

    [Fact]
    public void Ayardaki_gecikmeler_varsayilanlarin_yerine_gecer_sonuna_eklenmez()
    {
        var ayar = Bagla(new()
        {
            ["Oneri:Gecikmeler:0"] = "00:00:01",
            ["Oneri:Gecikmeler:1"] = "00:00:02",
        });
        Assert.Equal([TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)], ayar.GecerliGecikmeler);
    }

    [Fact]
    public void Gecikme_ayari_yoksa_varsayilanlar_kullanilir()
    {
        var ayar = Bagla(new() { ["Oneri:SessizlikSuresi"] = "00:00:03" });
        Assert.Equal(OneriAyarlari.VarsayilanGecikmeler, ayar.GecerliGecikmeler);
        Assert.Equal(TimeSpan.FromSeconds(3), ayar.SessizlikSuresi);
    }

    public static TheoryData<IOlay, bool> Olaylar => new()
    {
        { new OkumaDurumuDegisti(1, 1, null, "TBR"), true },         // rafa eklendi
        { new OkumaDurumuDegisti(1, 1, "DNF", null), true },         // raftan çıktı
        { new OkumaDurumuDegisti(1, 1, "TBR", "okunuyor"), false },  // raf içinde
        { new ReviewOlusturuldu(1, 1, 1, 2), true },                 // düşük puan da: kendi review'u öneriden çıkarır
        { new ReviewSilindi(1, 1, 1, 5, null), true },
        { new ReviewGuncellendi(1, 1, 1, 3, 4), true },              // eşik aşıldı
        { new ReviewGuncellendi(1, 1, 1, 5, 4), false },             // ikisi de beğeni
        { new ReviewGuncellendi(1, 1, 1, 1, 3), false },             // ikisi de beğeni değil
        { new IlgiDegisti(1, 1, false), true },
        { new TakipDegisti(1, 2, true), false },                     // formülde takip yok
    };

    [Theory]
    [MemberData(nameof(Olaylar))]
    public void Olayin_oneriyi_etkileyip_etkilemedigi(IOlay olay, bool etkiler) =>
        Assert.Equal(etkiler, OneriEtkisi.Etkiler(olay));
}
