# İstatistik Raporları (#10)

Yönetici menüsündeki **İstatistik Raporları** sayfası (`/yonetim/istatistik`) ve catalog-service uç noktaları.
Sorgular: [`IstatistikEndpoints.cs`](../src/Services/Catalog/Endpoints/IstatistikEndpoints.cs) · Sayfa: [`IstatistikRaporlari.tsx`](../frontend/src/pages/yonetim/IstatistikRaporlari.tsx)

Tüm uç noktalar yöneticiye açık (rol veritabanından okunur; okuyucu 403 alır). Ortak parametreler:

| Parametre | Anlamı | Varsayılan |
|---|---|---|
| `gun` | Dönem: son N gün (1–3650). Verilmezse tüm zamanlar | tüm zamanlar |
| `limit` | Satır sayısı (1–100) | 10 |

## Raporlar

| Uç nokta (`/api/catalog/yonetim/istatistik/…`) | Rapor | Tanım | Dönem neye göre? |
|---|---|---|---|
| `ozet` | Genel sayılar | Kitap, okuyucu, raf kaydı, şu an okunan, bitirilen, review sayısı ve genel DNF oranı | dönemsiz |
| `populer-kitaplar` | En popüler kitaplar | Dönemde kitabı rafına ekleyen okur sayısı (TBR dahil). Yanında okuyan, bitiren, bırakan sayısı ve ortalama puan | `okuma_durumu.eklenme_tarihi` |
| `dnf-oranlari?enAz=20` | En yüksek DNF oranı | **DNF oranı = yarım bırakan / (bitiren + yarım bırakan).** Az okunan kitaplarda %100 gibi yanıltıcı oranlar çıkmasın diye en az `enAz` bitiren/bırakan şartı aranır | `okuma_durumu.bitis_tarihi` (bitirme ya da bırakma günü) |
| `turler` | Tür bazında okuma | Her tür için: türdeki kitapların raf kaydı, farklı okur sayısı, bitirilen, bırakılan, DNF oranı, türdeki review'ların ortalaması, türle ilgilenen okur sayısı (`kullanici_ilgi`) | `okuma_durumu.guncelleme_tarihi` (son durum değişikliği) |
| `aktif-okurlar` | En aktif okurlar | Dönemde bitirdiği kitap sayısı; eşitlikte okunan toplam sayfa. Yanında dönemde yazdığı review sayısı, review'larının aldığı toplam beğeni ve son giriş | `okuma_durumu.bitis_tarihi`, `review.olusturma_tarihi` |

Notlar:
- Bir kitap birden çok türde olabildiği için tür raporundaki toplamlar genel toplamdan büyüktür.
- Kitap puanı olarak `kitap.ortalama_puan` (trigger ile tutulan, V202) kullanılır; review'lar yeniden ortalanmaz. Tek istisna tür ortalaması: o, türdeki tüm review'ların ortalamasıdır, kitap ortalamalarının ortalaması değil.
- "En aktif okurlar" gizli profilleri de gösterir, çünkü rapor yalnızca yöneticiye açık.

## Performans

#7 seed verisiyle (20.000 kitap, 6.000 okuyucu, 280 bin raf kaydı, 70 bin review), #8 indeksleri yüklüyken. Süreler uç noktanın uçtan uca yanıt süresi (HTTP + sorgu + JSON), 5 ölçümün medyanı:

| Uç nokta | Tüm zamanlar | Son 30 gün (DNF: 90) |
|---|---:|---:|
| `ozet` | 28 ms | — |
| `populer-kitaplar` | 53 ms | 37 ms |
| `dnf-oranlari` | 46 ms | 39 ms |
| `turler` | 419 ms | 141 ms |
| `aktif-okurlar` | 96 ms | 78 ms |

- **Popüler ve DNF:** önce `okuma_durumu` kitap başına gruplanır, `LIMIT` uygulanır, ardından yalnızca seçilen 10 kitap için `kitap` ve yazarlar birleştirilir. Böylece yazar listesi 20.000 kitap için değil 10 kitap için hesaplanır.
- **Tür raporu en ağır olanı:** `kitap_tur ⋈ okuma_durumu` birleşimi ~563 bin satır üretir (kitap başına ortalama 1,8 tür; popüler kitapların türleri daha çok okunuyor) ve `count(DISTINCT kullanici_id)` bunları sıralamayı gerektirir. Yönetici raporu için kabul edilebilir bir süre. Daha fazla veride materialized view (ör. gecelik yenilenen `tur_istatistik_mv`) önerilir.
- Dönem daraldıkça `okuma_durumu (durum, guncelleme_tarihi)` indeksi (#8) devreye girer (tür raporu: 419 → 141 ms).

## Örnek çıktı (son 30 gün, ilk 3)

En popüler kitaplar:

| Kitap | Okur | Okuyor | Bitirdi | Bıraktı | Puan |
|---|---:|---:|---:|---:|---:|
| Bir Harita Hikâyesi | 81 | 36 | 14 | 3 | 4,49 |
| Sisli Orman | 54 | 17 | 18 | 0 | 4,31 |
| Sisli Göl Üzerine | 45 | 25 | 5 | 0 | 4,25 |

Son 30 günde rafa eklenenlerin çoğu henüz okunuyor ya da okunacak durumda; bitiren sayısı bu yüzden düşük.

Sayılar seed verisinden gelir; seed her çalıştırıldığında küçük farklar olabilir.
