# Okuma modülü rehberi (#11 – #15)

Erhan'ın issue'ları: okuma tabloları, okuma servisi, transaction senaryoları, öneri sistemi, olaylar ve worker. Bu belgede üç şey var:

- her issue'da ne yapıldığı ve neden öyle yapıldığı,
- Burak'ın ve Emine Betül'ün kendi işleri için bilmesi gerekenler,
- ileride bu koda dönüldüğünde bilinmesi gerekenler: merge sırası, testler, bilinen eksikler, tuzaklar.

Ayrıntılı belgeler:
- [`diyagramlar/okuma-semasi.md`](diyagramlar/okuma-semasi.md): ER ve ilişkisel model
- [`transaction-senaryolari.md`](transaction-senaryolari.md): #13
- [`../db/analysis/14-oneri.md`](../db/analysis/14-oneri.md): #14 performans
- [`olaylar.md`](olaylar.md): #15

---

## 1. Durum özeti (28.11.2026)

| # | Branch | Durum | PR |
|---|---|---|---|
| 11 | `db/11-okuma-semasi` | Bitti, push'landı | Yok |
| 12 | `feature/12-reading` | Bitti, push'landı (#11'in üstünde) | Yok |
| 13 | `feature/13-transactions` | Bitti, push'landı (#12'nin üstünde) | Yok |
| 14 | `feature/14-oneri` | Bitti, push'landı (#13'ün üstünde) | Yok |
| 15 | `feature/15-rabbitmq-worker` | Bitti, push'landı (#14'ün üstünde) | Yok |

**Branch'ler üst üste kurulu.** Her branch bir öncekinin bütün commit'lerini içeriyor:

```
main ── #11 (2 commit) ── #12 ── #13 ── #14 ── #15
```

**Hiçbiri tek başına çalışmaz**, çünkü dışarıdaki iki issue'ya bağlılar:

- **#2 / PR #16** (`db/2-kullanici-ve-roller`, Emine Betül): `kullanici`, `okuyucu`, `yonetici`, `kullanici_ilgi`, `rol_okuyucu`, `rol_admin`.
- **#6** (Burak, henüz branch yok): `kitap` tablosu.

Testler bu eksik tabloları kendi en sade halleriyle oluşturuyor (§6). Gerçek `docker compose up` ise #2 ve #6 merge olana kadar migrator aşamasında hata verir.

---

## 2. Merge sırası ve yöntemi

Doğru sıra:

1. PR #16 (#2)
2. #6
3. #11
4. #12
5. #13
6. #14
7. #15

`V2xx` migration'ları `kullanici`, `okuyucu` ve `kitap` tablolarına FK veriyor. Bu yüzden V0xx ve V1xx'ten önce çalışamaz.

**Squash merge ile üst üste kurulu branch'ler (önemli).** Repo kuralı squash merge (ROADMAP §4). #11 squash'lanınca `main`'e *yeni* bir commit girer. #12 branch'i ise hâlâ #11'in *eski* iki commit'ini taşır. Doğrudan PR açılırsa bu commit'ler tekrar görünür ve çakışma çıkabilir. Her merge'den sonra bir sonraki branch `main`'in üstüne taşınmalı:

```powershell
git fetch origin
# #11 main'e squash'landıktan sonra: #12'nin yalnızca kendi commit'lerini main'in üstüne taşı
git rebase --onto origin/main origin/db/11-okuma-semasi feature/12-reading
git push --force-with-lease origin feature/12-reading
# #12 merge olunca aynısı #13 için: --onto origin/main origin/feature/12-reading feature/13-transactions … ve böyle devam
```

**Issue'ları kapatmak.** #11 ve #12 commit'lerinde `Refs #N` yazıyor, #13–#15'te `Closes #N`. Squash merge'de PR açıklaması geçerli olduğu için her PR açıklamasına `Closes #N` yazılmalı.

**PR açmadan önce.** `db/` değişiklikleri için PR açıklamasına çalıştırılan migration'lar ve örnek sorgular eklenmeli (ROADMAP §4). Her PR'ın açıklamasına ilgili belge bağlanabilir.

---

## 3. Issue'lar: ne yapıldı, neden

