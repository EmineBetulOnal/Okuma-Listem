# Katalog tabloları – Kavramsal ve İlişkisel Model (Issue #6)

Kapsam: `Yazar`, `Yayinevi`, `Kitap`, `Tur`, `Kitap_Yazar`, `Kitap_Tur`.
`Okuyucu` ve `Kullanici_Ilgi` #2'ye aittir ([kullanici-ve-roller.md](kullanici-ve-roller.md)); burada yalnızca `Tur`'a bağlandıkları yer gösterilir.
Migration: [`V101__katalog_tablolari.sql`](../../db/migrations/V101__katalog_tablolari.sql) · Kısıt testleri: [`db/tests/6-katalog-semasi.sql`](../../db/tests/6-katalog-semasi.sql)

Gösterim [#2](kullanici-ve-roller.md) ile aynıdır: dikdörtgen = varlık, oval = öznitelik (altı çizili = anahtar öznitelik), eşkenar dörtgen = ilişki, kesikli kutu = başka issue'ya ait varlık.

---

## 1. Kavramsal model (ER diyagramı)

```mermaid
flowchart LR
    KT_id([<u>kitap_id</u>]) --- KT
    KT_isbn([<u>isbn</u>]) --- KT
    KT_b([baslik]) --- KT
    KT_y([yayin_yili]) --- KT
    KT_s([sayfa_sayisi]) --- KT
    KT_d([dil]) --- KT
    KT_a([aciklama]) --- KT
    KT_o([ortalama_puan]) --- KT
    KT_e([eklenme_tarihi]) --- KT

    YE[Yayinevi] -- 1 --- YAY{Yayınlar}
    YAY -- N --- KT[Kitap]
    YE --- YE_id([<u>yayinevi_id</u>])
    YE --- YE_ad([<u>ad</u>])
    YE --- YE_s([sehir])
    YE --- YE_w([web_sitesi])

    YZ[Yazar] -- M --- YZD{Yazar}
    YZD -- N --- KT
    YZD --- YZD_s([sira])
    YZ --- YZ_id([<u>yazar_id</u>])
    YZ --- YZ_ad([ad_soyad])
    YZ --- YZ_dy([dogum_yili])
    YZ --- YZ_u([ulke])
    YZ --- YZ_b([biyografi])

    KT -- M --- TRD{Türündendir}
    TRD -- N --- T[Tur]
    T --- T_id([<u>tur_id</u>])
    T --- T_ad([<u>ad</u>])
    T --- T_a([aciklama])

    O[Okuyucu]:::dis -- M --- IL{İlgilenir}:::dis
    IL -- N --- T

    classDef dis stroke-dasharray: 5 5
```

**Kurallar**

| Kural | Açıklama |
|---|---|
| Yayınlar (1:N) | Bir kitabın en fazla bir yayınevi vardır; yayınevi bilinmeyebilir (kısmi katılım). Yayınevi silinirse kitap katalogda kalır, yayınevi boş olur. |
| Yazar (M:N) | Bir kitabın birden çok yazarı olabilir (`sira` kapaktaki sıradır); bir yazarın birçok kitabı olabilir. Kitabı olan yazar silinemez. |
| Türündendir (M:N) | Bir kitap birden çok türde olabilir. Kitabı olan tür silinemez. |
| İlgilenir (#2) | Bir tür silinirse o türe olan okur ilgileri de silinir. |
| `ortalama_puan` | Türetilmiş öznitelik: review puanlarından hesaplanır, trigger ile tutulur (#11, V202). |

---

## 2. İlişkisel model

```mermaid
erDiagram
    Yayinevi |o--o{ Kitap : "yayınlar"
    Kitap ||--o{ Kitap_Yazar : ""
    Yazar ||--o{ Kitap_Yazar : ""
    Kitap ||--o{ Kitap_Tur : ""
    Tur ||--o{ Kitap_Tur : ""
    Tur ||--o{ Kullanici_Ilgi : "ilgi konusu"

    Yayinevi {
        int yayinevi_id PK
        varchar ad UK "NOT NULL, lower(ad) benzersiz"
        varchar sehir
        varchar web_sitesi
    }
    Kitap {
        int kitap_id PK
        varchar baslik "NOT NULL"
        varchar isbn UK "NULL olabilir, ISBN-10/13"
        int yayinevi_id FK "Yayinevi, ON DELETE SET NULL"
        smallint yayin_yili
        int sayfa_sayisi "CHECK > 0"
        varchar dil "NOT NULL DEFAULT 'Türkçe'"
        varchar aciklama
        numeric ortalama_puan "trigger ile (V202)"
        timestamptz eklenme_tarihi "DEFAULT now()"
    }
    Yazar {
        int yazar_id PK
        varchar ad_soyad "NOT NULL"
        smallint dogum_yili
        varchar ulke
        varchar biyografi
    }
    Kitap_Yazar {
        int kitap_id PK, FK "Kitap, ON DELETE CASCADE"
        int yazar_id PK, FK "Yazar, ON DELETE RESTRICT"
        smallint sira "NOT NULL DEFAULT 1"
    }
    Tur {
        int tur_id PK
        varchar ad UK "NOT NULL, lower(ad) benzersiz"
        varchar aciklama
    }
    Kitap_Tur {
        int kitap_id PK, FK "Kitap, ON DELETE CASCADE"
        int tur_id PK, FK "Tur, ON DELETE RESTRICT"
    }
    Kullanici_Ilgi {
        int kullanici_id PK, FK "Okuyucu (#2)"
        int tur_id PK, FK "Tur, ON DELETE CASCADE"
    }
```

**Şema (metin gösterimi)** — altı çizili = birincil anahtar, `→` = yabancı anahtar.

- **Yayinevi**(<u>yayinevi_id</u>, ad, sehir, web_sitesi)
- **Yazar**(<u>yazar_id</u>, ad_soyad, dogum_yili, ulke, biyografi)
- **Tur**(<u>tur_id</u>, ad, aciklama)
- **Kitap**(<u>kitap_id</u>, baslik, isbn, yayinevi_id → Yayinevi, yayin_yili, sayfa_sayisi, dil, aciklama, ortalama_puan, eklenme_tarihi)
- **Kitap_Yazar**(<u>kitap_id</u> → Kitap, <u>yazar_id</u> → Yazar, sira)
- **Kitap_Tur**(<u>kitap_id</u> → Kitap, <u>tur_id</u> → Tur)

**Kısıtlar**

| Tablo | Kısıt |
|---|---|
| `Kitap` | `baslik` `NOT NULL` ve boş olamaz. `isbn` `UNIQUE`; NULL olabilir (eski baskılarda ISBN yoktur, birden çok NULL'a izin verilir); biçim `CHECK`: tiresiz ISBN-10 veya 978/979 ile başlayan ISBN-13. `sayfa_sayisi > 0`, `ortalama_puan` 1–5 |
| `Yayinevi`, `Tur` | `ad` `NOT NULL`, boş olamaz; `UNIQUE` indeks `lower(ad)` üzerinde (büyük/küçük harf duyarsız, #2'deki `kullanici_adi` gibi). Not: `lower()` Türkçe `I/ı` eşlemesi yapmaz |
| `Yazar` | `ad_soyad` `NOT NULL`; benzersiz değil (aynı adlı iki yazar olabilir) |
| `Kitap_Yazar` | PK aynı yazarın aynı kitaba iki kez bağlanmasını engeller; `sira > 0` |
| FK silme | `Yayinevi → Kitap` **SET NULL** · `Yazar → Kitap_Yazar` **RESTRICT** · `Tur → Kitap_Tur` **RESTRICT** · `Kitap → Kitap_Yazar/Kitap_Tur` **CASCADE** · `Tur → Kullanici_Ilgi` **CASCADE** |
| FK güncelleme | Tüm FK'ler **ON UPDATE CASCADE** |
| Yetkiler | V002 varsayılanları: `rol_admin` tam CRUD, `rol_okuyucu` yalnızca `SELECT` |

Kitap silme ayrıca #11'deki FK'lere bağlıdır: okuma kaydı (`okuma_durumu`) veya review'u olan kitap silinemez (RESTRICT); okuma listelerindeki kayıtları kitapla birlikte silinir (CASCADE).

**Kavramsaldan ilişkisele dönüşüm**

- 1:N `Yayınlar` → N tarafına (`Kitap`) FK olarak `yayinevi_id`; katılım kısmi olduğu için NULL olabilir.
- M:N `Yazar`, `Türündendir` → bileşik PK'li ayrı tablolar; ilişkinin özniteliği (`sira`) `Kitap_Yazar`'a taşınır.
- `isbn`, `Yayinevi.ad`, `Tur.ad` aday anahtardır; ilişkisel şemada `UNIQUE` kısıtı olarak tanımlanır.
