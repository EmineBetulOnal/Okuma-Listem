# #14 Oneri_View ve Oneri_MV karşılaştırması

Betik: [`14-oneri.sql`](14-oneri.sql). Ölçüm ortamı: PostgreSQL 16 (Docker Desktop, Windows 11), 27.11.2026.
Betik veriyi kendisi üretir ve sonda ROLLBACK eder (#7 seed verisi henüz yok).

## Veri

| okur | kitap | okuma_durumu | review | beğenilen (puan ≥ 4) | ilgi (okur–tür) |
|---:|---:|---:|---:|---:|---:|
| 5.000 | 3.000 | 273.306 | 109.374 | 65.355 | 14.399 |

Kitap popülerliği çarpıktır (`random()^2`): en çok okunan kitapların 4–5 puan veren okur sayısı yüzleri bulur. Bu durum okur çiftlerinin sayısını büyütür.

## Sonuçlar

**Önerilerim sorgusu** (`WHERE kullanici_id = @me ORDER BY … LIMIT 20`):

| Kaynak | Ortalama | p50 | p95 | En kötü | En aktif okur (EXPLAIN ANALYZE) |
|---|---:|---:|---:|---:|---:|
| `oneri_view` | 13,68 ms | 12,48 ms | 20,11 ms | 35,59 ms | 22,03 ms |
| `oneri_mv` | 0,05 ms | 0,04 ms | 0,12 ms | 0,20 ms | 0,05 ms |

Ölçüm 100 rastgele okur üzerinde yapıldı. Önerilerim sayfasında MV, view'dan **~270 kat** hızlı.

**MV'nin bedeli**:

| | Değer |
|---|---|
| Yenileme süresi (`REFRESH … CONCURRENTLY`, 5.000 okurun tamamı) | 24,0 s |
| Satır sayısı (okur başına en fazla 100 öneri) | 500.000 |
| Disk (tablo + indeksler) | 68 MB (tablo 25 MB) |

İlk denemede MV her okurun tüm önerilerini tutuyordu: 2,6 M satır, 273 MB, yenileme 38,5 s. Uç nokta en fazla 100 öneri döndürdüğü için MV okur başına ilk 100 ile sınırlandı. Bu sınır boyutu ~4 kat küçülttü, yenilemeyi %38 kısalttı. Kullanıcının gördüğü sonuç değişmedi.

## Planlar

**`oneri_view`** (en aktif okur, 22 ms). `kullanici_id = @me` koşulu iç alt sorgulara kadar iniyor: `GROUP BY` ve `PARTITION BY` anahtarı `okur_id`. Bu yüzden yalnızca bu okurun çiftleri hesaplanıyor:

1. Okurun beğendiği 24 kitap `uq_review_kullanici_kitap` ile bulunur.
2. Her kitabı beğenen diğer okurlar `ix_review_begenilen` (kısmi indeks, V203) ile bulunur. 24 döngüde 1.266 satır, gruplanınca 1.146 aday okur.
3. Ortak tür şartı (hash semi join) adayları 369'a indirir. `row_number() … <= 50` ile en benzer 50 okur kalır.
4. Bu 50 okurun beğenileri `review` tablosunun tamamı (65 bin satır) hash'lenerek bulunur, toplam ~15 ms. Darboğaz bu adım.
5. Raf ve okurun kendi review'ları anti join ile çıkarılır, kitap başına toplanır, ilk 20 sıralanır.

**`oneri_mv`** (0,05 ms): `ix_oneri_mv_sira (kullanici_id, sira) INCLUDE (…)` üzerinde 20 satırlık bir *index only scan*. Sıralama yapılmıyor, çünkü sıra MV yenilenirken hesaplanıyor.

## Sonuç

- Okuma tarafında MV açık ara kazanıyor. Sayfa her açıldığında view yerine indeksli bir aralık okunuyor.
- MV'nin dezavantajı tazelik. Yeni bir review veya ilgi türü değişikliği, MV yenilenene kadar önerilere yansımıyor. Tam yenileme bu veriyle 24 saniye sürüyor. `CONCURRENTLY` sayesinde bu sürede okuyucular beklemiyor.
- Uygulamadaki seçim:
  - **Önerilerim sayfası MV'den okur.** Sayfa son yenilenme zamanını gösterir.
  - **`?canli=true`** ile view'dan anlık hesaplama yapılabilir (tek okur için ~14 ms). Kabul edilebilir bir süre, karşılaştırma için de kullanışlı.
  - **#15'te worker MV'yi yeniler**: okuma, review ve ilgi event'lerinden sonra, birkaç event'i toplu işleyerek. O zamana kadar yönetici uç noktası kullanılır: `POST /api/reading/yonetim/oneri/yenile`.
