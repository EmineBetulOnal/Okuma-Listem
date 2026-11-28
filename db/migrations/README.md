# Migration'lar

Dosya adı: `V<numara>__<aciklama>.sql` (ör. `V101__katalog_tablolari.sql`). DbUp dosyaları **ada göre** sıralı çalıştırır.

| Aralık | Sahibi |
|---|---|
| `V001–V099` | Emine Betül – kullanıcı/sosyal tabloları, roller |
| `V100–V199` | Burak – katalog tabloları, indeksler |
| `V200–V299` | Erhan – okuma/review/liste tabloları, trigger, view |

Kurallar:
- Çalışmış bir migration dosyası **düzenlenmez**; değişiklik için yeni dosya eklenir.
- Her dosya kendi transaction'ında çalışır; hata olursa o dosya geri alınır.
- Yetkiler (`V002`): yeni her tabloda `rol_admin` tam CRUD, `rol_okuyucu` yalnızca `SELECT` yetkisini otomatik alır. Okuyucunun yazacağı tablolarda yazma yetkisi, tabloyu oluşturan migration'da `GRANT` ile açıkça verilir.
- Alt sınıflar (`V001`): `kullanici` satırı, `okuyucu` veya `yonetici` satırıyla **aynı transaction'da** eklenmelidir; aksi halde `COMMIT` hata verir (seed dahil).
- Lokal çalıştırma: `docker compose -f deploy/docker-compose.yml run --rm migrator`
