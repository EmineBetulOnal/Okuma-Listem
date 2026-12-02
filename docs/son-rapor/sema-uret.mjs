// İlişkisel şema diyagramını (sema.svg) üretir. Çalıştırma: node docs/son-rapor/sema-uret.mjs
// Kutular sütunlara yerleştirilir; her yabancı anahtar, kaynak satırdan hedef PK satırına
// kendi "şeridinden" geçen dik açılı bir okla çizilir (şeritler çakışmasın diye ayrı x'lerde).
import { writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { dirname, join } from 'node:path'

const G = 190, SATIR = 17, BASLIK = 22
const kol = { A: 70, B: 395, C: 720, D: 1045 }
const T = {}
function tablo(ad, sutun, y, cols) { T[ad] = { ad, x: kol[sutun], y, cols, sutun } }
// cols: [ad, 'pk' | 'fk' | 'pkfk' | '']
tablo('Kullanici', 'A', 20, [['kullanici_id', 'pk'], ['kullanici_adi', 'u'], ['eposta', 'u'], ['sifre_hash', ''], ['ad_soyad', ''], ['kayit_tarihi', ''], ['son_giris', '']])
tablo('Okuyucu', 'A', 185, [['kullanici_id', 'pkfk'], ['biyografi', ''], ['profil_gizli', '']])
tablo('Yonetici', 'A', 290, [['kullanici_id', 'pkfk'], ['atanma_tarihi', '']])
tablo('Takip', 'A', 380, [['takip_eden_id', 'pkfk'], ['takip_edilen_id', 'pkfk'], ['takip_tarihi', '']])
tablo('Okuma_Hedefi', 'A', 485, [['kullanici_id', 'pkfk'], ['yil', 'pk'], ['hedef_kitap', ''], ['hedef_sayfa', '']])
tablo('Kullanici_Ilgi', 'A', 605, [['kullanici_id', 'pkfk'], ['tur_id', 'pkfk'], ['eklenme_tarihi', '']])

tablo('Okuma_Durumu', 'B', 20, [['kullanici_id', 'pkfk'], ['kitap_id', 'pkfk'], ['durum', ''], ['baslama_tarihi', ''], ['bitis_tarihi', ''], ['eklenme_tarihi', ''], ['guncelleme_tarihi', '']])
tablo('Review', 'B', 185, [['review_id', 'pk'], ['kullanici_id', 'fk'], ['kitap_id', 'fk'], ['puan', ''], ['metin', ''], ['olusturma_tarihi', ''], ['guncelleme_tarihi', '']])
tablo('Review_Begeni', 'B', 350, [['kullanici_id', 'pkfk'], ['review_id', 'pkfk'], ['begeni_tarihi', '']])
tablo('Okuma_Listesi', 'B', 455, [['liste_id', 'pk'], ['kullanici_id', 'fk'], ['ad', ''], ['aciklama', ''], ['gizli', ''], ['olusturma_tarihi', '']])
tablo('Liste_Kitap', 'B', 605, [['liste_id', 'pkfk'], ['kitap_id', 'pkfk'], ['sira', 'u'], ['eklenme_tarihi', '']])

tablo('Kitap', 'C', 20, [['kitap_id', 'pk'], ['baslik', ''], ['isbn', 'u'], ['yayinevi_id', 'fk'], ['yayin_yili', ''], ['sayfa_sayisi', ''], ['dil', ''], ['aciklama', ''], ['ortalama_puan', ''], ['eklenme_tarihi', '']])
tablo('Kitap_Yazar', 'C', 240, [['kitap_id', 'pkfk'], ['yazar_id', 'pkfk'], ['sira', '']])
tablo('Kitap_Tur', 'C', 345, [['kitap_id', 'pkfk'], ['tur_id', 'pkfk']])
tablo('Olay_Kutusu', 'C', 455, [['olay_id', 'pk'], ['tur', ''], ['veri (jsonb)', ''], ['olusturma_tarihi', ''], ['gonderilme_tarihi', ''], ['deneme_sayisi', ''], ['son_hata', '']])

tablo('Yayinevi', 'D', 110, [['yayinevi_id', 'pk'], ['ad', 'u'], ['sehir', ''], ['web_sitesi', '']])
tablo('Yazar', 'D', 240, [['yazar_id', 'pk'], ['ad_soyad', ''], ['dogum_yili', ''], ['ulke', ''], ['biyografi', '']])
tablo('Tur', 'D', 380, [['tur_id', 'pk'], ['ad', 'u'], ['aciklama', '']])
tablo('Oneri_MV_Durum', 'D', 485, [['tek', 'pk'], ['yenilenme_tarihi', ''], ['sure_ms', '']])

const satirY = (t, c) => T[t].y + BASLIK + T[t].cols.findIndex(([n]) => n === c) * SATIR + SATIR / 2
const yuk = (t) => BASLIK + T[t].cols.length * SATIR

// [kaynak tablo, kaynak sütun, hedef tablo, hedef sütun, şerit x, çıkış kenarı]
// Kenar: 'L' kaynak sol, 'R' kaynak sağ. Hedefe şeridin bulunduğu taraftan girilir.
const fk = [
  ['Okuyucu', 'kullanici_id', 'Kullanici', 'kullanici_id', 52, 'L'],
  ['Yonetici', 'kullanici_id', 'Kullanici', 'kullanici_id', 44, 'L'],
  ['Takip', 'takip_eden_id', 'Okuyucu', 'kullanici_id', 36, 'L'],
  ['Takip', 'takip_edilen_id', 'Okuyucu', 'kullanici_id', 28, 'L'],
  ['Okuma_Hedefi', 'kullanici_id', 'Okuyucu', 'kullanici_id', 20, 'L'],
  ['Kullanici_Ilgi', 'kullanici_id', 'Okuyucu', 'kullanici_id', 12, 'L'],
  ['Okuma_Durumu', 'kullanici_id', 'Okuyucu', 'kullanici_id', 375, 'L'],
  ['Review', 'kullanici_id', 'Okuyucu', 'kullanici_id', 367, 'L'],
  ['Review_Begeni', 'kullanici_id', 'Okuyucu', 'kullanici_id', 359, 'L'],
  ['Okuma_Listesi', 'kullanici_id', 'Okuyucu', 'kullanici_id', 351, 'L'],
  ['Review_Begeni', 'review_id', 'Review', 'review_id', 600, 'R'],
  ['Liste_Kitap', 'liste_id', 'Okuma_Listesi', 'liste_id', 608, 'R'],
  ['Okuma_Durumu', 'kitap_id', 'Kitap', 'kitap_id', 640, 'R'],
  ['Review', 'kitap_id', 'Kitap', 'kitap_id', 648, 'R'],
  ['Liste_Kitap', 'kitap_id', 'Kitap', 'kitap_id', 656, 'R'],
  ['Kitap_Yazar', 'kitap_id', 'Kitap', 'kitap_id', 700, 'L'],
  ['Kitap_Tur', 'kitap_id', 'Kitap', 'kitap_id', 692, 'L'],
  ['Kitap', 'yayinevi_id', 'Yayinevi', 'yayinevi_id', 960, 'R'],
  ['Kitap_Yazar', 'yazar_id', 'Yazar', 'yazar_id', 968, 'R'],
  ['Kitap_Tur', 'tur_id', 'Tur', 'tur_id', 976, 'R'],
]

const renk = '#5b6b73'
let svg = []
for (const [st, sc, ht, hc, lane, kenar] of fk) {
  const ys = satirY(st, sc), yh = satirY(ht, hc)
  const xs = kenar === 'L' ? T[st].x : T[st].x + G
  const hedefSol = lane < T[ht].x
  const xh = hedefSol ? T[ht].x : T[ht].x + G
  svg.push(`<path d="M${xs} ${ys} H${lane} V${yh} H${xh}" fill="none" stroke="${renk}" stroke-width="1.2" marker-end="url(#ok)"/>`)
  svg.push(`<circle cx="${xs}" cy="${ys}" r="2.2" fill="${renk}"/>`)
}
// Kullanici_Ilgi.tur_id → Tur: şemanın altından dolaşan uzun bağlantı.
{
  const ys = satirY('Kullanici_Ilgi', 'tur_id'), yh = satirY('Tur', 'tur_id')
  const alt = 705, sag = 1255
  svg.push(`<path d="M${kol.A + G} ${ys} H${kol.A + G + 18} V${alt} H${sag} V${yh} H${kol.D + G}" fill="none" stroke="${renk}" stroke-width="1.2" stroke-dasharray="5 3" marker-end="url(#ok)"/>`)
  svg.push(`<circle cx="${kol.A + G}" cy="${ys}" r="2.2" fill="${renk}"/>`)
}

for (const t of Object.values(T)) {
  const teknik = ['Olay_Kutusu', 'Oneri_MV_Durum'].includes(t.ad)
  const h = yuk(t.ad)
  svg.push(`<g>`)
  svg.push(`<rect x="${t.x}" y="${t.y}" width="${G}" height="${h}" rx="4" fill="#fff" stroke="${teknik ? '#9aa5ab' : '#2c3e46'}" stroke-width="1.2" ${teknik ? 'stroke-dasharray="4 3"' : ''}/>`)
  svg.push(`<path d="M${t.x} ${t.y + 4} a4 4 0 0 1 4 -4 h${G - 8} a4 4 0 0 1 4 4 v${BASLIK - 4} h-${G} z" fill="${teknik ? '#e6eaec' : '#2c3e46'}"/>`)
  svg.push(`<text x="${t.x + 8}" y="${t.y + 15.5}" font-size="12" font-weight="700" fill="${teknik ? '#2c3e46' : '#fff'}">${t.ad}</text>`)
  t.cols.forEach(([n, tip], i) => {
    const y = t.y + BASLIK + i * SATIR
    if (i > 0) svg.push(`<line x1="${t.x}" x2="${t.x + G}" y1="${y}" y2="${y}" stroke="#eef1f2"/>`)
    const pk = tip.startsWith('pk')
    svg.push(`<text x="${t.x + 8}" y="${y + 12.5}" font-size="11" ${pk ? 'font-weight="700" text-decoration="underline"' : ''} fill="#1d2a30">${n}</text>`)
    const rozet = tip === 'pkfk' ? 'PK FK' : tip === 'pk' ? 'PK' : tip === 'fk' ? 'FK' : tip === 'u' ? 'UQ' : ''
    if (rozet) svg.push(`<text x="${t.x + G - 8}" y="${y + 12.5}" font-size="9" text-anchor="end" fill="${tip === 'u' ? '#8a6d1e' : '#5b6b73'}">${rozet}</text>`)
  })
  svg.push(`</g>`)
}

const W = 1270, H = 720
const cikti = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" font-family="Segoe UI, Arial, sans-serif">
<defs><marker id="ok" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0 0 L10 5 L0 10 z" fill="${renk}"/></marker></defs>
<rect width="${W}" height="${H}" fill="#fff"/>
${svg.join('\n')}
</svg>`
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'sema.svg'), cikti)
console.log('sema.svg yazıldı')
