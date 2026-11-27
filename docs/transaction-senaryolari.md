# Transaction senaryoları (#13)

Kod: [`src/Services/Reading/Islemler/OkumaIslemleri.cs`](../src/Services/Reading/Islemler/OkumaIslemleri.cs)
Testler: [`tests/OkumaListem.Reading.Tests`](../tests/OkumaListem.Reading.Tests)

Üç senaryonun her biri tek bir `BEGIN … COMMIT` bloğudur. Herhangi bir adım hata verirse COMMIT'e ulaşılmaz. Transaction dispose edilirken `ROLLBACK` çalışır ve veritabanında hiçbir değişiklik kalmaz. Bu, servisin `IslemHatasi` ile kendisinin durdurduğu durumlar (404 / 409) için de geçerlidir.

`kitap.ortalama_puan` değerini servis değil `trg_review_ortalama_puan` trigger'ı (V202) hesaplar. Trigger, review INSERT / UPDATE / DELETE deyiminin içinde, yani aynı transaction'da çalışır. Bu yüzden ROLLBACK ortalama puanı da eski haline getirir.

## 1. Kitabı bitir ve değerlendir

`POST /api/reading/kitaplar/{kitapId}/bitir` · body `{ puan, metin?, bitisTarihi? }`

```sql
BEGIN;
SELECT 1 FROM kitap WHERE kitap_id = :kitap;                     -- yoksa 404, ROLLBACK
INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum, bitis_tarihi)
VALUES (:me, :kitap, 'bitirildi', COALESCE(:bitis, current_date))
ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET durum = 'bitirildi', bitis_tarihi = …;   -- adım: raf
INSERT INTO review (kullanici_id, kitap_id, puan, metin) VALUES (:me, :kitap, :puan, :metin)
ON CONFLICT (kullanici_id, kitap_id) DO UPDATE SET puan = EXCLUDED.puan, metin = EXCLUDED.metin;
                                                                 -- adım: review (trigger → ortalama_puan)
SELECT ortalama_puan FROM kitap WHERE kitap_id = :kitap;         -- adım: ortalama
COMMIT;
```

Doğal hata örneği: bitiş tarihi başlama tarihinden önceyse `ck_okuma_durumu_tarih_sira` hata verir. Bu durumda review de kaydedilmez.

## 2. Review sil

`DELETE /api/reading/kitaplar/{kitapId}/review` (okuyucu kendi review'unu siler)
`DELETE /api/reading/yonetim/reviewlar/{reviewId}` (yönetici, moderasyon)

```sql
BEGIN;
SELECT review_id, kitap_id FROM review WHERE … FOR UPDATE;       -- yoksa 404; kilit: bu sırada beğeni eklenemez
DELETE FROM review_begeni WHERE review_id = :id;                 -- adım: begeniler
DELETE FROM review WHERE review_id = :id;                        -- adım: review (trigger → ortalama_puan)
SELECT ortalama_puan FROM kitap WHERE kitap_id = :kitap;         -- adım: ortalama (son review gidince NULL)
COMMIT;
```

Beğeniler FK'deki `ON DELETE CASCADE` ile de silinirdi. Burada senaryonun adımları görünsün diye açıkça siliniyor.

## 3. Listeye ekle

`POST /api/reading/listeler/{listeId}/kitaplar` · body `{ kitapId, sira? }` (sira verilmezse sona eklenir)

```sql
BEGIN;
SELECT 1 FROM okuma_listesi WHERE liste_id = :liste AND kullanici_id = :me FOR UPDATE;  -- yoksa 404
SELECT count(*), bool_or(kitap_id = :kitap) FROM liste_kitap WHERE liste_id = :liste;  -- zaten varsa 409
UPDATE liste_kitap SET sira = sira + 1 WHERE liste_id = :liste AND sira >= :sira;      -- adım: kaydir
INSERT INTO liste_kitap (liste_id, kitap_id, sira) VALUES (:liste, :kitap, :sira);     -- adım: liste_kitap
INSERT INTO okuma_durumu (kullanici_id, kitap_id, durum) VALUES (:me, :kitap, 'TBR')
ON CONFLICT DO NOTHING;                                                                -- adım: tbr
COMMIT;
```

* Liste satırı `FOR UPDATE` ile kilitlenir. Aynı listeye aynı anda iki ekleme yapılırsa ikincisi birincinin COMMIT'ini bekler, böylece sıralar çakışmaz.
* `uq_liste_kitap_sira` kısıtı `DEFERRABLE` tanımlı. Bu yüzden toplu `sira + 1` kaydırması satır satır değil, deyim sonunda denetlenir.
* Doğal hata örneği: kitap yoksa INSERT FK hatası (23503) verir. Bu durumda önceki adımdaki kaydırma da geri alınır.

## ROLLBACK testleri

Her senaryo adımının sonunda `IHataNoktasi.AdimAsync(adim, conn, tx)` çağrılır. Production'da bu çağrı boştur (`HataNoktasiYok`). Testlerdeki `HataEnjektoru`, hedeflenen adımda **aynı transaction içinde** gerçek bir veritabanı hatası üretir (`SELECT 1/0`, 22012). Transaction "aborted" durumuna düşer ve COMMIT'e ulaşılmaz.

Her test önce veritabanının anlık görüntüsünü alır. Bu görüntü, senaryoların dokunduğu tabloların (`kitap`, `okuma_durumu`, `review`, `review_begeni`, `okuma_listesi`, `liste_kitap`) tüm satırlarının ve tüm sütunlarının JSON halidir. Test, hatadan sonra görüntünün **birebir aynı** olduğunu doğrular.

| Senaryo | Hata enjekte edilen adımlar | Doğal hata testleri |
|---|---|---|
| Bitir ve değerlendir | `raf`, `review`, `ortalama` | CHECK ihlali (bitiş < başlama) |
| Review sil (okuyucu ve moderasyon) | `begeniler`, `review`, `ortalama` | başkasının review'u → 404 |
| Listeye ekle | `kaydir`, `liste_kitap`, `tbr` | olmayan kitap → FK ihlali, kaydırma geri alınır |

Başarılı yol testleri adımların sırasını, ortalama puanın yeni değerini, liste sıralarını ve TBR eklenmesini doğrular. Toplam 29 test var.
