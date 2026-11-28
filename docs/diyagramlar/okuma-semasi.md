# Okuma tabloları – Kavramsal ve İlişkisel Model (Issue #11)

Kapsam: `Okuma_Durumu`, `Review`, `Review_Begeni`, `Okuma_Listesi`, `Liste_Kitap` ve `Kitap.ortalama_puan` trigger'ı.
`Okuyucu` kullanıcı şemasına (#2), `Kitap` katalog şemasına (#6) aittir; burada yalnızca bağlantı noktası olarak gösterilir.

Migration'lar: `V201__okuma_tablolari.sql`, `V202__kitap_ortalama_puan_trigger.sql` · Testler: `db/tests/11-okuma-semasi.sql`

---

## 1. Kavramsal model (ER diyagramı)

Gösterim [#2 ile aynı](kullanici-ve-roller.md): dikdörtgen = varlık, oval = öznitelik, eşkenar dörtgen = ilişki, **kalın çizgi = tam katılım**, kesikli kutu = başka issue'ya ait varlık.

### 1a. Okuyucu – Kitap ilişkileri (Rafa koyar, Değerlendirir, Beğenir)

```mermaid
flowchart LR
    O[Okuyucu]:::dis -- M --- RK{Rafa koyar}
    RK -- N --- K[Kitap]:::dis
    RK --- RK_d([durum])
    RK --- RK_b([baslama_tarihi])
    RK --- RK_bt([bitis_tarihi])
    RK --- RK_g([guncelleme_tarihi])

    O -- 1 --- YZ{Yazar}
    YZ ===|"N · tam"| R[Review]
    R ===|"N · tam"| HK{Hakkında}
    HK -- 1 --- K
    R --- R_id([<u>review_id</u>])
    R --- R_p([puan])
    R --- R_m([metin])

    O -- M --- BG{Beğenir}
    BG -- N --- R
    BG --- BG_t([begeni_tarihi])

    K --- K_o([ortalama_puan · türetilmiş])

    classDef dis stroke-dasharray: 5 5
```

### 1b. Okuma listeleri

```mermaid
flowchart LR
    O[Okuyucu]:::dis -- 1 --- OL{Oluşturur}
    OL ===|"N · tam"| L[Okuma_Listesi]
    L --- L_id([<u>liste_id</u>])
    L --- L_ad([ad])
    L --- L_a([aciklama])
    L --- L_g([gizli])

    L -- M --- IC{İçerir}
    IC -- N --- K[Kitap]:::dis
    IC --- IC_s([sira])
    IC --- IC_e([eklenme_tarihi])

    classDef dis stroke-dasharray: 5 5
```

**Kurallar**

| Kural | Açıklama |
|---|---|
| Rafa koyar (M:N) | Bir kitap okuyucunun rafında tek satırdır; durum değişince satır güncellenir, yenisi eklenmez. Durum: `TBR`, `okunuyor`, `bitirildi`, `DNF`. |
| Değerlendirir (Review) | Review kendi kimliği olan bir varlıktır (beğenilebildiği için). Bir okuyucu bir kitaba en fazla bir review yazar; puan 1–5 zorunlu, metin isteğe bağlı. |
| Beğenir (M:N) | Bir okuyucu bir review'u en fazla bir kez beğenir. |
| Okuma listesi | Bir okuyucunun adlı, sıralı, gizli/açık listeleri. Aynı kitap bir listede bir kez, her sıra numarası bir kez bulunur. |
| `ortalama_puan` | Türetilmiş öznitelik; review'lardan trigger ile hesaplanır. |

---

## 2. İlişkisel model

```mermaid
erDiagram
    Okuyucu ||--o{ Okuma_Durumu : "rafa koyar"
    Kitap ||--o{ Okuma_Durumu : "rafta"
    Okuyucu ||--o{ Review : "yazar"
    Kitap ||--o{ Review : "hakkında"
    Okuyucu ||--o{ Review_Begeni : "beğenir"
    Review ||--o{ Review_Begeni : "beğenilir"
    Okuyucu ||--o{ Okuma_Listesi : "oluşturur"
    Okuma_Listesi ||--o{ Liste_Kitap : "içerir"
    Kitap ||--o{ Liste_Kitap : "listede"

    Okuma_Durumu {
        int kullanici_id PK, FK "Okuyucu, ON DELETE CASCADE"
        int kitap_id PK, FK "Kitap, ON DELETE RESTRICT"
        varchar durum "NOT NULL, CHECK TBR/okunuyor/bitirildi/DNF"
        date baslama_tarihi
        date bitis_tarihi "yalnızca bitirildi/DNF"
        timestamptz eklenme_tarihi "DEFAULT now()"
        timestamptz guncelleme_tarihi "NOT NULL DEFAULT now(), trigger"
    }
    Review {
        int review_id PK
        int kullanici_id FK "Okuyucu, ON DELETE CASCADE"
        int kitap_id FK "Kitap, ON DELETE RESTRICT"
        smallint puan "NOT NULL, CHECK 1-5"
        varchar metin
        timestamptz olusturma_tarihi "DEFAULT now()"
        timestamptz guncelleme_tarihi "trigger"
    }
    Review_Begeni {
        int kullanici_id PK, FK "Okuyucu, ON DELETE CASCADE"
        int review_id PK, FK "Review, ON DELETE CASCADE"
        timestamptz begeni_tarihi "DEFAULT now()"
    }
    Okuma_Listesi {
        int liste_id PK
        int kullanici_id FK "Okuyucu, ON DELETE CASCADE"
        varchar ad "NOT NULL"
        varchar aciklama
        boolean gizli "NOT NULL DEFAULT false"
        timestamptz olusturma_tarihi "DEFAULT now()"
    }
    Liste_Kitap {
        int liste_id PK, FK "Okuma_Listesi, ON DELETE CASCADE"
        int kitap_id PK, FK "Kitap, ON DELETE CASCADE"
        int sira "NOT NULL, CHECK > 0"
        timestamptz eklenme_tarihi "DEFAULT now()"
    }
    Kitap {
        int kitap_id PK "#6'da tanımlanır"
        numeric ortalama_puan "trigger (V202)"
    }
    Okuyucu {
        int kullanici_id PK "#2'de tanımlanır"
    }
```

**Şema (metin gösterimi)** — altı çizili = birincil anahtar, `→` = yabancı anahtar.

- **Okuma_Durumu**(<u>kullanici_id</u> → Okuyucu, <u>kitap_id</u> → Kitap, durum, baslama_tarihi, bitis_tarihi, eklenme_tarihi, guncelleme_tarihi)
- **Review**(<u>review_id</u>, kullanici_id → Okuyucu, kitap_id → Kitap, puan, metin, olusturma_tarihi, guncelleme_tarihi)
- **Review_Begeni**(<u>kullanici_id</u> → Okuyucu, <u>review_id</u> → Review, begeni_tarihi)
- **Okuma_Listesi**(<u>liste_id</u>, kullanici_id → Okuyucu, ad, aciklama, gizli, olusturma_tarihi)
- **Liste_Kitap**(<u>liste_id</u> → Okuma_Listesi, <u>kitap_id</u> → Kitap, sira, eklenme_tarihi)

**Kısıtlar**

| Tablo | Kısıt |
|---|---|
| `Okuma_Durumu` | `durum` CHECK (4 değer); `bitis_tarihi >= baslama_tarihi`; `bitis_tarihi` yalnızca `bitirildi`/`DNF` iken dolu olabilir. `guncelleme_tarihi` her UPDATE'te trigger ile `now()` olur (sosyal akış #4 buna göre sıralar) |
| `Review` | `UNIQUE (kullanici_id, kitap_id)`; `puan` `NOT NULL`, `CHECK (1–5)`. `review(kitap_id)` indeksi: ortalama trigger'ı ve kitap detayı için |
| `Okuma_Listesi` | `(kullanici_id, lower(ad))` benzersiz; ad boş olamaz |
| `Liste_Kitap` | `CHECK (sira > 0)`; `UNIQUE (liste_id, sira) DEFERRABLE` — sıra kaydırma/yer değiştirme tek transaction'da yapılabilir |
| Silme | Okuyucu → tüm tablolar `CASCADE`. Kitap → `Review`, `Okuma_Durumu` `RESTRICT` (okunmuş/değerlendirilmiş kitap silinemez); Kitap → `Liste_Kitap` `CASCADE` (liste katalog silmeyi engellemez). Kitap FK'leri `ON UPDATE CASCADE` |

**`Kitap.ortalama_puan` trigger'ı (V202)**

- `review` üzerinde `AFTER INSERT OR DELETE OR UPDATE OF puan, kitap_id`; ilgili kitabın ortalaması `AVG` ile baştan hesaplanır (review yoksa `NULL`). Review başka kitaba taşınırsa iki kitap da yenilenir.
- `SECURITY DEFINER`: `rol_okuyucu` `kitap` tablosuna yazamaz; trigger fonksiyon sahibinin yetkisiyle çalışır.
- Eşzamanlılık: önce kitap satırı `FOR UPDATE` ile kilitlenir, sonra ortalama hesaplanır. Aynı kitaba aynı anda gelen iki review'dan ikincisi birincinin `COMMIT`'ini bekler ve onun puanını da görür.

---

## 3. Yetkiler (`rol_okuyucu`)

`SELECT` varsayılan olarak gelir (V002). Ek olarak:

| Tablo | INSERT / DELETE | UPDATE |
|---|---|---|
| `okuma_durumu` | ✓ | `durum`, `baslama_tarihi`, `bitis_tarihi` |
| `review` | ✓ | `puan`, `metin` |
| `review_begeni` | ✓ | — |
| `okuma_listesi` | ✓ | `ad`, `aciklama`, `gizli` |
| `liste_kitap` | ✓ | `sira` |

Anahtar sütunlar ve tarih damgaları okuyucu tarafından değiştirilemez. Satırın okuyucuya ait olup olmadığı servis katmanında (#12) denetlenir.
