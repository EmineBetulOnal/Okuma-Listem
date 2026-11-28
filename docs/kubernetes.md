# Kubernetes ve Helm (#5)

Umbrella chart: `deploy/helm/okuma-listem`. Tek komutla tüm sistemi kurar: gateway, identity, catalog, reading, social, worker, frontend, PostgreSQL, RabbitMQ, migration ve (isteğe bağlı) seed.

```
deploy/helm/okuma-listem/
├─ Chart.yaml            # bağımlılıklar: postgres, rabbitmq (charts/ altında)
├─ values.yaml           # tüm ayarlar (üretim varsayılanları)
├─ values-local.yaml     # lokal küme: geliştirme parolaları, tek kopya, seed açık
├─ charts/postgres/      # StatefulSet + PVC, postgres:16-alpine
├─ charts/rabbitmq/      # StatefulSet + PVC, rabbitmq:3.13-management-alpine
└─ templates/
   ├─ secret.yaml        # parolalar ve JWT anahtarı (tek Secret)
   ├─ servisler.yaml     # identity, catalog, reading, social: Deployment + Service
   ├─ gateway.yaml · worker.yaml · frontend.yaml
   ├─ migration-job.yaml # her revizyonda bir migration Job'ı
   ├─ seed-job.yaml      # post-install hook, yalnızca seed.enabled
   └─ ingress.yaml       # /api → gateway, / → frontend
```

## Lokal kümede kurulum (Docker Desktop)

1. Docker Desktop → *Settings → Kubernetes → Enable Kubernetes*. Bu kümede `docker build` ile yapılan imajlar doğrudan kullanılabilir, kayıt defterine göndermek gerekmez.
2. İmajları derle (depo kökünden):

   ```powershell
   docker compose -f deploy/docker-compose.yml build
   docker build -t okuma-listem-seed db/seed
   ```

   Compose imajları `okuma-listem-<servis>:latest` adıyla oluşturur; chart da varsayılan olarak bu adları kullanır.
3. Kur:

   ```powershell
   helm upgrade --install okuma-listem deploy/helm/okuma-listem -n okuma-listem --create-namespace -f deploy/helm/okuma-listem/values-local.yaml
   kubectl -n okuma-listem get pods -w
   ```

4. Arayüz: `kubectl -n okuma-listem port-forward svc/frontend 3000:80` → http://localhost:3000. Seed hesapları `okur` / `okuma123`, yönetici `admin` / `admin12345`.

Kaldırmak: `helm uninstall okuma-listem -n okuma-listem`. Veritabanı diski (PVC) silinmez; sıfırdan başlamak için `kubectl -n okuma-listem delete pvc --all`.

## Gerçek bir ortamda

İmajlar bir kayıt defterine gönderilir ve parolalar dışarıdan verilir:

```powershell
helm upgrade --install okuma-listem deploy/helm/okuma-listem -n okuma-listem --create-namespace `
  --set imaj.kayitDefteri=ghcr.io/<hesap> --set imaj.etiket=<sürüm> `
  --set gizli.veritabaniSifre=... --set gizli.rabbitmqSifre=... --set gizli.jwtAnahtari=... `
  --set ingress.className=nginx --set ingress.host=okuma.ornek.com
```

- **Parolalar.** `gizli.veritabaniSifre`, `gizli.rabbitmqSifre` ve `gizli.jwtAnahtari` (en az 32 karakter) verilmezse chart kurulmaz ve hangisinin eksik olduğunu söyler. Secret'ı chart dışında yönetmek için (sealed-secrets, external-secrets) `gizli.olustur=false` verilir ve `global.gizliAdi` adlı Secret önceden kurulur.
- **Parolalarda `; @ : /` kullanmayın.** Bağlantı dizesine ve `amqp://` adresine olduğu gibi yazılırlar.
- **Dış veritabanı / broker:** `postgres.enabled=false`, `veritabani.host=...` ile; RabbitMQ için `rabbitmq.enabled=false`, `rabbitmq.host=...` ile.
- `ortam` varsayılanı `Production`'dır: OpenAPI kapalı, geliştirme kısayolları (ör. `X-Kullanici-Adi`) çalışmaz.

## Kurulum sırası nasıl sağlanıyor?

```
postgres ──► migration-<revizyon> Job ──► servis pod'ları (initContainer "migration-bekle")
                      (DbUp)                 identity, catalog, reading, social, worker
                                                       │
                                     post-install ──► seed Job (yalnızca ilk kurulum)
```

