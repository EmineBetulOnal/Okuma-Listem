# #8 İndeksler ve performans analizi

Betik: [`8-indeksler.sql`](8-indeksler.sql) · İndeksler: [`V102`](../migrations/V102__katalog_indeksleri.sql) (katalog), [`V290`](../migrations/V290__okuma_indeksleri.sql) (okuma, review).
Ölçüm ortamı: PostgreSQL 16 (Docker Desktop, Windows 11), 3 Aralık 2026. Seed verisi yüklü veritabanı. Bu tablo son rapordaki (Bölüm 5.9) tabloyla aynıdır.

## Veri

| kitap | kitap_tur | okuyucu | okuma_durumu | review | review_begeni |
|---:|---:|---:|---:|---:|---:|
| 20.000 | 36.391 | 6.000 | 280.259 | 70.265 | 125.872 |

Popüler kitaplar çok daha sık okunuyor: en çok okunan kitabın 1.149 raf kaydı var, ortanca kitabın 10. Okur başına ortalama 47 kayıt; demo okur `okur` 196 kayıt.

## Yöntem

- Betik önce `VACUUM (ANALYZE)` yapar. Görünürlük haritası dolu olmazsa *index only scan* yerine tabloya da gidilir ve sonuçlar ilk otomatik VACUUM'un ne zaman çalıştığına bağlı kalır.
- Her sorgu 2 kez ısınma için, sonra 5 kez `EXPLAIN (ANALYZE, BUFFERS)` ile çalıştırılır; **medyan** süre alınır. Ölçüm sırasında uygulama servisleri durduruldu.
- Betik **üç kez** çalıştırıldı. Tablodaki her hücre bu üç medyanın ortancasıdır; kat da bu değerlerden hesaplandı.
- 1 ms'nin altındaki süreler çalıştırmadan çalıştırmaya belirgin biçimde oynuyor (ör. RESTRICT denetimi üç çalıştırmada 16, 18 ve 45 kat). Bu yüzden küçük süreler üç ondalıkla verildi ve okunan sayfa sayısı da eklendi; sayfa sayıları her çalıştırmada aynı çıktı.
- **İndekssiz** ölçümde yalnızca o satırdaki indeks bir alt-transaction içinde `DROP` edilir, ölçülür ve geri alınır. Diğer indeksler yerinde kalır; tablo, indeksin *kendi* katkısını gösterir. Betik sonda `ROLLBACK` eder, veritabanında iz bırakmaz.
- "Sayfa": sorgunun okuduğu 8 kB'lık blok sayısı (`shared hit + read`). Veri önbellekte olduğu için farkı disk değil, okunan sayfa ve satır sayısı belirliyor.

## Sonuçlar

| # | İndeks | Senaryo | İndekssiz (ms) | İndeksli (ms) | Kat | Sayfa | Plan (önce → sonra) |
|---|---|---|---:|---:|---:|---:|---|
| 1 | `Okuma_Durumu(kullanici_id, durum)` | Kütüphanem: demo okurun "bitirildi" rafı | 0,355 | 0,491 | 0,7 | 565 → 476 | PK scan + süzme → bu indeks |
| | | Tüm okurların raf özeti | 73,590 | 76,781 | 1,0 | 2.426 → 2.426 | seq scan → seq scan |
| 2 | `Okuma_Durumu(kitap_id, durum)` | Kitap Detayı: raf sayıları | 13,100 | 0,063 | **208** | 2.463 → 4 | seq scan → index only scan |
| | | Kitap Ara: 20 kitabın okur sayısı | 243,061 | 1,412 | **172** | 48.524 → 78 | 20 × seq scan → index only scan |
| | | Şu an okuyan sayısı (popüler kitap) | 6,192 | 0,931 | 6,7 | 2.494 → 123 | süzme → bitmap index scan |
| 3 | `Okuma_Durumu(durum, guncelleme_tarihi)` | Son 30 günde en çok bitirilen 10 kitap | 42,250 | 9,332 | 4,5 | 2.426 → 2.441 | seq scan → bitmap |
| | | Son 7 günde yarım bırakılanlar | 8,244 | 0,408 | 20 | 2.826 → 305 | süzme → bitmap |
| 4 | `Review(kitap_id, puan)` | Puan dağılımı (popüler kitap) | 0,194 | 0,070 | 2,8 | 213 → 3 | bitmap heap → index only scan |
| | | Aynısı, `review`'da hiç kitap indeksi yokken | 3,276 | 0,060 | **55** | 669 → 3 | seq scan → index only scan |
| 5 | `Kitap(baslik)` | Tam başlık araması | 1,613 | 0,029 | **56** | 686 → 2 | seq scan → bitmap |
| | | Alfabetik katalog, 51. sayfa | 9,674 | 1,046 | 9,2 | 686 → 1.016 | seq scan + sort → index scan |
| | | İçerik araması `ILIKE '%bahçe%'` | 10,780 | 10,949 | 1,0 | 686 → 686 | seq scan → seq scan |
| 6 | `Kitap_Tur(tur_id)` | Tür silinirken RESTRICT denetimi | 0,969 | 0,052 | 19 | 162 → 2 | seq scan → index only scan |
| | | Bir türün en yüksek puanlı 20 kitabı | 5,524 | 4,638 | 1,2 | 848 → 850 | seq scan → bitmap |
| 7 | `Review_Begeni(review_id)` | Popüler kitabın en çok beğenilen 3 review'u (271 review) | 998,694 | 2,409 | **415** | 128.922 → 593 | 271 × seq scan → index only scan |

**7. satır ilk indeks planında yoktu**, uçtan uca denemede bulundu: en popüler kitabın detay sayfası ve review listesi (beğeniye göre sıralı) çok yavaştı. `review_begeni` PK'si `(kullanici_id, review_id)` `review_id` ile başlamadığı için her review'un beğeni sayısı tablonun tamamı taranarak hesaplanıyordu. İndeks V290'a eklendi.

