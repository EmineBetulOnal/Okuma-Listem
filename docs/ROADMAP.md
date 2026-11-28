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
├─ tests/               # xUnit testleri (gerçek PostgreSQL'e karşı)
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
| 6 | Katalog tabloları | `db/6-katalog-semasi` | `Yazar`, `Yayinevi`, `Kitap`, `Tur`, `Kitap_Yazar`, `Kitap_Tur` DDL + UNIQUE/NOT NULL + FK kuralları (SET NULL / RESTRICT / ON UPDATE CASCADE); `tur` oluşturulduktan sonra `kullanici_ilgi.tur_id` FK'sinin eklenmesi (bkz. `V001`) |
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
- Veritabanı issue'larının kavramsal (ER) ve ilişkisel diyagramları `docs/diyagramlar/` altında, Mermaid ile tutulur (ör. [#2 kullanıcı ve roller](diyagramlar/kullanici-ve-roller.md)).

---

## 5. Geliştirme ortamı

### Kurulum

| Araç | Zorunlu mu? | Ne için gerekli? | Kurulum (PowerShell) |
|---|---|---|---|
| [Git](https://git-scm.com/) | **Zorunlu** | Depoyu klonlamak, branch açmak, commit/push | `winget install --id Git.Git -e` |
| [Docker Desktop](https://www.docker.com/products/docker-desktop/) | **Zorunlu** | PostgreSQL, RabbitMQ ve tüm sistemi çalıştırmak. Derleme dahil her şey container içinde yapılabilir. | `winget install --id Docker.DockerDesktop -e` |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | Önerilir | C# servisleri üzerinde çalışırken editörde IntelliSense/hata gösterimi/debug ve `dotnet run` ile saniyeler içinde yeniden başlatma. Yoksa her değişiklikte Docker imajı yeniden derlenir (birkaç dakika). | `winget install --id Microsoft.DotNet.SDK.10 -e` |
| [Node.js 22](https://nodejs.org/) | Önerilir | Frontend üzerinde çalışırken `npm run dev` ile anında yenileme ve editör desteği. CI ve Docker imajı da Node 22 kullanır. | `winget install --id OpenJS.NodeJS.22 -e` |
| Editör: [VS Code](https://code.visualstudio.com/) (+ *C# Dev Kit* eklentisi) veya Visual Studio 2026 / Rider | Önerilir | Kod yazma ve debug | `winget install --id Microsoft.VisualStudioCode -e` |

Kurulumdan sonra **yeni bir terminal açıp** kontrol edin:

```powershell
git --version; docker --version; dotnet --version; node --version
```

Beklenen: `dotnet` 10.0.x, `node` v22.x. Docker Desktop ilk açılışta WSL 2 kurulumunu isteyebilir; isterse kabul edip bilgisayarı yeniden başlatın.

### Kullanılan sürümler (herkes aynısını kullanır)

Aşağıdaki tablo bilgi amaçlıdır; **asıl kaynak sağ sütundaki dosyadır**. Sürüm değiştirmek gerekirse yalnızca o dosya değiştirilir ve PR açıklamasında belirtilir, ardından bu tablo güncellenir.

**Geliştirici araçları**

| Araç | Sürüm | Nerede sabitlendi |
|---|---|---|
| .NET SDK | 10.0.x (en az 10.0.100) | `global.json` |
| Node.js | 22.x | `frontend/package.json` (`engines`), `frontend/.nvmrc` |
| npm | Node 22 ile gelen | — |
| Docker Desktop | güncel sürüm (Compose v2 dahil) | — |
| Git | güncel sürüm | — |

**Container imajları**

| İmaj | Sürüm | Nerede |
|---|---|---|
| PostgreSQL | `postgres:16-alpine` | `deploy/docker-compose.yml` |
| RabbitMQ | `rabbitmq:3.13-management-alpine` | `deploy/docker-compose.yml` |
| .NET derleme / çalışma | `dotnet/sdk:10.0`, `dotnet/aspnet:10.0`, `dotnet/runtime:10.0` | servis Dockerfile'ları |
| Frontend derleme / sunum | `node:22-alpine`, `nginx:1.27-alpine` | `frontend/Dockerfile` |

**Backend paketleri (NuGet)**

| Paket | Sürüm | Ne için |
|---|---|---|
| Npgsql | 10.0.4 | PostgreSQL bağlantısı |
| Dapper | 2.1.66 | SQL sorgu sonuçlarını nesnelere eşleme |
| Microsoft.AspNetCore.OpenApi | 10.0.15 | OpenAPI/Swagger belgesi |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.15 | JWT doğrulama (gateway + servisler) |
| BCrypt.Net-Next | 4.2.1 | Şifre özeti (identity) |
| Yarp.ReverseProxy | 2.3.0 | API gateway |
| dbup-postgresql | 7.0.1 | Migration çalıştırıcı |
| xunit.v3 · xunit.runner.visualstudio | 4.0.3 · 4.0.1 | Testler (#13) |
| Microsoft.NET.Test.Sdk | 18.12.0 | Test çalıştırıcı altyapısı |
| Testcontainers.PostgreSql · Testcontainers.RabbitMq | 4.17.0 | Testler için geçici PostgreSQL / RabbitMQ container'ı |
| RabbitMQ.Client | 7.3.0 | Olay yayınlama ve tüketme (#15) |

Tüm NuGet sürümleri tek bir dosyada tutulur: `Directory.Packages.props`. Bir projeye paket eklerken `.csproj` dosyasına **sürümsüz** `<PackageReference Include="..." />` yazılır, sürüm bu dosyaya eklenir.

**Frontend paketleri (npm)**

| Paket | Sürüm |
|---|---|
| react, react-dom | 19.3.1 |
| react-router-dom | 7.18.7 |
| vite | 7.3.8 |
| @vitejs/plugin-react | 5.2.0 |
| typescript | 5.9.3 |

Kesin sürümler `frontend/package-lock.json` dosyasındadır. Bu yüzden paket kurarken `npm install` yerine **`npm ci`** kullanın: lock dosyasındaki sürümleri birebir kurar. Yeni paket eklendiğinde güncellenen `package-lock.json` da commit'lenir.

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

### Giriş ve kimlik (JWT)

- Arayüzden **Kayıt ol** ile okuyucu hesabı açılır. Yönetici hesabı kayıt ekranından açılamaz; lokal ortamda identity servisi başlarken `admin` / `admin12345` yönetici hesabını kendisi oluşturur (`IlkYonetici__*` ayarları, yalnızca hesap yoksa).
- Giriş yanıtındaki JWT her isteğe `Authorization: Bearer <token>` başlığıyla eklenir (`frontend/src/api/client.ts`). Token claim'leri: `sub` = `kullanici_id`, `unique_name` = kullanıcı adı, `rol` = `okuyucu` | `yonetici`. Süre: 8 saat.
- **Gateway** token'ı doğrular: kayıt, giriş ve `/api/<servis>/ping` dışındaki tüm route'lar geçerli token ister; yoksa istek servise gitmeden 401 döner.
- **Servisler** de token'ı doğrular (`AddOkumaDefaults` içinde, `src/Shared/OkumaListem.Shared/Kimlik.cs`). Bir uç noktayı korumak için `.RequireAuthorization()` ekleyin; kullanıcı kimliği: `user.KullaniciId()`. Yetki kararlarında rolü veritabanından okuyun (token verildikten sonra hesap silinmiş olabilir).
- İmza anahtarı `Jwt__Anahtar` ayarıdır ve gateway ile tüm servislerde aynı olmalıdır. Development ortamında verilmezse sabit bir geliştirme anahtarı kullanılır; diğer ortamlarda zorunludur (Kubernetes Secret, #5).

PowerShell ile denemek için:

```powershell
$t = (Invoke-RestMethod -Method Post http://localhost:8080/api/identity/giris -ContentType application/json -Body (@{ kullaniciAdi = "admin"; sifre = "admin12345" } | ConvertTo-Json)).token
Invoke-RestMethod http://localhost:8080/api/identity/ben -Headers @{ Authorization = "Bearer $t" }
```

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
cd frontend; npm ci; npm run dev
```

### Veritabanı

- Migration'ları uygulamak: `docker compose -f deploy/docker-compose.yml run --rm migrator`
- Doğrudan bağlanmak (psql): `docker compose -f deploy/docker-compose.yml exec postgres psql -U okuma -d okuma_listem`
- Her servis `Db` sınıfıyla bağlanır (`src/Shared/OkumaListem.Shared/Db.cs`): sorgular için `OpenAsync`, transaction senaryoları için `BeginAsync`.

### Testler

Testler gerçek bir PostgreSQL'e karşı çalışır. Her çalıştırmada boş bir veritabanı açılır, `db/migrations` uygulanır ve testler bitince veritabanı silinir. CI'da her PR'da çalışır.

```powershell
# Docker Desktop açıkken (Testcontainers geçici bir postgres:16-alpine container'ı başlatır):
dotnet test --solution OkumaListem.slnx

# Yerelde .NET SDK yoksa, aynısı container içinde:
docker run --rm -v "${PWD}:/src" -v //var/run/docker.sock:/var/run/docker.sock `
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -w /src `
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet test --solution OkumaListem.slnx
```

Var olan bir PostgreSQL sunucusu kullanmak için `OKUMA_TEST_POSTGRES` ortam değişkenine bağlantı dizesi verilir (ör. `Host=localhost;Username=okuma;Password=okuma`). Testler o sunucuda geçici bir veritabanı açar ve sonunda siler. RabbitMQ için de aynısı `OKUMA_TEST_RABBITMQ` ile yapılır (ör. `amqp://okuma:okuma@localhost:5672`). Bu durumda o broker'a bağlı başka bir worker çalışmamalıdır, yoksa test mesajlarını o kapar.

Transaction senaryoları ve ROLLBACK testleri: [`docs/transaction-senaryolari.md`](transaction-senaryolari.md).
Olaylar, outbox ve worker: [`docs/olaylar.md`](olaylar.md).
Sosyal servis (#4) uç noktaları ve gizlilik kuralları: [`docs/sosyal-servis.md`](sosyal-servis.md).
Kubernetes / Helm ile kurulum (#5): [`docs/kubernetes.md`](kubernetes.md).
Okuma modülünün (#11–#15) tamamı, merge sırası ve ekip için notlar: [`docs/OKUMA-MODULU-REHBERI.md`](OKUMA-MODULU-REHBERI.md).
