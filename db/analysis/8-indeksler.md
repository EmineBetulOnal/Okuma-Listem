# #8 İndeksler ve performans analizi

Betik: [`8-indeksler.sql`](8-indeksler.sql) · İndeksler: [`V102`](../migrations/V102__katalog_indeksleri.sql) (katalog), [`V290`](../migrations/V290__okuma_indeksleri.sql) (okuma, review).
Ölçüm ortamı: PostgreSQL 16 (Docker Desktop, Windows 11), 28.11.2026, #7 seed verisi.

## Veri

| kitap | kitap_tur | okuyucu | okuma_durumu | review |
|---:|---:|---:|---:|---:|
| 20.000 | 36.391 | 6.000 | 277.720 | 68.767 |

Popüler kitaplar çok daha sık okunuyor: en çok okunan kitabın 1.204 raf kaydı var, ortanca kitabın yaklaşık 10.

## Yöntem

- Her sorgu 2 kez ısınma için, sonra 5 kez `EXPLAIN (ANALYZE, BUFFERS)` ile çalıştırılır; **medyan** süre raporlanır. Bütün veri önbellekte (tablolar küçük), yani fark disk değil, okunan sayfa ve satır sayısından geliyor.
- **İndekssiz** ölçümde yalnızca o satırdaki indeks bir alt-transaction içinde `DROP` edilir, ölçülür ve geri alınır. Diğer indeksler yerinde kalır; tablo, indeksin *kendi* katkısını gösterir. Betik sonda `ROLLBACK` eder, veritabanında iz bırakmaz.
- "Sayfa": sorgunun okuduğu 8 kB'lık blok sayısı (`shared hit + read`).

## Sonuçlar (son rapordaki maliyet karşılaştırma tablosu)

| # | İndeks | Senaryo | İndekssiz | İndeksli | Kat | Okunan sayfa (önce → sonra) | Plan (önce → sonra) |
|---|---|---|---:|---:|---:|---:|---|
| 1 | `Okuma_Durumu(kullanici_id, durum)` | Kütüphanem: okurun "bitirildi" rafı | 0,15 ms | 0,18 ms | 0,8 | 342 → 280 | PK index scan → bu indeks |
| | | Tüm okurların raf özeti | 53,5 ms | 53,3 ms | 1,0 | 2.402 → 2.402 | seq scan → seq scan |
| 2 | `Okuma_Durumu(kitap_id, durum)` | Kitap Detayı: raf sayıları (ortanca kitap) | 11,9 ms | 0,02 ms | **518** | 2.439 → 4 | seq scan → index only scan |
| | | Kitap Ara: 20 kitabın okur sayısı | 148,0 ms | 0,85 ms | **175** | 48.047 → 73 | 20 × seq scan → index only scan |
| | | Kitap Detayı: şu an okuyan sayısı (popüler kitap) | 5,5 ms | 0,92 ms | 6,0 | 2.466 → 126 | `durum` indeksi + 22 bin satır süzme → bitmap |
| 3 | `Okuma_Durumu(durum, guncelleme_tarihi)` | Son 30 günde en çok bitirilen 10 kitap | 35,8 ms | 15,2 ms | 2,4 | 2.402 → 2.449 | seq scan → bitmap index scan |
| | | Son 7 günde yarım bırakılanlar | 7,0 ms | 2,8 ms | 2,5 | 2.702 → 2.071 | başka indeks + süzme → bitmap |
| 4 | `Review(kitap_id, puan)` | Puan dağılımı (popüler kitap), `ix_review_kitap` varken | 0,17 ms | 0,04 ms | 4,1 | 234 → 3 | bitmap heap → index only scan |
| | | Aynısı, `review`'da hiç kitap indeksi yokken | 2,24 ms | 0,04 ms | **59** | 654 → 3 | seq scan → index only scan |
| | | 10+ review'lı, ortalaması ≥ 4,5 kitaplar (tüm tablo) | 16,0 ms | 16,8 ms | 1,0 | 654 → 654 | seq scan → seq scan |
| 5 | `Kitap(baslik)` | Tam başlık araması (yönetici: aynı kitap var mı?) | 0,92 ms | 0,03 ms | 30 | 684 → 9 | seq scan → bitmap index scan |
| | | Alfabetik katalog, 51. sayfa | 7,4 ms | 0,48 ms | 15 | 684 → 1.016 | seq scan + sort → index scan |
| | | İçerik araması `ILIKE '%bahçe%'` | 7,5 ms | 7,0 ms | 1,0 | 684 → 684 | seq scan → seq scan |
| 6 | `Kitap_Tur(tur_id)` | Kitabı olmayan bir tür silinirken RESTRICT denetimi | 0,89 ms | 0,01 ms | **68** | — | seq scan → index scan |
| | | Bir türün en yüksek puanlı 20 kitabı | 3,4 ms | 3,3 ms | 1,0 | 846 → 849 | seq scan → bitmap (kitap yine seq scan) |