### #11 Okuma tabloları ve trigger

Dosyalar: `V201`, `V202`, `db/tests/11-okuma-semasi.sql`, `docs/diyagramlar/okuma-semasi.md`.

- **Tablolar:**
  - `okuma_durumu`: raf.
  - `review`: okur başına kitap başına bir review.
  - `review_begeni`
  - `okuma_listesi`
  - `liste_kitap`: sıralı.
- **Kısıtlar:**
  - Durum yalnızca `TBR`, `okunuyor`, `bitirildi` ya da `DNF` olabilir.
  - Bitiş tarihi yalnızca `bitirildi` ve `DNF` durumunda girilebilir ve başlamadan önce olamaz.
  - Puan 1–5 arası olmalı.
  - Bir okurun aynı adlı iki listesi olamaz (büyük/küçük harf duyarsız).
  - Liste sırası (`sira`) `> 0` olmalı ve `UNIQUE (liste_id, sira)` **DEFERRABLE**. Bu sayede `sira = sira + 1` gibi toplu kaydırmalar ara adımda hata vermiyor.
- **FK kuralları:**
  - Okuyucu silinirse onunla ilgili her şey CASCADE ile silinir.
  - Okuma kaydı ya da review'u olan kitap silinemez (**RESTRICT**).
  - Listedeki bir kitap silinirse listeden de düşer (CASCADE).
- **`kitap.ortalama_puan`** (V202): bir trigger ile tutuluyor. Değer her değişiklikte `AVG` ile baştan hesaplanıyor, artımlı tutulmuyor, böylece kaymıyor.
  - Trigger `SECURITY DEFINER`, çünkü `rol_okuyucu` `kitap` tablosunu güncelleyemiyor.
  - Eşzamanlı iki review birbirinin sonucunu ezmesin diye kitap satırı `FOR UPDATE` ile kilitleniyor.
  - Review yoksa değer `NULL`, `0` değil.
- **Yetkiler:** `rol_okuyucu` yalnızca değiştirmesi gereken sütunları güncelleyebiliyor. Satırın gerçekten o okura ait olup olmadığını servis denetliyor.
- **SQL testleri:** `db/tests/11-okuma-semasi.sql`. Kısıtları ve trigger'ı deniyor, sonda ROLLBACK ediyor. Başarılı olan her kontrol "OK …" yazıyor.

### #12 Okuma servisi

Kod: `src/Services/Reading`, `frontend/src/pages/okuma`, `frontend/src/components`.

- **Kütüphanem:** raf listesi, durum filtresi, raf başına sayılar, rafa ekleme ve durum değiştirme, raftan çıkarma. Tarihler kendiliğinden dolduruluyor: "okunuyor"a geçince başlama tarihi, "bitirildi"ye geçince bitiş tarihi bugün oluyor.
- **Review:** yazma, düzenleme, silme. Bir kitabın review'ları en çok beğenilenden başlayarak sayfalı listeleniyor. Ayrıca "Review'larım" sayfası ve beğeni var. Okur kendi review'unu beğenemiyor.
- **Okuma listeleri:** oluşturma, düzenleme, silme, kitap ekleme ve çıkarma, yeniden sıralama. Gizli listeyi ve profili gizli okurun listelerini yalnızca sahibi görüyor.
- **`Oturum` filtresi** (`Endpoints/Oturum.cs`): okuyucunun kimliğini JWT'deki `sub` claim'inden (= `kullanici_id`) alıyor. Development ortamında geçici olarak `X-Kullanici-Adi` başlığından da alıyor. DB kısıt hatalarını Türkçe 400/404/409 yanıtlarına çeviriyor.
- **Frontend:**
  - Sayfalar: Kütüphanem, Review'larım, Listelerim, Liste detay.
  - Kitap detay sayfasında kullanılacak bileşenler: `RafDurumu`, `ListeyeEkle`, `KitapReviewlari`.

### #13 Transaction senaryoları ve moderasyon

Kod: `Reading/Islemler/OkumaIslemleri.cs`. Belge: [`transaction-senaryolari.md`](transaction-senaryolari.md).

