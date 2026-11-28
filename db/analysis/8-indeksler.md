# #8 İndeksler ve performans analizi

Betik: [`8-indeksler.sql`](8-indeksler.sql) · İndeksler: [`V102`](../migrations/V102__katalog_indeksleri.sql) (katalog), [`V290`](../migrations/V290__okuma_indeksleri.sql) (okuma, review).
Ölçüm ortamı: PostgreSQL 16 (Docker Desktop, Windows 11), 28.11.2026. Temiz veritabanı → migration'lar → #7 seed → betik.

## Veri

| kitap | kitap_tur | okuyucu | okuma_durumu | review |
|---:|---:|---:|---:|---:|
| 20.000 | 36.391 | 6.000 | 280.259 | 70.397 |

Popüler kitaplar çok daha sık okunuyor: en çok okunan kitabın 1.141 raf kaydı var, ortanca kitabın 10. Okur başına ortalama 47 kayıt; demo okur `okur` 192 kayıt.

## Yöntem

- Betik önce `VACUUM (ANALYZE)` yapar. Görünürlük haritası dolu olmazsa *index only scan* yerine tabloya da gidilir ve sonuçlar ilk otomatik VACUUM'un ne zaman çalıştığına bağlı kalır.
- Her sorgu 2 kez ısınma için, sonra 5 kez `EXPLAIN (ANALYZE, BUFFERS)` ile çalıştırılır; **medyan** süre raporlanır. Bütün veri önbellekte (tablolar küçük), yani fark disk erişiminden değil, okunan sayfa ve satır sayısından geliyor.
- **İndekssiz** ölçümde yalnızca o satırdaki indeks bir alt-transaction içinde `DROP` edilir, ölçülür ve geri alınır. Diğer indeksler yerinde kalır; tablo, indeksin *kendi* katkısını gösterir. Betik sonda `ROLLBACK` eder, veritabanında iz bırakmaz.
- "Sayfa": sorgunun okuduğu 8 kB'lık blok sayısı (`shared hit + read`).

## Sonuçlar (son rapordaki maliyet karşılaştırma tablosu)

| # | İndeks | Senaryo | İndekssiz | İndeksli | Kat | Okunan sayfa | Plan (önce → sonra) |
|---|---|---|---:|---:|---:|---:|---|
| 1 | `Okuma_Durumu(kullanici_id, durum)` | Kütüphanem: demo okurun "bitirildi" rafı (192 kayıt) | 0,66 ms | 0,19 ms | 3,6 | 506 → 408 | PK index scan + süzme → bu indeks |
| | | Tüm okurların raf özeti | 50,6 ms | 51,7 ms | 1,0 | 2.426 → 2.426 | seq scan → seq scan |
| 2 | `Okuma_Durumu(kitap_id, durum)` | Kitap Detayı: raf sayıları (ortanca kitap) | 8,97 ms | 0,03 ms | **272** | 2.463 → 4 | seq scan → index only scan |
| | | Kitap Ara: 20 kitabın okur sayısı | 150,3 ms | 0,64 ms | **235** | 48.523 → 66 | 20 × seq scan → index only scan |
| | | Kitap Detayı: şu an okuyan sayısı (popüler kitap) | 3,92 ms | 0,61 ms | 6,4 | 2.496 → 102 | `durum` indeksi + 20 bin satır süzme → bitmap |
| 3 | `Okuma_Durumu(durum, guncelleme_tarihi)` | Son 30 günde en çok bitirilen 10 kitap | 30,6 ms | 6,8 ms | 4,5 | 2.426 → 2.450 | seq scan → bitmap index scan |
| | | Son 7 günde yarım bırakılanlar | 6,37 ms | 0,42 ms | 15 | 2.851 → 560 | başka indeks + süzme → bitmap |
| 4 | `Review(kitap_id, puan)` | Puan dağılımı (popüler kitap), `ix_review_kitap` varken | 0,18 ms | 0,04 ms | 4,3 | 258 → 3 | bitmap heap → index only scan |
| | | Aynısı, `review`'da hiç kitap indeksi yokken | 2,34 ms | 0,05 ms | **51** | 670 → 3 | seq scan → index only scan |
| | | 10+ review'lı, ortalaması ≥ 4,5 kitaplar (tüm tablo) | 20,2 ms | 17,4 ms | 1,2 | 670 → 670 | seq scan → seq scan |
| 5 | `Kitap(baslik)` | Tam başlık araması (yönetici: aynı kitap var mı?) | 0,92 ms | 0,03 ms | 31 | 687 → 9 | seq scan → bitmap index scan |
| | | Alfabetik katalog, 51. sayfa | 7,07 ms | 0,53 ms | 13 | 687 → 1.014 | seq scan + sort → index scan |
| | | İçerik araması `ILIKE '%bahçe%'` | 7,64 ms | 7,38 ms | 1,0 | 687 → 687 | seq scan → seq scan |
| 6 | `Kitap_Tur(tur_id)` | Kitabı olmayan bir tür silinirken RESTRICT denetimi | 1,09 ms | 0,02 ms | **72** | 162 → 2 | seq scan → index only scan |
| | | Bir türün en yüksek puanlı 20 kitabı | 3,85 ms | 3,04 ms | 1,3 | 849 → 851 | seq scan → bitmap (kitap yine seq scan) |

| 7 | *Ek:* `Review_Begeni(review_id)` | Kitap Detayı: popüler kitabın en çok beğenilen 3 review'u (189 review) | 605 ms | 1,8 ms | **337** | 128.378 → 636 | 189 × seq scan → index only scan |

