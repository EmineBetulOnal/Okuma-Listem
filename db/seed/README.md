# Seed verisi (#7)

Migration'lar uygulandıktan sonra, depo kökünden **tek komut**:

```powershell
docker compose -f deploy/docker-compose.yml run --rm seed
```

- Temiz veritabanı ister (katalog ve okuyucu tabloları boş). Sıfırlamak için: `docker compose -f deploy/docker-compose.yml down -v`
- Tek transaction: bir hata olursa hiçbir şey yazılmaz. Süre ~40 sn (öneri MV yenilemesi dahil).
- `setseed` ile her çalıştırmada aynı veri üretilir.
- Bağımlılık: #2 (V0xx), #6 (V1xx), #11 (V2xx) migration'ları. #14 varsa sonda `fn_oneri_mv_yenile()` çağrılır.

## Hesaplar

Seed'deki tüm hesapların şifresi **`okuma123`**.

| Kullanıcı adı | Rol | Not |
|---|---|---|
| `okur` | okuyucu | çok aktif demo okur (~130 kitaplık raf) |
| `yonetici1` … `yonetici3` | yönetici | |
| `<ad>_<soyad><n>` | okuyucu | ör. `halide_korkmaz2` |

## Hacim (varsayılan)

| Tablo | Satır |
|---|---:|
| tur / yayinevi / yazar / kitap | 30 / 150 / 4.000 / 20.000 |
| kitap_yazar / kitap_tur | ~23 bin / ~36 bin |
| okuyucu / yonetici | 6.000 / 3 |
| kullanici_ilgi / takip / okuma_hedefi | ~17 bin / ~46 bin / ~3,6 bin |
| **okuma_durumu** | **~278 bin** (bitirildi %56, TBR %27, DNF %8,5, okunuyor %8) |
| review / review_begeni | ~69 bin / ~127 bin |
| okuma_listesi / liste_kitap | ~4 bin / ~40 bin |

Hacimler psql değişkenleriyle değiştirilebilir: `psql -v okur_sayisi=1000 -v okuma_hedefi=50000 -f db/seed/seed.sql`

## Verinin gerçekçiliği

- Popüler kitaplar (küçük `kitap_id`) çok daha sık okunur; seçimlerin %60'ı okurun ilgi türlerinden gelir (öneri sistemi için anlamlı benzerlik).
- Okur aktifliği çarpık: çoğu okurun 20–50 kitabı, az sayıda okurun 100+ kitabı var.
- Her kitabın bir DNF eğilimi var; DNF oranı raporu (#10) için kitaplar arasında fark oluşur.
- Tarihler son 3 yıla yayılır: rafa ekleme ≥ kayıt, başlama ≤ bitiş ≤ bugün, `guncelleme_tarihi` ≥ rafa ekleme.
- Review puanı kitabın "kalitesine" yakın; DNF review'ları daha düşük. Kendi review'unu beğenme yok.
- Ortalama puan trigger'ı yükleme sırasında kapatılır, ortalama sonda tek seferde hesaplanır.