İndeks boyutları: `ix_okuma_durumu_durum_tarih` 4,4 MB · `ix_okuma_durumu_kitap_durum` 3,5 MB · `ix_okuma_durumu_kullanici_durum` 2,4 MB · `ix_review_kitap_puan` 1,2 MB · `ix_kitap_tur_tur` 272 kB · `ix_kitap_baslik` 240 kB. Toplam ~12 MB; `okuma_durumu` tablosunun kendisi 19 MB.

### Uygulama düzeyinde: Kitap Ara "en çok okunan" sıralaması

Bu ölçüm #9'daki gerçek uç nokta sorgusuyla yapıldı (filtre yok, 20.000 kitap, ilk sayfa):

| Sorgu | `(kitap_id, durum)` yok | `(kitap_id, durum)` var |
|---|---:|---:|
| İlk sürüm: kitap başına ilişkili `count(*)` alt sorgusu | **120 s** | 74 ms |
| Düzeltilmiş: önce okur sayıları tek `GROUP BY` ile, sonra yalnızca sayfadaki 20 kitabın ayrıntıları | 235 ms | **56 ms** |

İlk sürüm 20.000 kitabın her biri için `okuma_durumu` tablosunun tamamını (2.400 sayfa) tarıyordu. Bu indeksin ve sorgu düzeltmesinin ayrı ayrı etkisini en açık gösteren örnek bu: **ikisi birlikte 120 saniyeyi 56 ms'ye indiriyor.**

## Planlar (örnek: "şu an okuyanlar", popüler kitap)

İndekssiz: `durum = 'okunuyor'` için `ix_okuma_durumu_durum_tarih` kullanılıyor ve 22.188 satır geliyor, sonra 22.095'i `kitap_id` ile süzülüyor. 2.400 heap sayfası okunuyor, 6,0 ms.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=93)
  Recheck Cond: (durum = 'okunuyor')
  Filter: (kitap_id = 1)
  Rows Removed by Filter: 22095
  Heap Blocks: exact=2400
  ->  Bitmap Index Scan on ix_okuma_durumu_durum_tarih (actual rows=22188)
```

İndeksli: iki koşul da indekste. Yalnızca 93 satır ve 94 sayfa okunuyor, 1,0 ms.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=93)
  Recheck Cond: ((kitap_id = 1) AND (durum = 'okunuyor'))
  Heap Blocks: exact=91
  ->  Bitmap Index Scan on ix_okuma_durumu_kitap_durum (actual rows=93)
```

## Yorum

- **En büyük kazanç `Okuma_Durumu(kitap_id, durum)` indeksinde.** Kitap başına yapılan her sorgu (detay sayfası, arama sonuçlarındaki sayılar, #10'daki kitap başına DNF oranı) bu indeks olmadan 278 bin satırı tarıyor. Sayaçlarda *index only scan* oluyor, yani tabloya hiç gidilmiyor.
- **`Review(kitap_id, puan)`** dağılımı indeksten okuyor (index only scan). Bu indeks varken V201'deki `ix_review_kitap (kitap_id)` gereksiz: `(kitap_id, puan)` onun ön ekini içeriyor. Silinmesi okuma modülünün kararı (Erhan).
- **`Kitap_Tur(tur_id)`** asıl olarak FK denetimini hızlandırıyor: PK `(kitap_id, tur_id)` `tur_id` ile başlamadığı için, indeks olmadan her tür silme işlemi `kitap_tur`'u baştan sona tarıyor. Tür filtresinde fark küçük, çünkü bir tür kitapların ~%10'unu kapsıyor ve `kitap` tablosu yine taranıyor.
- **`Kitap(baslik)`** alfabetik gezinmeyi ve tam başlık eşleşmesini hızlandırıyor. Kitap Ara'daki içerik araması (`ILIKE '%…%'`) B-tree kullanamıyor. Bunun için `pg_trgm` uzantısıyla bir GIN trigram indeksi gerekir; rapordaki liste dışında bir öneri olarak bırakıldı.
- **`Okuma_Durumu(durum, guncelleme_tarihi)`** zaman penceresi daraldıkça daha çok kazandırıyor (7 gün: 2,5 kat). Bu veride "bitirildi" satırların %57'si; pencere genişleyince planlayıcı haklı olarak seq scan'e dönüyor.
- **`Okuma_Durumu(kullanici_id, durum)` bu veri boyutunda ölçülebilir bir kazanç sağlamıyor.** PK `(kullanici_id, kitap_id)` okurun satırlarını zaten buluyor; okur başına ortalama 46 satır olduğu için `durum`'u satır satır süzmek ucuz. İndeks raporda olduğu için eklendi; çok aktif okurlarda (binlerce raf kaydı) fark açılır. Yazma maliyeti ve 2,4 MB yer kaplaması karşılığında kazancı en düşük indeks bu.
- **Tablonun tamamını okuyan toplu sorgular** (tüm okurların raf özeti, tüm kitapların ortalama puanı) indeksten etkilenmiyor. Seq scan bu sorgular için doğru plan.