**7. satır rapordaki listede yoktu**, uçtan uca denemede bulundu: en popüler kitabın detay sayfası 0,6 s, aynı kitabın review listesi (#12, beğeniye göre sıralı) 0,9 s sürüyordu. `review_begeni` PK'si `(kullanici_id, review_id)` `review_id` ile başlamadığı için her review'un beğeni sayısı tablonun tamamı taranarak hesaplanıyordu. İndeks V290'a eklendi (1,8 MB).

İndeks boyutları: `ix_okuma_durumu_durum_tarih` 4,4 MB · `ix_okuma_durumu_kitap_durum` 3,4 MB · `ix_okuma_durumu_kullanici_durum` 2,4 MB · `ix_review_kitap_puan` 1,2 MB · `ix_kitap_tur_tur` 272 kB · `ix_kitap_baslik` 240 kB. Toplam ~12 MB; `okuma_durumu` tablosunun kendisi 19 MB.

### Uygulama düzeyinde: Kitap Ara "en çok okunan" sıralaması

Bu ölçüm #9'daki gerçek uç nokta sorgusuyla yapıldı (filtre yok, 20.000 kitap, ilk sayfa):

| Sorgu | `(kitap_id, durum)` yok | `(kitap_id, durum)` var |
|---|---:|---:|
| İlk sürüm: kitap başına ilişkili `count(*)` alt sorgusu | **~118 s** ¹ | 55 ms |
| Düzeltilmiş: önce okur sayıları tek `GROUP BY` ile, sonra yalnızca sayfadaki 20 kitabın ayrıntıları | 228 ms | 61 ms |

¹ 2.000 kitapta 11,8 s ölçüldü; süre kitap sayısıyla doğrusal (her kitap için `okuma_durumu`'nun tamamı, 2.400 sayfa, taranıyor).

İndeks varken iki sürüm de ~60 ms. Düzeltme, indeks olmadığında sorgunun dakikalarca sürmesini engelliyor; indeks de geri kalanını 4 kat hızlandırıyor. **İkisi birlikte filtresiz arama sayfasını 2 dakikadan 0,06 saniyeye indiriyor.**

## Planlar (örnek: "şu an okuyanlar", en popüler kitap)

İndekssiz: `durum = 'okunuyor'` için `ix_okuma_durumu_durum_tarih` kullanılıyor, 20.405 satır geliyor, 20.335'i `kitap_id` ile süzülüyor. 2.426 heap sayfası okunuyor, 5,0 ms.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=70)
  Recheck Cond: (durum = 'okunuyor')
  Filter: (kitap_id = 1)
  Rows Removed by Filter: 20335
  Heap Blocks: exact=2426
  ->  Bitmap Index Scan on ix_okuma_durumu_durum_tarih (actual rows=20405)
```

İndeksli: iki koşul da indekste. Yalnızca 70 satır ve 67 sayfa okunuyor, 0,8 ms.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=70)
  Recheck Cond: ((kitap_id = 1) AND (durum = 'okunuyor'))
  Heap Blocks: exact=67
  ->  Bitmap Index Scan on ix_okuma_durumu_kitap_durum (actual rows=70)
```

## Yorum

- **En büyük kazanç `Okuma_Durumu(kitap_id, durum)` indeksinde.** Kitap başına yapılan her sorgu (detay sayfası, arama sonuçlarındaki sayılar, #10'daki kitap başına DNF oranı) bu indeks olmadan 280 bin satırı tarıyor. Sayaçlarda *index only scan* oluyor, yani tabloya hiç gidilmiyor.
- **`Review(kitap_id, puan)`** dağılımı yalnızca indeksten okuyor. Bu indeks varken V201'deki `ix_review_kitap (kitap_id)` gereksiz: `(kitap_id, puan)` onun ön ekini içeriyor. Silinmesi okuma modülünün kararı (Erhan).
- **`Kitap_Tur(tur_id)`** asıl olarak FK denetimini hızlandırıyor. PK `(kitap_id, tur_id)` `tur_id` ile başlamadığı için, indeks olmadan her tür silme işlemi `kitap_tur`'u baştan sona tarıyor. Tür filtresinde fark küçük, çünkü bir tür kitapların ~%10'unu kapsıyor ve `kitap` tablosu yine taranıyor.
- **`Kitap(baslik)`** alfabetik gezinmeyi ve tam başlık eşleşmesini hızlandırıyor. Kitap Ara'daki içerik araması (`ILIKE '%…%'`) B-tree kullanamıyor. Bunun için `pg_trgm` uzantısıyla bir GIN trigram indeksi gerekir; rapordaki liste dışında bir öneri olarak bırakıldı.
- **`Okuma_Durumu(durum, guncelleme_tarihi)`** zaman penceresi daraldıkça daha çok kazandırıyor: 30 günde 4,5 kat, 7 günde 15 kat. Pencere genişledikçe ("bitirildi" satırların %57'si) planlayıcı haklı olarak seq scan'e dönüyor.
- **`Okuma_Durumu(kullanici_id, durum)`** okur başına kayıt sayısı arttıkça işe yarıyor. Demo okurda (192 kayıt) 3,6 kat; ortalama okurda (47 kayıt) PK `(kullanici_id, kitap_id)` zaten yeterli, çünkü `durum`'u satır satır süzmek ucuz. Altı indeks içinde kazancı en düşük olan bu.
- **Tablonun tamamını okuyan toplu sorgular** (tüm okurların raf özeti, tüm kitapların ortalama puanı) indeksten etkilenmiyor. Seq scan bu sorgular için doğru plan.
