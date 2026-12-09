# #14 Oneri_View ve Oneri_MV karşılaştırması

Betikler:
- [`14-oneri-seed.sql`](14-oneri-seed.sql): güncel ölçüm, seed verisi yüklü veritabanında (aşağıdaki sonuçlar). Veriyi değiştirmez; yalnızca MV'yi yeniler.
- [`14-oneri.sql`](14-oneri.sql): geliştirme sırasında, seed verisi henüz yokken kullanılan betik. Kendi verisini üretir ve sonda ROLLBACK eder.

Ölçüm ortamı: PostgreSQL 16 (Docker Desktop, Windows 11), 3 Aralık 2026. Sonuçlar son rapordaki (Bölüm 5.9, S5) tabloyla aynıdır.

## Veri

| okur | kitap | okuma_durumu | review | review_begeni |
|---:|---:|---:|---:|---:|
| 6.000 | 20.000 | 280.259 | 70.265 | 125.872 |

Kitap popülerliği çarpıktır: en çok okunan kitabın 1.149 raf kaydı var, ortanca kitabın 10. Okur seçimlerinin %60'ı kendi ilgi türlerinden geliyor; öneri sisteminin anlamlı benzerlik bulması için bu gerekli.

## Sonuçlar

**Önerilerim sorgusu** (`WHERE kullanici_id = @me ORDER BY … LIMIT 20`). 100 rastgele okur (`setseed(0.372)`); her okur için sorgu bir kez ısınma, bir kez `EXPLAIN ANALYZE` ile çalıştırıldı.

| Kaynak | Ortalama | p95 | En kötü | Demo okur | Plan |
|---|---:|---:|---:|---:|---|
| `oneri_view` (anlık hesap) | 1,137 ms | 3,195 ms | 5,459 ms | 1,94 ms | aşağıdaki çok adımlı plan |
| `oneri_mv` | 0,042 ms | 0,085 ms | 0,347 ms | 0,03 ms | 20 satırlık index-only scan, sıralama yok |

En çok kitap beğenen okurda (54 beğeni) view **15,9 ms** sürüyor; bu okurda benzer okurların beğenileri review indeksinin tamamı taranarak bulunuyor. MV ise yine 20 satırlık bir indeks okuması.

MV okuma tarafında ortalamada **~27 kat** hızlı. View'ın kendisi de hızlı olduğu için mutlak kazanç küçük (okur başına ~1 ms). **MV'nin asıl katkısı, süreyi okurun etkinliğinden bağımsız ve sabit tutması.**

**MV'nin bedeli:**

| | Değer |
|---|---|
| Yenileme süresi (`REFRESH … CONCURRENTLY`, tüm okurlar, üç ölçümün medyanı) | 7,7 s |
| Satır sayısı (okur başına en fazla 100 öneri; 4.144 okurun önerisi var) | 338.791 |
| Disk (tablo + indeksler) | 47 MB (tablo 17 MB) |

## Plan (`oneri_view`, demo okur, 1,9 ms)

`kullanici_id = @me` koşulu iç alt sorgulara kadar iniyor: `GROUP BY` ve `PARTITION BY` anahtarı `okur_id`. View bu yüzden bilerek CTE'siz yazıldı. Böylece yalnızca bu okurun çiftleri hesaplanıyor:

1. Okurun beğendiği 23 kitap `uq_review_kullanici_kitap` ile bulunur.
2. Her kitabı beğenen diğer okurlar `ix_review_begenilen` (kısmi indeks, V203) üzerinden index-only scan ile gelir; 185 aday okur çıkar.
3. Ortak tür şartı (Nested Loop Semi Join) adayları 72'ye indirir.
4. `row_number()` (WindowAgg) en benzer 50 okuru seçer.
5. Raf ve okurun kendi review'ları Merge Anti Join ile çıkarılır, kitap başına gruplanır. Sonuç: 739 aday kitap.

**`oneri_mv`**: `ix_oneri_mv_sira (kullanici_id, sira) INCLUDE (…)` üzerinde 20 satırlık bir *index only scan*. Sıralama yapılmıyor, çünkü sıra MV yenilenirken hesaplanıyor.

## Geliştirme sırasındaki ölçüm (27.11.2026)

Seed verisi hazır olmadan önce `14-oneri.sql` kendi verisini üretiyordu: 5.000 okur, **3.000 kitap**, 273 bin okuma kaydı, **109 bin review**. Kitap sayısı az, review sayısı fazla olduğu için okurlar çok daha fazla ortak kitap paylaşıyordu. Bu da aday okur ve aday kitap sayısını, dolayısıyla view'ın maliyetini büyütüyordu:

| | Geliştirme verisi | Seed verisi (güncel) |
|---|---:|---:|
| `oneri_view` ortalama | 13,68 ms | 1,137 ms |
| `oneri_mv` ortalama | 0,05 ms | 0,042 ms |
| MV / view farkı | ~270 kat | ~27 kat |
| Tam yenileme | 24,0 s | 7,7 s |
| MV boyutu | 500.000 satır, 68 MB | 338.791 satır, 47 MB |

MV'nin süresi iki veri setinde de aynı kalıyor; değişen view'ın maliyeti. Bu da MV'nin asıl katkısının süreyi veriden bağımsız tutmak olduğunu doğruluyor.

Bu aşamada bir tasarım kararı da verildi. İlk denemede MV her okurun tüm önerilerini tutuyordu: 2,6 M satır, 273 MB, yenileme 38,5 s. Uç nokta en fazla 100 öneri döndürdüğü için MV okur başına ilk 100 ile sınırlandı. Bu sınır boyutu ~4 kat küçülttü, yenilemeyi %38 kısalttı. Kullanıcının gördüğü sonuç değişmedi.

## Sonuç

- Okuma tarafında MV kazanıyor: sayfa her açıldığında view yerine indeksli bir aralık okunuyor ve süre en aktif okurda bile sabit kalıyor.
- MV'nin dezavantajı tazelik. Yeni bir review veya ilgi türü değişikliği, MV yenilenene kadar önerilere yansımıyor. Tam yenileme bu veriyle 7,7 saniye sürüyor. `CONCURRENTLY` sayesinde bu sürede okuyucular beklemiyor.
- Uygulamadaki seçim:
  - **Önerilerim sayfası MV'den okur.** Sayfa son yenilenme zamanını gösterir.
  - **"Şimdi hesapla"** (`?canli=true`) aynı sonucu view'dan anlık hesaplar (okur başına ~1 ms, en aktif okurda ~16 ms).
  - **Worker MV'yi yeniler** (#15): rafa ekleme / raftan çıkarma, review ve ilgi türü olaylarından sonra, birkaç olayı toplu işleyerek. Öneriyi etkilemeyen olaylar (ör. takip, raf içinde durum değişikliği) yenileme yapılmadan onaylanır. Ayrıntılar: [`docs/olaylar.md`](../../docs/olaylar.md).