- **Üç senaryo**, her biri tek bir BEGIN/COMMIT içinde:
  - *Bitir ve değerlendir:* raf durumu, review ve ortalama puan birlikte değişir.
  - *Review sil:* beğeniler, review ve ortalama puan birlikte gider.
  - *Listeye ekle:* sıralar kayar, kitap eklenir, kitap rafta yoksa TBR olarak rafa da eklenir.
- **`IHataNoktasi`:** her adımdan sonra çağrılıyor. Production'da hiçbir şey yapmıyor. Testlerde istenen adımda `SELECT 1/0` çalıştırıp gerçek bir DB hatası üretiyor. Test, hatadan sonra ilgili tabloların tüm satırlarının birebir aynı kaldığını doğruluyor.
- **Moderasyon:** `GET/DELETE /api/reading/yonetim/reviewlar` ve `/yonetim/moderasyon` sayfası. `Oturum.YoneticiFiltre` rolü DB'den okuyor (`yonetici` tablosu): oturum yoksa 401, yanlış rolse 403.
- **İlk test projesi:** `tests/OkumaListem.Reading.Tests`. `dotnet test` CI'da açıldı.

### #14 Öneri sistemi

Dosyalar: `V203`, `V204`, `db/analysis/14-oneri.{sql,md}`, `Endpoints/OneriEndpoints.cs`, `pages/okuma/Onerilerim.tsx`.

- **Benzer okur:** iki okurun ikisi de aynı kitaplara puan ≥ 4 vermişse **ve** en az bir ortak ilgi türleri (`kullanici_ilgi.tur_id`) varsa birbirine benzer sayılıyor. Her okur için en benzer 50 okur kullanılıyor.
- **Skor:** bir kitabın skoru, o kitabı beğenen benzer okurların ortak beğeni sayılarının toplamı. Okurun rafındaki ve review yazdığı kitaplar önerilmiyor.
- **`oneri_view`** CTE kullanmadan yazıldı. Böylece `WHERE kullanici_id = …` koşulu iç alt sorgulara kadar iniyor ve view yalnızca o okurun çiftlerini hesaplıyor.
- **`oneri_mv`:** okur başına ilk 100 öneriyi tutuyor, `sira` sütunuyla. Okuyanları bekletmeden yenilenebiliyor (`CONCURRENTLY`). Yenileme `fn_oneri_mv_yenile()` ile yapılıyor, son yenilenme zamanı `oneri_mv_durum` tablosunda.
- **Ölçüm** (5.000 okur, 273 bin okuma kaydı):

  | | Süre |
  |---|---:|
  | `oneri_view` | 13,7 ms |
  | `oneri_mv` | 0,05 ms |
  | MV tam yenileme | 24 s |

  MV diskte 68 MB tutuyor.
- **Uç noktalar:**
  - `GET /onerilerim` MV'den okuyor, `?canli=true` ile view'dan anlık hesaplıyor.
  - `POST /yonetim/oneri/yenile` MV'yi elle yeniliyor.

### #15 RabbitMQ ve worker

Kod: `Shared/Olaylar/*`, `V205`, `V206`, `src/Workers/OkumaListem.Worker`. Belge: [`olaylar.md`](olaylar.md).

- **Transactional outbox:** olay, veriyle **aynı transaction'da** `olay_kutusu` tablosuna yazılıyor. ROLLBACK olursa olay da oluşmuyor. COMMIT olursa olay kesin kayıtlı. `OutboxAktarici` (Shared) olayları `okuma.events` adlı topic exchange'e yayınlıyor ve RabbitMQ'nun "aldım" onayını bekliyor.
- **Worker:** olayları topluyor ve son olaydan 10 saniye sonra tek bir MV yenilemesi yapıyor. Öneriyi etkilemeyen olaylarda yenileme yapmıyor.
- **Hata yönetimi:** yenileme başarısız olursa `oneri.yenile.retry.N` kuyrukları üzerinden yeniden deneniyor. Deneme hakkı bitince mesaj `oneri.yenile.dlq` kuyruğuna gidiyor. Bozuk mesaj doğrudan DLQ'ya düşüyor.
- **Tek seferde tek yenileme:** `V206` ile yenileme fonksiyonu advisory lock alıyor.
- **Reading'deki değişiklik:** bütün yazmalar `OkumaIslemleri` üzerinden transaction içinde yapılıyor. Böylece her değişiklik olayıyla birlikte yazılıyor.

