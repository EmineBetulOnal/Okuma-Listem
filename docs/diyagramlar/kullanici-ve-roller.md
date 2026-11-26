# Kullanıcı tabloları – Kavramsal ve İlişkisel Model (Issue #2)

Kapsam: `Kullanici`, `Okuyucu`, `Yonetici`, `Takip`, `Kullanici_Ilgi`, `Okuma_Hedefi`.
`Tur` varlığı katalog şemasına aittir (#6); burada yalnızca `Kullanici_Ilgi`'nin bağlandığı yer olarak gösterilir.

Dosyanın düzeni:
- **Bölüm 1 – Kavramsal model (ER):** varlıklar, öznitelikler, ilişkiler. Okunabilirlik için iki şekle bölündü (1a, 1b); ikisi de aynı ER modelinin parçasıdır.
- **Bölüm 2 – İlişkisel model:** ER modelinin tablolara dönüştürülmüş hali (PK, FK, kısıtlar).
- Katalog şeması (`Tur`, `Yazar`, `Kitap`…) burada yer almaz; #6'nın kendi dosyasında çizilir.

> Not: Öznitelikler DDL yazılmadan önceki taslaktır. Migration (`V001–V099`) yazılırken değişirse bu dosya da aynı PR'da güncellenir.

---

## 1. Kavramsal model (ER diyagramı)

Gösterim: dikdörtgen = varlık, oval = öznitelik (altı çizili = anahtar öznitelik: varlığı tek başına belirleyen her öznitelik, yani PK ve diğer aday anahtarlar), eşkenar dörtgen = ilişki,
`d` dairesi = ayrık (disjoint) özelleşme, çift kenarlı dikdörtgen = zayıf varlık (kesikli altı çizili = kısmi anahtar), kalın kenarlı eşkenar dörtgen = tanımlayıcı ilişki, **kalın çizgi = tam katılım**, kesikli kutu = başka issue'ya ait varlık.

Model iki şekilde çizildi; ikisindeki `Okuyucu` aynı varlıktır.

### 1a. Kavramsal – Kullanıcı hiyerarşisi (özelleşme)

```mermaid
flowchart TB
    K_id([<u>kullanici_id</u>]) --- K
    K_ad([<u>kullanici_adi</u>]) --- K
    K_ep([<u>eposta</u>]) --- K
    K_sf([sifre_hash]) --- K
    K_is([ad_soyad]) --- K
    K_kt([kayit_tarihi]) --- K
    K_sg([son_giris]) --- K

    K[Kullanici] ===|tam| ISA((d))
    ISA --- O[Okuyucu]
    ISA --- Y[Yonetici]

    O --- O_bio([biyografi])
    O --- O_pg([profil_gizli])
    Y --- Y_at([atanma_tarihi])
```

### 1b. Kavramsal – Okuyucunun ilişkileri (Takip eder, İlgilenir, Hedef koyar)

```mermaid
flowchart LR
    TK_t([takip_tarihi]) --- TK
    O[Okuyucu] -- "M · takip eden" --- TK{Takip eder}
    TK -- "N · takip edilen" --- O

    O -- M --- IL{İlgilenir}
    IL -- N --- T[Tur]:::dis
    IL --- IL_t([eklenme_tarihi])

    O -- 1 --- HK{Hedef koyar}:::tanim
    HK ===|"N · tam"| H[[Okuma_Hedefi]]
    H --- H_y(["<span style='text-decoration:underline dashed'>yil</span>"])
    H --- H_k([hedef_kitap])
    H --- H_s([hedef_sayfa])

    classDef tanim stroke-width:3px
    classDef dis stroke-dasharray: 5 5
```

**Kurallar**

| Kural | Açıklama |
|---|---|
| Özelleşme: ayrık + tam | Her kullanıcı ya okuyucu ya yöneticidir, ikisi birden olamaz (JWT'deki tek rol ile aynı). Kayıt her zaman `Kullanici` + `Okuyucu` satırını tek transaction'da oluşturur (#3). |
| Takip eder (M:N, özyinelemeli) | Bir okuyucu birçok okuyucuyu takip eder, birçok okuyucu tarafından takip edilir. Kişi kendini takip edemez; aynı çift iki kez olamaz. |
| İlgilenir (M:N) | Bir okuyucu birçok türle ilgilenebilir; bir türle birçok okuyucu ilgilenebilir. Katılım iki tarafta da kısmidir. |
| Hedef koyar (1:N, tanımlayıcı) | `Okuma_Hedefi` zayıf varlıktır: kendi başına anahtarı yoktur, okuyucu + `yil` ile belirlenir. Bir okuyucu her yıl için en fazla bir hedef koyar; kitap sayısı, sayfa sayısı ya da ikisi birden hedeflenebilir. Geçmiş yılların hedefleri saklanır. |

---

## 2. İlişkisel model

```mermaid
erDiagram
    Kullanici ||--o| Yonetici : "ISA"
    Kullanici ||--o| Okuyucu : "ISA"
    Okuyucu ||--o{ Takip : "takip eden"
    Okuyucu ||--o{ Takip : "takip edilen"
    Okuyucu ||--o{ Kullanici_Ilgi : "ilgilenir"
    Okuyucu ||--o{ Okuma_Hedefi : "hedef koyar"
    Tur ||--o{ Kullanici_Ilgi : "ilgi konusu"

    Kullanici {
        int kullanici_id PK
        varchar kullanici_adi UK "NOT NULL"
        varchar eposta UK "NOT NULL"
        varchar sifre_hash "NOT NULL, BCrypt"
        varchar ad_soyad
        timestamptz kayit_tarihi "DEFAULT now()"
        timestamptz son_giris "NULL = hiç giriş yapmadı"
    }
    Okuyucu {
        int kullanici_id PK, FK "Kullanici, ON DELETE CASCADE"
        text biyografi
        boolean profil_gizli "NOT NULL DEFAULT false"
    }
    Yonetici {
        int kullanici_id PK, FK "Kullanici, ON DELETE CASCADE"
        timestamptz atanma_tarihi "DEFAULT now()"
    }
    Takip {
        int takip_eden_id PK, FK "Okuyucu, ON DELETE CASCADE"
        int takip_edilen_id PK, FK "Okuyucu, ON DELETE CASCADE"
        timestamptz takip_tarihi "DEFAULT now()"
    }
    Kullanici_Ilgi {
        int kullanici_id PK, FK "Okuyucu, ON DELETE CASCADE"
        int tur_id PK, FK "Tur (#6), ON DELETE CASCADE"
        timestamptz eklenme_tarihi "DEFAULT now()"
    }
    Okuma_Hedefi {
        int kullanici_id PK, FK "Okuyucu, ON DELETE CASCADE"
        smallint yil PK "CHECK >= 2000"
        int hedef_kitap "NULL, CHECK > 0"
        int hedef_sayfa "NULL, CHECK > 0"
    }
    Tur {
        int tur_id PK "#6'da tanımlanır"
    }
```

**Şema (metin gösterimi)** — altı çizili = birincil anahtar, `→` = yabancı anahtar. Diğer aday anahtarlar (`kullanici_adi`, `eposta`) ilişkisel şemada altı çizilmez, `UNIQUE` kısıtı olarak tanımlanır.

- **Kullanici**(<u>kullanici_id</u>, kullanici_adi, eposta, sifre_hash, ad_soyad, kayit_tarihi, son_giris)
- **Okuyucu**(<u>kullanici_id</u> → Kullanici, biyografi, profil_gizli)
- **Yonetici**(<u>kullanici_id</u> → Kullanici, atanma_tarihi)
- **Takip**(<u>takip_eden_id</u> → Okuyucu, <u>takip_edilen_id</u> → Okuyucu, takip_tarihi)
- **Okuma_Hedefi**(<u>kullanici_id</u> → Okuyucu, <u>yil</u>, hedef_kitap, hedef_sayfa)
- **Kullanici_Ilgi**(<u>kullanici_id</u> → Okuyucu, <u>tur_id</u> → Tur, eklenme_tarihi)

**Kısıtlar**

| Tablo | Kısıt |
|---|---|
| `Kullanici` | `kullanici_adi` (username) ve `eposta` benzersizdir; büyük/küçük harf duyarsız olsun diye `UNIQUE` indeks `lower(...)` üzerine kurulur (`Ali` ile `ali` ayrı hesap açamaz). `kullanici_adi`, `eposta`, `sifre_hash` `NOT NULL` |
| `Okuyucu` | `profil_gizli` `NOT NULL DEFAULT false` (gizli profilin rafları ve istatistikleri yalnızca sahibine görünür) |
| `Okuma_Hedefi` | PK `(kullanici_id, yil)` → yılda tek hedef; `hedef_kitap`, `hedef_sayfa` ayrı ayrı `CHECK (> 0)`; `CHECK (hedef_kitap IS NOT NULL OR hedef_sayfa IS NOT NULL)` → boş hedef olamaz. İlerleme saklanmaz, `Okuma_Durumu`'ndan (#11) hesaplanır; sayfa ilerlemesi için `Kitap.sayfa_sayisi` (#6) gerekir |
| `Takip` | `CHECK (takip_eden_id <> takip_edilen_id)` — kendini takip edemez; PK aynı çiftin tekrarını engeller |
| `Okuyucu` / `Yonetici` | Ayrıklık ve tam katılım tablo kısıtıyla ifade edilemez; trigger ile sağlanır. Ayrıklık anında kontrol edilir; tam katılım `COMMIT` anında (ertelenmiş constraint trigger), bu yüzden `Kullanici` ve alt sınıf satırı aynı transaction'da eklenir. Rol değişimi: aynı transaction'da önce eski alt sınıf satırı silinir, sonra yenisi eklenir |
| `Kullanici.son_giris` | Her başarılı girişte güncellenir (#3); "en aktif okurlar" raporu (#10) ve yönetici kullanıcı araması için |
| Silme | Kullanıcı silinince alt tablo satırı, takip ve ilgi kayıtları `CASCADE` ile silinir |

**Kavramsaldan ilişkisele dönüşüm**

- Özelleşme → her alt sınıf için ayrı tablo; PK aynı zamanda üst sınıfa FK (*tablo-başına-sınıf* yaklaşımı).
- Zayıf varlık (`Okuma_Hedefi`) → ayrı tablo; PK = sahibin PK'si (`kullanici_id`, aynı zamanda FK) + kısmi anahtar (`yil`).
- M:N ilişkiler (`Takip eder`, `İlgilenir`) → iki tarafın anahtarlarından oluşan bileşik PK'li ayrı tablo; ilişkinin özniteliği (`takip_tarihi`, `eklenme_tarihi`) bu tabloya taşınır.

---

## 3. Veritabanı rolleri

ER modelinin parçası değildir; aynı issue'da migration ile oluşturulur.

| Rol | Yetki |
|---|---|
| `rol_admin` | Tüm tablolarda `SELECT, INSERT, UPDATE, DELETE` |
| `rol_okuyucu` | Kendi verisi için okuma/yazma; katalog tablolarında yalnızca `SELECT` (yazma `REVOKE`) |