İndeks boyutları: `ix_okuma_durumu_durum_tarih` 5,8 MB · `ix_okuma_durumu_kitap_durum` 4,4 MB · `ix_okuma_durumu_kullanici_durum` 3,1 MB · `ix_review_begeni_review` 2,3 MB · `ix_review_kitap_puan` 1,6 MB · `ix_kitap_baslik` 448 kB · `ix_kitap_tur_tur` 320 kB.

### Uygulama düzeyinde: Kitap Ara "en çok okunan" sıralaması

Bu ölçüm geliştirme sırasında (28.11.2026), #9'daki gerçek uç nokta sorgusuyla yapıldı (filtre yok, 20.000 kitap, ilk sayfa). Yukarıdaki tablodan ayrı bir ölçümdür.

| Sorgu | `(kitap_id, durum)` yok | `(kitap_id, durum)` var |
|---|---:|---:|
| İlk sürüm: kitap başına ilişkili `count(*)` alt sorgusu | **~118 s** ¹ | 55 ms |
| Düzeltilmiş: önce okur sayıları tek `GROUP BY` ile, sonra yalnızca sayfadaki 20 kitabın ayrıntıları | 228 ms | 61 ms |

¹ 2.000 kitapta 11,8 s ölçüldü; süre kitap sayısıyla doğrusal (her kitap için `okuma_durumu`'nun tamamı, 2.400 sayfa, taranıyor).

İndeks varken iki sürüm de ~60 ms. Düzeltme, indeks olmadığında sorgunun dakikalarca sürmesini engelliyor; indeks de geri kalanını 4 kat hızlandırıyor. **İkisi birlikte filtresiz arama sayfasını 2 dakikadan 0,06 saniyeye indiriyor.**

## Plan örneği: "şu an okuyanlar", en popüler kitap

Süreler tablodaki medyanlardır; plan çıktıları tek bir çalıştırmadan alındı.

İndekssiz (6,192 ms): `durum = 'okunuyor'` için `ix_okuma_durumu_durum_tarih` kullanılıyor, 20.430 satır geliyor, 20.339'u `kitap_id` ile süzülüyor. 2.424 heap sayfası okunuyor.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=91)
  Recheck Cond: (durum = 'okunuyor')
  Filter: (kitap_id = 1)
  Rows Removed by Filter: 20339
  Heap Blocks: exact=2424
  ->  Bitmap Index Scan on ix_okuma_durumu_durum_tarih (actual rows=20430)
```

İndeksli (0,931 ms): iki koşul da indekste. Yalnızca 91 satır ve 88 heap sayfası okunuyor.

```
Bitmap Heap Scan on okuma_durumu od (actual rows=91)
  Recheck Cond: ((kitap_id = 1) AND (durum = 'okunuyor'))
  Heap Blocks: exact=88
  ->  Bitmap Index Scan on ix_okuma_durumu_kitap_durum (actual rows=91)
```

## Yorum

- **En büyük kazançlar ters yöndeki aramalarda.** `Review_Begeni(review_id)` (415 kat) ve `Okuma_Durumu(kitap_id, durum)` (208 / 172 kat), PK'nin ikinci sütunuyla yapılan aramaları karşılıyor. Kitap başına yapılan her sorgu (detay sayfası, arama sonuçlarındaki sayılar, kitap başına DNF oranı) bu indeks olmadan 280 bin satırı tarıyor. Sayaçlarda *index only scan* oluyor, yani tabloya hiç gidilmiyor.
- **`Review(kitap_id, puan)`** dağılımı yalnızca indeksten okuyor. Bu indeks varken V201'deki `ix_review_kitap (kitap_id)` gereksiz: `(kitap_id, puan)` onun ön ekini içeriyor. Kaldırılması yeni bir migration ile yapılabilir.
- **`Kitap_Tur(tur_id)`** asıl olarak FK denetimini hızlandırıyor. PK `(kitap_id, tur_id)` `tur_id` ile başlamadığı için, indeks olmadan her tür silme işlemi `kitap_tur`'u baştan sona tarıyor. Tür filtresinde fark küçük, çünkü bir tür kitapların ~%10'unu kapsıyor ve `kitap` tablosu yine taranıyor.
- **`Kitap(baslik)`** alfabetik gezinmeyi ve tam başlık eşleşmesini hızlandırıyor. Kitap Ara'daki içerik araması (`ILIKE '%…%'`) B-tree kullanamıyor. Bunun için `pg_trgm` uzantısıyla bir GIN trigram indeksi gerekir; geliştirme önerisi olarak bırakıldı.
- **`Okuma_Durumu(durum, guncelleme_tarihi)`** zaman penceresi daraldıkça daha çok kazandırıyor: 30 günde 4,5 kat, 7 günde 20 kat. Pencere genişledikçe ("bitirildi" satırların %57'si) planlayıcı haklı olarak seq scan'e dönüyor.
- **`Okuma_Durumu(kullanici_id, durum)` bu veri boyutunda kazanç sağlamıyor** (0,7 kat; fark ölçüm gürültüsü içinde, sayfa 565 → 476). PK `(kullanici_id, kitap_id)` olduğu için tek bir okurun satırları indeks olmadan da PK üzerinden bulunuyor; okurun birkaç yüz satırı içinde `durum` süzmesi çok ucuz. İndeks, okur başına kayıt arttığında durum filtresini ve raf sayaçlarını indeksten karşılamak için tutuldu.
- **Tablonun tamamını okuyan toplu sorgular** (tüm okurların raf özeti) indeksten etkilenmiyor. Seq scan bu sorgular için doğru plan.