---

## 4. Migration'lar (V200–V299 Erhan'ın aralığı)

| Dosya | İçerik |
|---|---|
| `V201__okuma_tablolari.sql` | Okuma tabloları, kısıtlar, `rol_okuyucu` yetkileri, `fn_guncelleme_tarihi` |
| `V202__kitap_ortalama_puan_trigger.sql` | `kitap.ortalama_puan` (yoksa ekler) ve trigger |
| `V203__oneri_view.sql` | `oneri_view`, kısmi indeks `ix_review_begenilen` |
| `V204__oneri_mv.sql` | `oneri_mv`, `oneri_mv_durum`, `fn_oneri_mv_yenile()` |
| `V205__olay_kutusu.sql` | `olay_kutusu` (outbox) ve NOTIFY trigger'ı |
| `V206__oneri_mv_yenile_kilit.sql` | `fn_oneri_mv_yenile()` için advisory lock |

Kural: çalışmış bir migration düzenlenmez, değişiklik yeni dosyayla yapılır. V201–V206 henüz hiçbir ortak ortamda çalışmadı. Yine de push'landıkları için değişiklikler yeni dosyayla yapılmalı (V206 bu yüzden ayrı bir dosya).

## 5. API (reading-service, `/api/reading`)

| Uç nokta | Rol | Not |
|---|---|---|
| `GET /kutuphanem?durum=` · `GET /kutuphanem/ozet` · `GET /kutuphanem/{kitapId}` | okuyucu | |
| `PUT /kutuphanem/{kitapId}` `{durum, baslamaTarihi?, bitisTarihi?}` · `DELETE /kutuphanem/{kitapId}` | okuyucu | olay: `reading.status.changed` |
| `GET /reviewlarim` · `GET /kitaplar/{id}/reviewlar?sayfa=` · `GET /kitaplar/{id}/review` | okuyucu | |
| `PUT /kitaplar/{id}/review` `{puan, metin?}` · `DELETE /kitaplar/{id}/review` | okuyucu | olay: `reading.review.*` |
| `POST /kitaplar/{id}/bitir` `{puan, metin?, bitisTarihi?}` | okuyucu | #13 senaryo 1 |
| `PUT` / `DELETE /reviewlar/{reviewId}/begeni` | okuyucu | idempotent |
| `GET` / `POST /listelerim` · `GET` / `PUT` / `DELETE /listeler/{id}` | okuyucu | |
| `POST /listeler/{id}/kitaplar` `{kitapId, sira?}` | okuyucu | #13 senaryo 3 |
| `DELETE /listeler/{id}/kitaplar/{kitapId}` · `PUT /listeler/{id}/sira` `{kitapIdler}` | okuyucu | |
| `GET /onerilerim?limit=&canli=` | okuyucu | #14 |
| `GET /yonetim/reviewlar?ara=&puan=&sayfa=` · `DELETE /yonetim/reviewlar/{id}` | yönetici | #13 moderasyon |
| `POST /yonetim/oneri/yenile` | yönetici | #14, worker'dan bağımsız elle yenileme |

Development ortamında Swagger: `/openapi/v1.json`.

---

## 6. Testler

```powershell
# Docker Desktop açıkken (Testcontainers geçici PostgreSQL ve RabbitMQ açar):
dotnet test --solution OkumaListem.slnx

# Yerelde .NET SDK yoksa (bu makinede yok), container içinde:
docker run --rm -v "${PWD}:/src" -v okuma-nuget:/root/.nuget/packages -v //var/run/docker.sock:/var/run/docker.sock `
  -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal -w /src `
  mcr.microsoft.com/dotnet/sdk:10.0 dotnet test --solution OkumaListem.slnx
```

