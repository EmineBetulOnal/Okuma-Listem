# Olaylar ve worker (#15)

Bir okur rafını, review'unu veya ilgi türlerini değiştirince öneriler (`Oneri_MV`, #14) kimse elle yenilemeden kısa sürede güncellenir. Varsayılan ayarlarla bu süre son olaydan sonra ~10 saniye artı yenileme süresidir.

```
 reading / social servisi                     PostgreSQL                         RabbitMQ                     worker
 ────────────────────────      ─────────────────────────────────────      ─────────────────────────     ─────────────────
 BEGIN                          okuma_durumu / review / kullanici_ilgi
   veriyi değiştir     ───────► olay_kutusu (aynı transaction)
 COMMIT ──── NOTIFY ──────┐
                          ▼
 OutboxAktarici  ◄── LISTEN olay_kutusu ──  SELECT … FOR UPDATE SKIP LOCKED
   BasicPublish (confirm) ──────────────────────────────────────────►  okuma.events (topic)
   UPDATE gonderilme_tarihi                                              │ reading.status.changed
                                                                         │ reading.review.*
                                                                         │ social.interest.changed
                                                                         ▼
                                                                    oneri.yenile ─────────────────► OneriTuketici
                                                                         ▲                            topla (10 s sessizlik)
                                                    oneri.yenile.retry.N │ (TTL)  ◄── hata ───────    fn_oneri_mv_yenile()
                                                    oneri.yenile.dlq  ◄──┴───────── deneme bitti      ack
```

## Neden outbox?

Olay doğrudan RabbitMQ'ya gönderilseydi iki sorun çıkardı:

- **Transaction içinden gönderilirse**: ROLLBACK olan bir değişikliğin olayı yine de gider (#13'teki senaryolar).
- **COMMIT'ten sonra gönderilirse**: RabbitMQ o an kapalıysa olay kaybolur, öneriler bir daha güncellenmez.

Outbox'ta olay, veriyle **aynı transaction'da** `olay_kutusu` tablosuna yazılır (V205). Sonuç: ROLLBACK olursa olay da yoktur, COMMIT olursa olay kesin kayıtlıdır. `OutboxAktarici` olayı RabbitMQ'ya, broker onayı (publisher confirm) gelene kadar bekleyerek yayınlar, ancak ondan sonra "gönderildi" diye işaretler. RabbitMQ kapalıysa olaylar tabloda bekler, açılınca sırayla gider.

Teslim **en az bir kez** yapılır. Yayınlandıktan sonra, işaretlenmeden önce süreç çökerse aynı olay ikinci kez gidebilir. Worker için bu sorun değildir: aynı yenilemeyi iki kez yapmak sonucu değiştirmez. Tekrarı tanımak isteyen bir tüketici `message-id` (= `olay_id`) değerine bakabilir.

## Olay sözleşmeleri

Kod: `src/Shared/OkumaListem.Shared/Olaylar/Olaylar.cs`. Gövde camelCase JSON'dur. AMQP özellikleri: `message-id` = olay_id, `type` = routing key.

| Routing key | Gövde | Yayınlayan | Öneriyi etkiler mi? |
|---|---|---|---|
| `reading.status.changed` | `kullaniciId, kitapId, eskiDurum?, yeniDurum?` (null = rafta değil) | raf PUT/DELETE, bitir, listeye ekle (TBR) | yalnızca rafa ekleme / raftan çıkarma |
| `reading.review.created` | `reviewId, kullaniciId, kitapId, puan` | review PUT, bitir | evet |
| `reading.review.updated` | `reviewId, kullaniciId, kitapId, eskiPuan, yeniPuan` | review PUT, bitir | yalnızca puan 4 eşiğini geçerse |
| `reading.review.deleted` | `reviewId, kullaniciId, kitapId, puan, silenYoneticiId?` | review DELETE, moderasyon | evet |
| `social.follow.changed` | `takipEdenId, takipEdilenId, takip` | social (#4) | hayır (bağlı kuyruk yok) |
| `social.interest.changed` | `kullaniciId, turId, eklendi` | social (#4) | evet |

`reading.review.updated` issue'da yoktu. Puan değişikliği öneriyi değiştirebildiği için eklendi. Öneriyi etkilemeyen olaylar worker'da yenileme yapılmadan onaylanır (`OneriEtkisi`).

### Social servisi (#4) nasıl bağlanır?

```csharp
// Program.cs
builder.AddOkumaDefaults();
builder.AddOkumaOlaylari();

// takip et / ilgi türü ekle uç noktasında, veriyi değiştiren transaction'ın içinde:
var (conn, tx) = await db.BeginAsync(ct);
await using (conn) await using (tx)
{
    await conn.ExecuteAsync("INSERT INTO kullanici_ilgi …", …, tx);
    await OlayKutusu.EkleAsync(conn, tx, new IlgiDegisti(me, turId, Eklendi: true));
    await tx.CommitAsync(ct);
}
```

Olay kutusu ortak veritabanında olduğu için social servisi kendi aktarıcısını çalıştırmasa bile reading servisinin aktarıcısı bu olayları da yayınlar. `SKIP LOCKED` sayesinde iki aktarıcı aynı satırı iki kez almaz.

## Worker

`src/Workers/OkumaListem.Worker/OneriTuketici.cs`. Ayarlar `appsettings.json` → `Oneri` bölümünde.

| Ayar | Varsayılan | Anlamı |
|---|---|---|
| `SessizlikSuresi` | 10 sn | Son olaydan sonra bu kadar yeni olay gelmezse yenile |
| `EnUzunBekleme` | 60 sn | Olaylar hiç durmasa bile en geç bu kadar sonra yenile |
| `Gecikmeler` | 5 sn, 30 sn, 2 dk | Yenileme hatasında yeniden deneme beklemeleri (eleman sayısı = deneme hakkı) |
| `OnYukleme` | 1000 | Onaylanmadan elde tutulabilecek en fazla mesaj (prefetch) |

- **Toplu işleme.** 5.000 okurda tam yenileme 24 saniye sürüyor (`db/analysis/14-oneri.md`), her olayda yenilemek mümkün değil. Worker, sessizlik süresi boyunca gelen olayları biriktirip tek yenileme yapar. Testte art arda gelen 30 olay tek yenilemeye dönüştü.
- **Mesaj ne zaman onaylanır?** Mesaj, kapsandığı yenileme başarıyla bitmeden onaylanmaz (ack). Worker çökerse onaylanmamış mesajlar kuyruğa geri döner.
- **Tek seferde tek yenileme.** `fn_oneri_mv_yenile()` advisory lock alır (V206). Birden çok worker ya da worker ile yönetici uç noktası aynı anda çağırırsa sırayla çalışırlar.
- **Hatalar:**
  - Yenileme hatası: mesaj `oneri.yenile.retry.N` kuyruğuna gider (N = deneme sırası, mesajın süresi N. gecikme kadar). Süre dolunca öneri kuyruğuna döner ve `x-deneme` başlığı bir artar. Deneme hakkı bitince mesaj `oneri.yenile.dlq` kuyruğuna gider, nedeni `x-hata` başlığına yazılır.
  - Bozuk JSON veya bilinmeyen tür: tekrar denemek bunu düzeltmeyeceği için mesaj doğrudan DLQ'ya gider.

## RabbitMQ panelinde görmek

http://localhost:15672 (okuma / okuma):

- **Exchanges → `okuma.events`**: yayınlanan olay sayısı ve hızı.
- **Queues**: `oneri.yenile` (bekleyen / işlenen), `oneri.yenile.retry.1..3`, `oneri.yenile.dlq`. DLQ'daki mesajı *Get messages* ile açınca `x-deneme` ve `x-hata` başlıkları görünür.
- **Connections**: `OkumaListem.Reading` (yayıncı) ve `OkumaListem.Worker` (tüketici).

Veritabanından: `SELECT tur, olusturma_tarihi, gonderilme_tarihi, deneme_sayisi, son_hata FROM olay_kutusu ORDER BY olusturma_tarihi DESC LIMIT 20;`

## Testler

`tests/OkumaListem.Reading.Tests`:

- **`OlayKutusuTestleri`**: her değişiklik doğru olayı yazar, hata olursa olay da yazılmaz. Ayrıca #13'ün tüm ROLLBACK testleri artık `olay_kutusu`'nu da karşılaştırıyor.
- **`OlayHattiTestleri`** (gerçek RabbitMQ ile):
  - uçtan uca öneri güncellemesi,
  - 30 olayın tek yenilemeye dönüşmesi,
  - etkisiz olayların atlanması,
  - geçici hatada yeniden deneme,
  - deneme hakkı bitince DLQ,
  - bozuk ve bilinmeyen mesajın doğrudan DLQ'ya gitmesi,
  - aktarıcının `message-id` ile yayınlaması.
- **`WorkerBirimTestleri`**: öneri etkisi kuralları ve ayar bağlama.
