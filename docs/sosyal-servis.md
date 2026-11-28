# Sosyal servis (#4)

`src/Services/Social` · gateway yolu `/api/social/...` · lokal port 5104.

Tüm uç noktalar (ping hariç) **okuyucu** oturumu ister. Rol token'dan değil veritabanından okunur: hesap silinmişse 401, yönetici ise 403 döner (`Endpoints/Oturum.cs`).

## Uç noktalar

| Metot | Yol | Ne yapar |
|---|---|---|
| GET | `/kullanicilar?ara=&sayfa=&boyut=` | Okuyucu arama (kullanıcı adı / ad soyad, büyük-küçük harf duyarsız). Kendisi ve yöneticiler sonuçta yok. Sıra: tam eşleşen ad, takipçi sayısı, ad. |
| GET | `/kullanicilar/{id}?yil=` | Okur profili + istatistikler (aşağıda). Okuyucu değilse 404. |
| PUT / DELETE | `/takip/{id}` | Takip et / bırak. İdempotent: `{ degisti: false }` = zaten öyleydi. Kendini takip 400, okuyucu olmayan 404. |
| GET | `/ben/takipciler`, `/ben/takip-edilenler` | Takip listelerim (en yeni en üstte). |
| GET | `/turler` | Tüm türler, `secili` = ilgi türüm mü. |
| PUT / DELETE | `/ilgilerim/{turId}` | İlgi türü ekle / çıkar. Olmayan tür 404. |
| GET | `/akis?once=&limit=` | Takip ettiklerimin raf değişiklikleri ve review'ları, yeniden eskiye. Sonraki sayfa: `once` = önceki sayfanın son öğesinin `tarih`'i. |
| PUT | `/hedefler/{yil}` `{ hedefKitap, hedefSayfa }` | Yıllık okuma hedefi koy / güncelle (`okuma_hedefi`). En az biri dolu, pozitif; yıl 2000–2100. |
| DELETE | `/hedefler/{yil}` | Hedefi kaldır. |

## Olaylar

Takip ve ilgi değişiklikleri, veriyi değiştiren transaction'ın içinde olay kutusuna yazılır (`SosyalIslemler.cs`, bkz. [olaylar.md](olaylar.md)):

- `social.follow.changed` → `TakipDegisti(takipEdenId, takipEdilenId, takip)`
- `social.interest.changed` → `IlgiDegisti(kullaniciId, turId, eklendi)` (worker önerileri yeniler)

Değişiklik olmayan istekte (zaten takip ediliyor vb.) olay yazılmaz.

## Akış ve gizlilik

- Kaynaklar: `okuma_durumu.guncelleme_tarihi` (raf değişikliği, trigger ile tutulur) ve `review.olusturma_tarihi`.
- `okuyucu.profil_gizli = true` olan okurun **raf değişiklikleri** akışta görünmez. **Review'ları** görünür, çünkü review'lar kitap sayfasında zaten herkese açık (reading servisi).
- Profil istatistikleri gizli profilde yalnızca sahibine döner (`istatistikler: null`).

## Profil istatistikleri

- Raf başına kitap sayısı (boş raflar 0), review sayısı ve verdiği ortalama puan.
- Seçilen yılda bitirilen kitap ve sayfa sayısı (`durum = 'bitirildi'`, `bitis_tarihi`'nin yılı; sayfa = `kitap.sayfa_sayisi` toplamı).
- O yılın hedefi (varsa); arayüz ilerleme çubuğu olarak gösterir.
- Bitirilen kitapların en çok görülen 5 türü.

## Veritabanı

`V003__takip_indeksi.sql`: `takip (takip_edilen_id)` indeksi. PK `(takip_eden_id, takip_edilen_id)` "kimi takip ediyorum" yönünü karşılıyor; takipçi sayısı ve takipçi listesi ters yönde olduğu için ayrı indeks gerekiyor.

## Testler

`tests/OkumaListem.Social.Tests` (gerçek PostgreSQL, reading testleriyle aynı düzen):

- `TakipVeIlgiTestleri`: takip / ilgi olayları, tekrar istekte olay yok, 400/404 durumlarında ne satır ne olay kalır, arama ve takip listeleri.
- `AkisVeProfilTestleri`: akış sırası ve sayfalama, gizli profil kuralı, istatistikler ve yıllık hedef.

## Arayüz

- **Sosyal** sayfası (`frontend/src/pages/sosyal/Sosyal.tsx`): Akış · Kişi bul · Takip · İlgi türlerim · İstatistiklerim (yıllık hedef formu dahil).
- **Okur profili** `/kullanici/:id` (`KullaniciProfil.tsx`): takip et/bırak, ilgi türleri, istatistikler.