- **Toplam 62 test**, hepsi gerçek PostgreSQL'e karşı çalışıyor. Olay hattı testleri gerçek RabbitMQ kullanıyor. Testlerin hepsi aynı collection'da, yani **sırayla** çalışıyor, çünkü ROLLBACK testleri veritabanının tamamının anlık görüntüsünü karşılaştırıyor.
- **`OKUMA_TEST_POSTGRES`** ve **`OKUMA_TEST_RABBITMQ`** ortam değişkenleri verilirse Testcontainers yerine var olan sunucular kullanılır. Daha hızlıdır. **Dikkat:** o RabbitMQ'ya bağlı başka bir worker çalışıyorsa test mesajlarını o kapar ve testler 20 saniyelik zaman aşımıyla düşer. Bu başıma geldi.
- **`tests/.../Sql/on-kosullar.sql`:** V0xx ve V1xx'ten sonra, V2xx'ten önce çalışıyor. Eksik tabloları `CREATE TABLE IF NOT EXISTS` ile sade halleriyle açıyor: `kullanici`, `okuyucu`, `yonetici`, `kullanici_ilgi`, `kitap`. #2 ve #6 merge olunca gerçek tablolar zaten var olacağı için hiçbir şey yapmayacak.
- **.NET 10 notu:** `global.json`'da `"test": { "runner": "Microsoft.Testing.Platform" }` ayarı var. Bu yüzden komut `dotnet test OkumaListem.slnx` değil, `dotnet test --solution OkumaListem.slnx`.
- **#11'in SQL testleri** ayrı: `psql … < db/tests/11-okuma-semasi.sql`. Bunlar `dotnet test`'e dahil değil.

---

## 7. Burak'ın bilmesi gerekenler (#6 – #10)

**#6 Katalog tabloları**
- Migration numarası `V1xx` olmalı. `V2xx`'ten önce çalışmak zorunda, çünkü okuma tabloları `kitap(kitap_id)` sütununa FK veriyor (`ON UPDATE CASCADE`).
- **`kitap.ortalama_puan`:** sütunu tanımlarsan tipi `numeric(3,2)` olsun ve NULL olabilsin. V202 sütunu `ADD COLUMN IF NOT EXISTS` ile ekliyor. Değeri trigger tutuyor, **elle güncellenmemeli**. Katalog CRUD'u bu sütunu yazmamalı.
- **`kullanici_ilgi.tur_id` FK'si** #6'ya ait. #2'deki yorumda tanımı var: `REFERENCES tur(tur_id) ON DELETE CASCADE`. Öneri sistemi yalnızca `tur_id` eşleşmesine bakıyor.
- **`kitap` tablosuna varsayılanı olmayan bir NOT NULL sütun eklersen** şu dosyalardaki `INSERT INTO kitap (kitap_id, baslik)` satırları bozulur:
  - `tests/.../VeritabaniFixture.cs` → `KitapAsync`
  - `tests/.../Sql/on-kosullar.sql`
  - `db/tests/11-okuma-semasi.sql`
  - `db/analysis/14-oneri.sql`

  Bana haber ver ya da bunları da güncelle.

**#9 Katalog servisi ve Kitap Detay**
- **Kitap silme:** okuma kaydı veya review'u olan kitap silinemiyor (FK `RESTRICT`, hata kodu 23503). Admin silme uç noktası bu hatayı 409 ve "Bu kitabın okuma kayıtları var" gibi bir mesajla döndürmeli. Listelerdeki kayıtlar kitapla birlikte kendiliğinden siliniyor.
- **`KitapDetay.tsx`** şimdilik bir taslak ve şu okuma bileşenlerini içeriyor: `RafDurumu`, `ListeyeEkle`, `BitirVeDegerlendir` ("Bitirdim…" butonu), `KitapReviewlari`. Hepsi yalnızca `kitapId` alıyor, istediğin yere taşıyabilirsin. Bir işlemden sonra raf ve review'ların yenilenmesi `key={…surum}` ile bileşeni yeniden yükleyerek yapılıyor. Taşırken bu mantığı koru.
- **"Şu an okuyanlar":** `SELECT … FROM okuma_durumu WHERE kitap_id = @id AND durum = 'okunuyor'`. Profili gizli okurları (`okuyucu.profil_gizli`) hariç tut.

