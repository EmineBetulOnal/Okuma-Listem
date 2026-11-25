# Okuma Listem – Mimari Taslak, Issue ve Branch Planı

> Ekip: **Burak Bingöl (BB)** · **Emine Betül Önal (EBÖ)** · **Erhan Hıdır Mersin (EHM)**

---

## 1. Mimari özet

| Konu | Karar |
|---|---|
| Backend / API | C# .NET 10 (LTS), ASP.NET Core Minimal API |
| Veri erişimi | Npgsql + Dapper (ham SQL; rapordaki sorgular/transaction'lar birebir görünür) |
| Veritabanı | **Tek, ortak PostgreSQL 16 veritabanı.** Tüm servisler aynı şemayı kullanır; şema ekipçe paylaşılır. |
| Kuyruk | RabbitMQ (topic exchange `okuma.events`) |
| Gateway | YARP + JWT doğrulama (roller: `okuyucu`, `yonetici`) |
| Frontend | React + Vite + TypeScript (nginx container'ı) |
| Çalıştırma | Geliştirme: `docker compose up` · Dağıtım: Kubernetes + Helm umbrella chart |

**Servisler:** `gateway`, `identity-service`, `catalog-service`, `reading-service`, `social-service`, `worker`, `frontend` — hepsi aynı PostgreSQL'e bağlanır.

```
Browser → frontend → gateway ─┬─ identity ─┐
                              ├─ catalog  ─┤
                              ├─ reading  ─┼──► PostgreSQL (ortak)
                              └─ social   ─┤
             reading/social ──► RabbitMQ ──► worker ─┘
```

### Depo yapısı

```
Okuma-Listem/
├─ src/Shared/          # ortak kütüphane (DB, JWT, RabbitMQ, event DTO'ları)
├─ src/Gateway/
├─ src/Services/        # Identity, Catalog, Reading, Social
├─ src/Workers/Worker/
├─ src/Tools/Migrator/  # db/migrations/*.sql dosyalarını DbUp ile uygular
├─ frontend/
├─ db/migrations/       # numaralı SQL dosyaları (aşağıdaki aralıklara bakın)
├─ db/seed/
├─ db/analysis/         # EXPLAIN ANALYZE çıktıları
└─ deploy/              # docker-compose.yml, helm/
```

### Ortak veritabanında çakışmayı önleme

Herkes aynı `db/migrations/` klasörüne yazar; dosya numaraları kişiye göre ayrılmıştır:

| Aralık | Sahibi | İçerik |
|---|---|---|
| `V001–V099` | EBÖ | kullanıcı/sosyal tabloları, roller |
| `V100–V199` | BB | katalog tabloları, indeksler |
| `V200–V299` | EHM | okuma/review/liste tabloları, trigger, view |

Mevcut bir migration dosyası düzenlenmez; değişiklik her zaman yeni dosyayla yapılır.

---

## 2. Issue listesi

### Emine Betül Önal

| # | Issue | Branch | Kapsam |
|---|---|---|---|
| 1 | Proje iskeleti ve ortak altyapı | — (doğrudan `main`) | .NET solution, `Shared` kütüphanesi, migration runner (DbUp), React/Vite iskeleti + rol bazlı menü, `docker-compose.yml`, GitHub Actions CI |
| 2 | Kullanıcı tabloları ve DB rolleri | `db/2-kullanici-ve-roller` | `Kullanici`, `Okuyucu`, `Yonetici`, `Takip`, `Kullanici_Ilgi` DDL + kısıtlar (kendini takip edemez); `rol_admin`, `rol_okuyucu` GRANT/REVOKE |
| 3 | Kimlik servisi ve gateway | `feature/3-identity-gateway` | Kayıt (Kullanici+Okuyucu tek transaction), giriş (BCrypt + JWT), şifre değiştir, profil düzenle, admin kullanıcı ara/sil; YARP gateway; Giriş/Kayıt/Profil sayfaları |
| 4 | Sosyal servis | `feature/4-social` | Takip et/bırak, kullanıcı arama, ilgi türleri, akış (takip edilenlerin son durum değişiklikleri + review'ları), profil istatistikleri; Sosyal sayfası |
| 5 | Kubernetes ve Helm | `infra/5-helm-k8s` | Umbrella chart, servis başına Deployment/Service/ConfigMap/Secret, Ingress, Postgres/RabbitMQ subchart'ları, migration+seed hook Job'ı, probe'lar |

### Burak Bingöl

| # | Issue | Branch | Kapsam |
|---|---|---|---|
| 6 | Katalog tabloları | `db/6-katalog-semasi` | `Yazar`, `Yayinevi`, `Kitap`, `Tur`, `Kitap_Yazar`, `Kitap_Tur` DDL + UNIQUE/NOT NULL + FK kuralları (SET NULL / RESTRICT / ON UPDATE CASCADE) |
| 7 | Sentetik veri üreticisi | `db/7-seed-verisi` | Katalog + kullanıcılar + takip/ilgi + **250.000+ `Okuma_Durumu`** satırı, review'lar, listeler; tek komutla yükleme |
| 8 | İndeksler ve performans analizi | `db/8-indeks-analizi` | Rapordaki 6 indeks; indeksli/indekssiz `EXPLAIN ANALYZE` karşılaştırması (`db/analysis/`) |
| 9 | Katalog servisi | `feature/9-catalog` | Başlık/yazar/tür arama + filtre + sayfalama, kitap detayı ("şu an okuyanlar" dahil), admin katalog CRUD; Kitap Ara, Kitap Detayı, Katalog Yönetimi sayfaları |
| 10 | Yönetici istatistik raporları | `feature/10-admin-istatistik` | En popüler kitaplar, en yüksek DNF oranı, tür bazında okuma, en aktif okurlar (SQL + endpoint + İstatistik Raporları sayfası) |

### Erhan Hıdır Mersin

| # | Issue | Branch | Kapsam |
|---|---|---|---|
| 11 | Okuma tabloları ve trigger | `db/11-okuma-semasi` | `Okuma_Durumu`, `Review`, `Review_Begeni`, `Okuma_Listesi`, `Liste_Kitap` DDL + CHECK (puan 1–5, durum enum) + CASCADE kuralları; `Kitap.ortalama_puan` trigger'ı |
| 12 | Okuma servisi | `feature/12-reading` | Kütüphanem (rafa ekle, durum değiştir, rafa göre filtre), review yaz/düzenle/sil + beğeni, okuma listeleri (oluştur, ekle/çıkar, sırala, gizlilik); ilgili sayfalar |
| 13 | Transaction senaryoları ve moderasyon | `feature/13-transactions` | *Bitir ve değerlendir*, *Review sil*, *Listeye ekle* (BEGIN/COMMIT/ROLLBACK) + hata enjekte edilen testler; admin review moderasyonu sayfası |
| 14 | Öneri sistemi | `feature/14-oneri` | `Oneri_View` (benzer okur + ortak tür + ortak kitapla ağırlıklı skor), performans için `Oneri_MV` materialized view, Önerilerim endpoint'i ve sayfası |
| 15 | RabbitMQ ve worker | `feature/15-rabbitmq-worker` | Event sözleşmeleri, reading/social servislerinden yayınlama (`reading.status.changed`, `reading.review.created/deleted`, `social.follow.changed`, `social.interest.changed`), worker: `Oneri_MV` yenileme, retry + dead-letter kuyruğu |

---

## 3. Bağımlılıklar (hangi issue neyi bekler)

```
#1 iskelet ──► herkes
#2 kullanıcı tabloları ─┐
#6 katalog tabloları  ──┼──► #11 okuma tabloları (FK'ler bu ikisine bağlı)
                        │
#2 ──► #3 identity ──► #4 social (akış için #11 de gerekli)
#6 ──► #9 catalog
#2, #6, #11 ──► #7 seed ──► #8 indeks, #10 istatistik
#11 ──► #12 reading ──► #13 transaction
#11 + #7 ──► #14 öneri
#12 + #14 ──► #15 worker
#3, #9, #12 hazır ──► #5 helm
```

İlk hafta önerisi: EBÖ #1'i hızlıca açar; BB #6, EBÖ #2 paralel ilerler; EHM bu sırada #11'in DDL'ini yazar ve #2/#6 merge olunca PR'ını açar.

## 4. Branch ve PR kuralları

- `main` korumalı; doğrudan push yok (tek istisna: ilk iskelet commit'i #1).
- GitHub'da issue ve PR'lar aynı numara sırasını paylaşır; bu yüzden 15 issue, ilk PR açılmadan önce sırayla açılır.
- Branch adı: `<tür>/<issue-no>-<kısa-ad>` · türler: `infra`, `db`, `feature`, `fix`.
- Her PR ilgili issue'yu kapatır (`Closes #N`) ve **en az bir ekip arkadaşının onayı** ile merge edilir.
- Merge yöntemi: *squash merge*; branch merge sonrası silinir.
- `db/` altındaki değişiklikler için PR açıklamasına çalıştırılan migration ve örnek sorgu eklenir.
- Son rapor (`docs/`) ortak yazılır; herkes kendi issue'larının bölümünü yazar.

---

## 5. Geliştirme ortamı

### Kurulum

- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js 22](https://nodejs.org/)

### Tüm sistemi çalıştırma

```powershell
docker compose -f deploy/docker-compose.yml up --build
```

| Adres | Ne |
|---|---|
| http://localhost:3000 | Arayüz (nginx) |
| http://localhost:8080/api/catalog/ping | Gateway → servis → DB kontrolü (diğer servisler için `identity`, `reading`, `social`) |
| http://localhost:15672 | RabbitMQ yönetim paneli (okuma / okuma) |
| `localhost:5432` | PostgreSQL – veritabanı `okuma_listem`, kullanıcı/şifre `okuma` / `okuma` |

Arayüzdeki giriş şimdilik geçicidir: kullanıcı adı yazıp rol seçerek girilir (gerçek giriş #3 ile gelecek).

### Tek bir servis üzerinde çalışırken

Altyapıyı Docker'da çalıştırıp yalnızca kendi servisinizi lokalde başlatın:

```powershell
docker compose -f deploy/docker-compose.yml up -d postgres rabbitmq migrator
dotnet run --project src/Services/Catalog
```

Lokal portlar: gateway 5100 · identity 5101 · catalog 5102 · reading 5103 · social 5104.
Swagger/OpenAPI belgesi Development ortamında `/openapi/v1.json` adresindedir.

Frontend'i canlı yenilemeyle çalıştırmak için (istekler `localhost:8080` gateway'ine yönlenir):

```powershell
cd frontend; npm install; npm run dev
```

### Veritabanı

- Migration'ları uygulamak: `docker compose -f deploy/docker-compose.yml run --rm migrator`
- Doğrudan bağlanmak (psql): `docker compose -f deploy/docker-compose.yml exec postgres psql -U okuma -d okuma_listem`
- Her servis `Db` sınıfıyla bağlanır (`src/Shared/OkumaListem.Shared/Db.cs`): sorgular için `OpenAsync`, transaction senaryoları için `BeginAsync`.
