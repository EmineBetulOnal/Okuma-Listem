# Okuma Listem

[English](README.md) · **Türkçe**

[![CI](https://github.com/EmineBetulOnal/Okuma-Listem/actions/workflows/ci.yml/badge.svg)](https://github.com/EmineBetulOnal/Okuma-Listem/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-3.13-FF6600?logo=rabbitmq&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Kubernetes](https://img.shields.io/badge/Kubernetes-Helm-326CE5?logo=kubernetes&logoColor=white)

Okurların kitaplarını takip ettiği, review yazdığı ve kendisine benzeyen okurlardan **açıklanabilir, skorlu kitap önerileri** aldığı bir sosyal okuma platformu. Sistem şu parçalardan oluşuyor:
- **.NET mikroservis mimarisi**
- olay tabanlı bir arka plan işleyicisi (worker)
- sıfırdan tasarlanıp ölçümlerle iyileştirilmiş bir PostgreSQL şeması
- eksiksiz bir Docker / Kubernetes kurulumu

> TOBB ETÜ BİL 372 *Veritabanı Sistemleri* dönem projesi. Odak noktası veritabanı tasarımı: EER → ilişkisel model → BCNF, kısıtlar, trigger'lar, transaction'lar, indeksleme ve sorgu maliyet analizi. Bu veritabanı da gerçekçi, üretim tarzı bir uygulamanın arkasına yerleştirildi.

<p align="center">
  <img src="docs/son-rapor/ekran/03-kitap-detay.png" alt="Kitap detay sayfası" width="49%">
  <img src="docs/son-rapor/ekran/09-istatistik.png" alt="Yönetici istatistik ekranı" width="49%">
</p>

## Öne çıkanlar

- **API Gateway arkasında mikroservisler.** Dört ASP.NET Core servisi (identity, catalog, reading, social) bir YARP gateway'in arkasında çalışıyor. JWT tek bir noktada, gateway'de doğrulanıyor.
- **Transactional outbox ile güvenilir olaylar.**
  - Bir veri değişikliği ve onu anlatan olay **aynı veritabanı transaction'ında** yazılıyor.
  - Bir aktarıcı bu olayları RabbitMQ'ya **publisher confirm** ile gönderiyor.
  - RabbitMQ kapalı olsa bile hiçbir olay kaybolmuyor.
- **En az bir kez (at-least-once) işleme.**
  - Worker olayları toplu işliyor ve bir materialized view'ı yeniliyor.
  - Mesajları **yalnızca iş başarıyla bittikten sonra onaylıyor** (ack).
  - Hatalar gecikmeli retry kuyruklarından geçiyor (5 sn → 30 sn → 2 dk), sonunda **dead-letter queue**'ya düşüyor.
- **Kurallara uygun veritabanı tasarımı.**
  - EER modeli 17 ilişkisel tabloya dönüştürüldü. Tabloların hepsi **BCNF**'de, fonksiyonel bağımlılıkları belgelendi.
  - Ayrık ve tam özelleşme bir **constraint trigger** ile denetleniyor.
  - Bilinçli tek fazlalık (kitabın ortalama puanı) bir **trigger** ile tutarlı tutuluyor. Hiçbir rol bu sütunu doğrudan güncelleyemiyor.
- **Tahmine değil ölçüme dayalı indeksleme.**
  - Her indeks gerçek bir ekranın sorgusu için eklendi ve `EXPLAIN ANALYZE` ile ölçüldü: 3 çalıştırma, her birinde 5 ölçümün medyanı.
  - En iyi sonuçlar: "kitabın en çok beğenilen review'ları" sorgusunda **415 kat** (999 ms → 2,4 ms), kitabın raf sayılarında **208 kat** hızlanma.
  - İşe yaramayan indeksler de raporlandı.
- **Öneriler: view ile materialized view karşılaştırması.** İşbirlikçi filtrelemeye dayanan öneri view'ı, covering indeksli bir materialized view'dan sunuluyor. Ortalama yanıt süresi 1,1 ms'den 0,04 ms'ye iniyor ve en aktif okurlarda bile sabit kalıyor.
- **Gerçek altyapıyla test.**
  - 51 xUnit testi gerçek PostgreSQL ve RabbitMQ container'larına karşı çalışıyor (**Testcontainers**).
  - Bir hata enjektörü transaction'ları her adımda bozarak **tamamen geri alındıklarını** (ROLLBACK) kanıtlıyor.
- **CI/CD ve dağıtım.** GitHub Actions şunları yapıyor:
  - backend'i derleyip test ediyor
  - frontend'i ve Docker imajlarını derliyor
  - **Helm** chart'ını denetliyor

  Aynı sistem Docker Compose'da ya da Kubernetes'te tek komutla ayağa kalkıyor.

## Mimari

```mermaid
flowchart LR
    B[Tarayıcı] --> F["Frontend<br/>React + nginx<br/>:3000"]
    F -- /api --> G["API Gateway<br/>YARP + JWT<br/>:8080"]
    G --> I[Identity]
    G --> C[Catalog]
    G --> R[Reading]
    G --> S[Social]
    I & C & R & S --> DB[(PostgreSQL 16)]
    R & S -- outbox aktarıcı --> MQ[[RabbitMQ]]
    MQ --> W["Worker<br/>önerileri yeniler"]
    W --> DB
    M[Migrator<br/>DbUp] -. şema .-> DB
```

| Bileşen | Görevi |
|---|---|
| **Frontend** | nginx'in sunduğu React SPA. `/api/*` istekleri gateway'e iletiliyor. |
| **Gateway** | Tek giriş noktası. JWT'yi doğruluyor, `/api/{servis}/*` isteklerini ilgili servise yönlendiriyor. |
| **Identity** | Kayıt, giriş (BCrypt), JWT üretimi, yönetici kullanıcı yönetimi. |
| **Catalog** | Kitap, yazar, tür, yayınevi; yönetici istatistik raporları. |
| **Reading** | Raflar (TBR / okunuyor / bitirildi / DNF), review ve beğeniler, okuma listeleri, moderasyon, öneriler. |
| **Social** | Takip, etkinlik akışı, profiller. |
| **Worker** | Olayları tüketiyor ve öneri materialized view'ını yeniliyor. |
| **Migrator** | Sürümlü SQL migration'larını bir kez uyguluyor. Servisler ancak bu başarıyla bitince açılıyor. |

## Kullanılan teknolojiler

| Alan | Teknolojiler |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, **Dapper** + Npgsql (elle yazılmış SQL, ORM yok), BCrypt, JWT |
| Gateway | YARP reverse proxy |
| Veritabanı | PostgreSQL 16: trigger, constraint trigger, view, materialized view, kısmi/covering indeks, roller ve sütun düzeyinde `GRANT` |
| Migration | DbUp ve sürümlü SQL betikleri (`db/migrations/V###__*.sql`) |
| Mesajlaşma | RabbitMQ 3.13: topic exchange, publisher confirm, manuel ack, TTL tabanlı retry kuyrukları, DLQ |
| Frontend | React 19, TypeScript, Vite, React Router |
| Test | xUnit v3, Testcontainers (PostgreSQL, RabbitMQ), SQL şema testleri |
| DevOps | Docker Compose, Kubernetes + Helm, GitHub Actions |

## Çalıştırma

**Gereksinimler:** Git ve [Docker Desktop](https://www.docker.com/products/docker-desktop/). Testleri çalıştırmak için ayrıca .NET 10 SDK gerekiyor.

```bash
git clone https://github.com/EmineBetulOnal/Okuma-Listem.git
cd Okuma-Listem

# Tüm sistemi başlat (ilk derleme birkaç dakika sürer)
docker compose -f deploy/docker-compose.yml up --build -d

# Sentetik veriyi yükle: 20 bin kitap, 6 bin okur, 280 bin raf kaydı (~40 sn)
docker compose -f deploy/docker-compose.yml run --rm seed
```

Ardından **http://localhost:3000** adresini aç.

| Hesap | Kullanıcı adı | Şifre |
|---|---|---|
| Okuyucu (aktif demo okur) | `okur` | `okuma123` |
| Yönetici | `admin` | `admin12345` |

Bu bilgiler yalnızca yerel geliştirme ortamı içindir.

| Adres | Ne |
|---|---|
| http://localhost:3000 | Web uygulaması |
| http://localhost:8080 | API gateway |
| http://localhost:15672 | RabbitMQ yönetim paneli (`okuma` / `okuma`) |
| `localhost:5432` | PostgreSQL (`okuma` / `okuma`, veritabanı `okuma_listem`) |

```bash
# Testleri çalıştır (container'lar otomatik başlar)
dotnet test --solution OkumaListem.slnx

# Durdur (veriler korunur)
docker compose -f deploy/docker-compose.yml down
```

Kubernetes kurulumu için: [docs/kubernetes.md](docs/kubernetes.md)

## Veritabanı tasarımı

- **Model:** 10 varlık ve 12 ilişki. Bunların arasında şunlar var:
  - ayrık ve tam özelleşme (Kullanıcı → Okuyucu / Yönetici)
  - özyinelemeli M:N ilişki (Takip)
  - zayıf varlık (Okuma Hedefi)
  - nitelik taşıyan ilişkiler (raf durumu ve tarihleri, liste sırası)
- **Şema:** Hepsi BCNF'de 17 tablo. Bunlara ek olarak bir öneri view'ı, bir materialized view ve iki teknik tablo (outbox, MV durumu).
- **Bütünlük:**
  - CHECK, UNIQUE ve FK kısıtları, bilinçli seçilmiş `ON DELETE` kurallarıyla (CASCADE / RESTRICT / SET NULL).
  - Türetilmiş veri ve özelleşme kuralları için trigger'lar.
- **Sentetik veri:**
  - Saf SQL ile (`generate_series`) tek transaction'da üretiliyor, `setseed` ile tekrarlanabilir.
  - Gerçekçi dağılımlar: popülerlik farkı, okur seçimlerinin %60'ının ilgi türlerinden gelmesi, kitap başına DNF eğilimi.

<p align="center">
  <img src="docs/son-rapor/sema.svg" alt="İlişkisel şema" width="85%">
</p>

Ayrıntılar: [EER diyagramı](docs/son-rapor/eer.svg) · [indeks analizi](db/analysis/8-indeksler.md) · [öneri analizi](db/analysis/14-oneri.md) · [transaction senaryoları](docs/transaction-senaryolari.md) · [olaylar](docs/olaylar.md)

## Ekran görüntüleri

| Önerilerim | Kütüphanem |
|---|---|
| ![Önerilerim](docs/son-rapor/ekran/07-onerilerim.png) | ![Kütüphanem](docs/son-rapor/ekran/04-kutuphanem.png) |
| **Sosyal akış** | **Review moderasyonu** |
| ![Sosyal](docs/son-rapor/ekran/06-sosyal.png) | ![Moderasyon](docs/son-rapor/ekran/10-moderasyon.png) |

## Proje yapısı

```
src/
  Gateway/            YARP API gateway
  Services/           Identity, Catalog, Reading, Social
  Workers/            Olay tüketicisi (öneri yenileme)
  Shared/             Veritabanı erişimi, JWT, outbox aktarıcı, olay sözleşmeleri
  Tools/Migrator/     DbUp migration çalıştırıcı
db/
  migrations/         Sürümlü şema (tablolar, roller, trigger'lar, view'lar, indeksler)
  seed/               Sentetik veri üreticisi
  analysis/           İndeks ve öneri ölçümleri
frontend/             React + TypeScript SPA
deploy/               Docker Compose ve Helm chart
tests/                Entegrasyon testleri (Testcontainers)
docs/                 Tasarım belgeleri, raporlar (docs/raporlar/), diyagramlar
```

## Ekip

İş 15 issue'ya bölündü. Her issue kendi branch'inde geliştirildi ve onaylanmış bir pull request ile birleştirildi.

| Üye | Alanlar |
|---|---|
| **Emine Betül Önal** | Proje iskeleti ve ortak altyapı, kullanıcı tabloları ve DB rolleri, kimlik servisi ve gateway, sosyal servis, Kubernetes ve Helm |
| **Burak Bingöl** | Katalog tabloları, sentetik veri üreticisi, indeksler ve performans analizi, katalog servisi, yönetici istatistik raporları |
| **Erhan Hıdır Mersin** | Okuma tabloları ve trigger'lar, okuma servisi, transaction senaryoları ve moderasyon, öneri sistemi, RabbitMQ ve worker |

Proje raporları: [ara rapor](docs/raporlar/ara-rapor.pdf) · [son rapor](docs/raporlar/son-rapor.pdf)