**#7 Seed verisi**
- **Kısıtlar:**
  - `durum` değerleri: `TBR`, `okunuyor`, `bitirildi`, `DNF`.
  - `bitis_tarihi` yalnızca `bitirildi` ve `DNF` durumunda dolu olabilir, `baslama_tarihi`'nden önce olamaz.
  - Review okur başına kitap başına bir tane, puan 1–5.
  - `liste_kitap.sira` 1'den başlamalı ve listede benzersiz olmalı.
  - `kullanici` ve `okuyucu` satırları **aynı transaction'da** eklenmeli (#2'deki tam katılım kontrolü COMMIT anında çalışıyor).
- **Hız:** review başına çalışan ortalama trigger'ı 100 binlerce satırda yavaşlatır. Toplu yükleme için önce trigger'ı kapat, sonunda ortalamayı tek seferde hesapla:
  ```sql
  ALTER TABLE review DISABLE TRIGGER trg_review_ortalama_puan;
  -- … toplu INSERT …
  UPDATE kitap k SET ortalama_puan = s.ort
    FROM (SELECT kitap_id, round(avg(puan), 2) ort FROM review GROUP BY kitap_id) s
   WHERE s.kitap_id = k.kitap_id;
  ALTER TABLE review ENABLE TRIGGER trg_review_ortalama_puan;
  ```
- **Seed'in sonunda** `SELECT fn_oneri_mv_yenile();` çalıştırılmalı. Seed doğrudan SQL ile yazdığı için olay üretmez, worker da tetiklenmez. Olay üretmemesi doğru: 250 bin olay gereksiz olurdu.
- **Ölçüm betiği:** `db/analysis/14-oneri.sql` kendi sentetik verisini üretiyor. Seed hazır olunca betiğin veri üreten kısmı atlanıp gerçek veriyle tekrar ölçülebilir.

**#8 İndeksler**
- **Zaten var olan indeksler** (tekrar oluşturma):
  - `uq_review_kullanici_kitap (kullanici_id, kitap_id)`
  - `ix_review_kitap (kitap_id)`
  - `ix_review_begenilen (kitap_id, kullanici_id) WHERE puan >= 4`
  - `okuma_durumu` PK `(kullanici_id, kitap_id)`
  - `ux_okuma_listesi_kullanici_ad`
  - `uq_liste_kitap_sira`
  - `oneri_mv` üzerindeki `ux_oneri_mv` ve `ix_oneri_mv_sira`
  - `ix_olay_kutusu_bekleyen`
- `okuma_durumu (kitap_id, durum)` henüz yok. "Şu an okuyanlar" ve istatistik sorguları için iyi bir aday.
- `EXPLAIN (ANALYZE, BUFFERS)` karşılaştırmasının nasıl raporlanacağına örnek: `db/analysis/14-oneri.md`.

**#10 İstatistikler**
- DNF oranı: `okuma_durumu.durum = 'DNF'`.
- Okuma zamanı: `bitis_tarihi` (bitirme ya da bırakma günü).
- Son hareket: `guncelleme_tarihi` (trigger ile tutuluyor).
- Kitap puanı için `kitap.ortalama_puan` kullanılabilir, review'ları yeniden ortalamaya gerek yok.

---

## 8. Emine Betül'ün bilmesi gerekenler (#2 – #5)

**#2 (PR #16):** okuma tabloları bu PR'a bağlı, merge zincirinin ilk halkası. Testlerdeki sade tablolar V001'in sütun adlarını kullanıyor: `kullanici_id`, `kullanici_adi`, `eposta`, `sifre_hash`, `profil_gizli`. Bu adlar değişirse bana haber ver.

