# Seed verisi (#7)

Migration'lar uygulandıktan sonra, depo kökünden **tek komut**:

```powershell
docker compose -f deploy/docker-compose.yml run --rm seed
```

- Temiz veritabanı ister (katalog ve okuyucu tabloları boş). Sıfırlamak için: `docker compose -f deploy/docker-compose.yml down -v`
- Tek transaction: bir hata olursa hiçbir şey yazılmaz. Süre ~40 sn (öneri MV yenilemesi dahil).
- `setseed` ile her çalıştırmada aynı dağılım üretilir. Satırların işlenme sırası sorgu planına bağlı olduğu için bazı tablolarda sayılar çalıştırmalar arasında birkaç yüz satır farklı olabilir (ör. review ~70,2–70,4 bin).
- Bağımlılık: #2 (V0xx), #6 (V1xx), #11 (V2xx) migration'ları. #14 varsa sonda `fn_oneri_mv_yenile()` çağrılır.

## Hesaplar

Seed'deki tüm hesapların şifresi **`okuma123`**.

| Kullanıcı adı | Rol | Not |
|---|---|---|
| `okur` | okuyucu | çok aktif demo okur (~190 kitaplık raf) |
| `yonetici1` … `yonetici3` | yönetici | |
| `<ad>_<soyad><n>` | okuyucu | ör. `halide_korkmaz2` |

## Hacim (varsayılan)

| Tablo | Satır |
|---|---:|
| tur / yayinevi / yazar / kitap | 30 / 150 / 4.000 / 20.000 |
| kitap_yazar / kitap_tur | ~23 bin / ~36 bin |
| okuyucu / yonetici | 6.000 / 3 |
| kullanici_ilgi / takip / okuma_hedefi | ~17 bin / ~46 bin / ~3,3 bin |
| **okuma_durumu** | **~280 bin** (bitirildi %57, TBR %27, DNF %8,5, okunuyor %7) |
| review / review_begeni | ~70 bin / ~126 bin |
| okuma_listesi / liste_kitap | ~4 bin / ~37 bin |

Hacimler psql değişkenleriyle değiştirilebilir: `psql -v okur_sayisi=1000 -v okuma_hedefi=50000 -f db/seed/seed.sql`

## Verinin gerçekçiliği

- Popüler kitaplar (küçük `kitap_id`) çok daha sık okunur; seçimlerin %60'ı okurun ilgi türlerinden gelir (öneri sistemi için anlamlı benzerlik).
- Okur başına kitap sayısı aktifliğe ve üyelik süresine bağlı: ortanca raf 21 kitap, en dolu raf ~300; yeni üyelerin rafı küçük.
- Her kitabın bir DNF eğilimi var; DNF oranı raporu (#10) için kitaplar arasında fark oluşur.
- Tarihler son 3 yıla yayılır: rafa ekleme ≥ kayıt, başlama ≤ bitiş ≤ bugün, `guncelleme_tarihi` ≥ rafa ekleme. Bitiş günü bugünden sonraya düşen okuma "okunuyor" sayılır (bugüne sabitlenmez; dönemsel raporlarda sahte yığılma olmaz).
- Review puanı kitabın "kalitesine" yakın; DNF review'ları daha düşük. Kendi review'unu beğenme yok.
- Ortalama puan trigger'ı yükleme sırasında kapatılır, ortalama sonda tek seferde hesaplanır.