- **Migration Job'ı hook değil.** Her revizyonda `migration-<revizyon>` adıyla yeni bir Job açılır (Job'lar değiştirilemez, yeni imajla yeni Job gerekir). Hook olmadığı için `helm install --wait` ile de çalışır. Bir önceki revizyonun Job'ı yükseltmede Helm tarafından silinir; son Job da bittikten `migration.saklamaSuresi` saniye sonra silinir.
- **Servisler migration'ı bekler.** Her servis pod'unun initContainer'ı migrator imajını `--bekle` ile çalıştırır (`src/Tools/OkumaListem.Migrator`). Bu mod migration uygulamaz; o imajdaki bütün betikler veritabanında uygulanana kadar bekler. Böylece yükseltmede yeni pod'lar kendi şemaları hazır olmadan açılmaz; eski pod'lar o sırada hizmet vermeye devam eder.
- **Seed** (`seed.enabled`) yalnızca ilk kurulumda çalışır (`post-install`), çünkü boş veritabanı ister. Sonunda `fn_oneri_mv_yenile()` çağrılır, öneriler seed'den hemen sonra hazırdır. Tekrar denenmez (`backoffLimit: 0`): tek transaction olduğu için hata olursa hiçbir şey yazılmamıştır; `kubectl logs job/seed` ile neden bakılır.

## Probe'lar

| Bileşen | Startup | Liveness | Readiness |
|---|---|---|---|
| identity, catalog, reading, social | `/health/live` (60 sn'ye kadar) | `/health/live` | `/health/ready` (DB erişimi) |
| gateway | — | `/health/live` | `/health/ready` |
| worker | — | yok: HTTP portu yok; süreç çökerse yeniden başlar | — |
| frontend | — | TCP 80 | `GET /` |
| postgres | — | `pg_isready` | `pg_isready` |
| rabbitmq | — | `rabbitmq-diagnostics ping` | `check_port_connectivity` |

## Notlar

- **Servis adları sabit** (`gateway`, `postgres`, `rabbitmq` …), çünkü `frontend/nginx.conf` gateway'e `gateway:8080` adıyla gidiyor. Bu yüzden bir namespace'e tek release kurulur.
- **RabbitMQ topolojisi** (exchange, kuyruklar, retry/DLQ) uygulamalar açılırken kendiliğinden kurulur. Kuyruklar `durable` olduğu için RabbitMQ diski kalıcıdır. Yönetim paneli: `kubectl -n okuma-listem port-forward svc/rabbitmq 15672:15672`. İzlemeye değer: `oneri.yenile.dlq` kuyruğunda mesaj birikmesi.
- **Worker** birden çok kopyayla çalışabilir (`worker.kopya`): kuyruğu paylaşırlar, öneri yenilemelerini advisory lock sıraya koyar. Worker ayarları `worker.ekOrtam` ile verilir (ör. `Oneri__SessizlikSuresi`).
- **Secret değişince** (`helm upgrade` ile yeni parola) pod'lar kendiliğinden yeniden başlar (`checksum/gizli` annotation'ı).
- **Postgres ve RabbitMQ tek kopyadır.** Ödev ve demo için yeterli. Üretimde yönetilen bir veritabanı / broker ile `*.enabled=false` önerilir.
- **Bitnami chart'ları neden yok?** Bitnami'nin ücretsiz imajları 2025'te kaldırıldı. Resmi imajlarla yazılmış küçük subchart'lar bu proje için daha öngörülebilir.

## Doğrulama

Chart, Docker içinde çalışan geçici bir k3s kümesinde (Kubernetes 1.31) `values-local.yaml` ile denendi:

- `helm install --wait` ~2 dakikada bitti: migration 21 sn, seed (280 bin okuma kaydı, öneri MV'si dahil), tüm pod'lar hazır.
- Frontend üzerinden giriş, akış, öneriler, kitap arama ve yönetici girişi çalıştı; ilgi türü değişikliği RabbitMQ'ya yayınlandı ve worker öneri MV'sini yeniledi.
- `helm upgrade` (revizyon 2) yeni bir migration Job'ı açtı, seed tekrar çalışmadı.

CI'daki `helm` job'ı `helm lint` ve üretim ayarlarıyla `helm template` çalıştırır. Lokalde Helm kurulu değilse aynısı Docker ile yapılabilir:

```powershell
docker run --rm -v "${PWD}/deploy/helm:/c" -w /c alpine/helm:3.17.3 lint okuma-listem -f okuma-listem/values-local.yaml
```