**#3 Identity / JWT**
- **JWT ile kimlik.** Reading servisi kullanıcıyı token'daki **`sub` claim'inden (= `kullanici_id`)** tanıyor. Rolü token'dan değil **veritabanından** okuyor: `okuyucu` mu `yonetici` mi diye bakıyor. Bu yüzden token'da rol claim'i olması gerekmiyor, ama `sub` mutlaka olmalı. **Dikkat:** reading servisinde JWT doğrulaması henüz **yapılandırılmadı**. `Oturum.cs` yalnızca `HttpContext.User` içindeki claim'leri okuyor. #3'te ya servislere `AddAuthentication().AddJwtBearer(…)` eklenmeli (en kolayı `ServiceDefaults.AddOkumaDefaults` içine, böylece tüm servislerde çalışır) ya da gateway token'ı doğrulayıp kimliği servislere iletmeli.
- **Geçici giriş (Development).** `X-Kullanici-Adi` başlığı (`frontend/src/api/client.ts`) yalnızca Development ortamında çalışıyor. Gerçek giriş gelince `client.ts`'teki bu satır ve `Oturum.cs`'teki geliştirme dalı silinebilir.
- **Frontend menüsü.** `AuthContext` içindeki `rol` alanı yalnızca hangi menünün gösterileceğini belirliyor. Giriş yanıtında rol dönmeli.

**#4 Sosyal servis**
- **Olaylar.** Takip ve ilgi değişiklikleri olay olarak yayınlanmalı:
  - `Program.cs`'e `builder.AddOkumaOlaylari();` ekle.
  - Değişikliği yapan transaction'ın içinde `await OlayKutusu.EkleAsync(conn, tx, new IlgiDegisti(me, turId, true));` çağır. Takip için `TakipDegisti` kullan.
  - Örnek kod [`olaylar.md`](olaylar.md) → "Social servisi (#4) nasıl bağlanır?" bölümünde.
  - Sözleşmeler `src/Shared/OkumaListem.Shared/Olaylar/Olaylar.cs` dosyasında. Alan eklemek serbest, ama silme ya da ad değiştirme yapılmamalı.
- **`social.interest.changed`** önerileri yeniler. **`social.follow.changed`** önerileri etkilemez ve şu an hiçbir kuyruğa bağlı değil.
- **Akış.** Kaynak tablolar:
  - `okuma_durumu.guncelleme_tarihi`: son durum değişikliği, trigger ile tutuluyor.
  - `review.olusturma_tarihi`.

  İstersen kendi kuyruğunu `okuma.events` exchange'ine `reading.#` ile bağlayıp akışı olaylardan da besleyebilirsin.
- **Profil istatistikleri.**
  - Yıllık okuma hedefinin ilerlemesi: `okuma_durumu WHERE durum = 'bitirildi' AND extract(year FROM bitis_tarihi) = @yil`.
  - `okuyucu.profil_gizli = true` ise reading servisi o okurun listelerini başkalarına göstermiyor. Sosyal tarafta da aynı kural uygulanmalı.

**#5 Helm / Kubernetes**
- **Reading servisi** artık RabbitMQ'ya da bağlanıyor (olay aktarıcısı): `ConnectionStrings__OkumaListem` ve `ConnectionStrings__RabbitMq`.
- **Worker** da aynı iki bağlantı dizesini istiyor. İsteğe bağlı ayarlar: `Oneri__SessizlikSuresi` (varsayılan `00:00:10`), `Oneri__EnUzunBekleme`, `Oneri__Gecikmeler__0..N`.
  - Worker'ın HTTP portu ve health uç noktası yok, bir `BackgroundService`. Liveness için süreç kontrolü yeterli.
  - Birden çok kopya çalışabilir: kuyruğu paylaşırlar, yenilemeleri advisory lock sıraya koyar.
- **RabbitMQ topolojisi** (exchange ve kuyruklar) uygulamalar başlarken kendiliğinden kuruluyor, Helm'de tanımlamaya gerek yok. Kalıcılık için PVC gerekli, çünkü kuyruklar `durable`.
- **Migration Job'ı** V201–V206'yı da çalıştırır. Seed hook'undan sonra `SELECT fn_oneri_mv_yenile();` çağrılmalı.
- **İzlemeye değer:** `oneri.yenile.dlq` kuyruğundaki mesaj sayısı 0'dan büyükse bir şeyler ters gidiyor demektir.

**Roller:** servisler şu an DB'ye `okuma` kullanıcısıyla (tablo sahibi) bağlanıyor. İleride `rol_okuyucu` yetkili bir kullanıcıya geçilirse:
- `olay_kutusu` üzerinde yalnızca INSERT yetkisi var, aktarıcı ise sahip yetkisi istiyor.
- `fn_oneri_mv_yenile()` yalnızca `rol_admin` tarafından çalıştırılabiliyor.

Yani aktarıcı ve worker sahip ya da admin bağlantısıyla çalışmalı.

---

## 9. Bilinen eksikler ve sonraya kalanlar

- **Sabit değerler:** öneri formülündeki "en benzer 50 okur" (V203) ve "MV'de okur başına 100 öneri" (V204) SQL içinde sabit. Değiştirmek için yeni bir migration gerekir.
- **Yönetici arayüzü:**
  - Öneri yenileme için buton yok, yalnızca `POST /yonetim/oneri/yenile` var.
  - Moderasyonla silinen review'lar için bir denetim tablosu yok. Kim sildi bilgisi yalnızca `reading.review.deleted` olayının `silenYoneticiId` alanında duruyor.
- **Ortalama puan testleri:** #11 ve #12 testleri `ortalama_puan` sütununun V202'nin tanımıyla aynı olduğunu varsayıyor. #6 farklı bir tip tanımlarsa testleri gözden geçir.
- **Önerilerim sayfası:** "Şimdi hesapla" butonu view'dan anlık hesaplıyor. Bu, okur başına ~14 ms, çok büyük veride yavaşlayabilir.
- **Olay kutusu:** gönderilen satırlar 7 gün sonra siliniyor. Hiç gönderilemeyen satırlar silinmiyor, `deneme_sayisi` ve `son_hata` alanlarına bakılmalı.
- **ROADMAP'te durum yok:** issue'ların bitti/bitmedi bilgisi ROADMAP'te tutulmuyor. GitHub'daki issue durumu esas.

## 10. Tuzaklar (yaşanmış)

- **Dizi ayarları ikiye katlanıyor.** .NET config binder dizi ayarlarını değiştirmiyor, sonuna ekliyor. Kodda varsayılanı olan `TimeSpan[] Gecikmeler` dizisine appsettings'ten 3 değer gelince 6 deneme oluşuyordu. Bu yüzden varsayılanlar `VarsayilanGecikmeler` içinde ayrı tutuluyor (`OneriAyarlari.cs`). Bunun için regresyon testi var.
- **Kapanışta ack kesilmemeli.** Worker kapanırken onay (ack) çağrısı iptal edilirse, DLQ'ya yazılmış mesaj kuyruğa geri dönüp iki kez işleniyordu. Ack ve yönlendirme çağrıları `CancellationToken.None` ile yapılıyor, yalnızca yenileme iptal edilebiliyor.
- **Aynı sorguda yenileme ve MV okuma.** `REFRESH MATERIALIZED VIEW CONCURRENTLY` aynı sorguda MV'yi de okuyan bir ifadeyle çağrılınca "being used by active queries" hatası veriyor. Yenileme ile `count(*) FROM oneri_mv` ayrı sorgularda olmalı.
- **CTE'ler koşulu iç sorgulara indirmiyor.** View'da CTE kullanılırsa `WHERE kullanici_id = …` iç sorgulara inmiyor ve view her seferinde bütün okurları hesaplıyor (birden çok yerde kullanılan CTE materialize edilir). `oneri_view` bu yüzden iç içe alt sorgularla yazıldı.
- **Bu makinedeki ortam:**
  - .NET SDK kurulu değil, build ve testler Docker'da çalıştırıldı.
  - `python3` Windows Store kısayolu ve ara sıra çalışmıyor, dosya düzenlemede Node kullanıldı.
  - Bazı `.cs` dosyaları CRLF satır sonlu. Git bunları LF'ye çeviriyor (`.gitattributes`), uyarılar zararsız.
- **Uçtan uca deneme düzeni.** Servisi gerçek bir DB ile yerelde denemek için:
  1. Boş bir veritabanına `on-kosullar.sql` + `V2*.sql` uygula.
  2. Birkaç kullanıcı ve kitap ekle.
  3. Reading ve worker'ı `dotnet run` ile container'da başlat (`ASPNETCORE_ENVIRONMENT=Development`).
  4. `curl -H "X-Kullanici-Adi: okur" …` ile istek at.

  #13, #14 ve #15 bu şekilde denendi.
