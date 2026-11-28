// catalog-service (#9): Kitap Ara, Kitap Detayı, Katalog Yönetimi.
import { api } from './client'

export type Sayfa<T> = { toplam: number; sayfaNo: number; boyut: number; kayitlar: T[] }

export type KitapOzeti = {
  kitapId: number
  baslik: string
  isbn: string | null
  yayinYili: number | null
  sayfaSayisi: number | null
  yayinevi: string | null
  yazarlar: string[]
  turler: string[]
  ortalamaPuan: number | null
  reviewSayisi: number
  okurSayisi: number
}

export type Secenek = { id: number; ad: string; kitapSayisi: number }
export type YazarSecenek = { yazarId: number; adSoyad: string }

export type KitapDetayi = {
  kitapId: number
  baslik: string
  isbn: string | null
  yayinYili: number | null
  sayfaSayisi: number | null
  dil: string
  aciklama: string | null
  ortalamaPuan: number | null
  eklenmeTarihi: string
  yayineviId: number | null
  yayinevi: string | null
  yazarlar: YazarSecenek[]
  turler: Secenek[]
  istatistik: {
    suAnOkuyan: number
    okunacak: number
    bitiren: number
    yarimBirakan: number
    reviewSayisi: number
    puanDagilimi: number[]
  }
  suAnOkuyanlar: string[]
  oneCikanReviewlar: {
    reviewId: number
    kullaniciAdi: string
    puan: number
    metin: string | null
    olusturmaTarihi: string
    begeniSayisi: number
  }[]
}

export type Siralama = 'baslik' | 'puan' | 'populer' | 'yeni'
export const siralamaEtiketi: Record<Siralama, string> = {
  baslik: 'Başlık (A–Z)',
  populer: 'En çok okunan',
  puan: 'En yüksek puan',
  yeni: 'En yeni baskı',
}

export type AramaFiltresi = {
  ara?: string
  yazar?: string
  turId?: number
  yayineviId?: number
  enAzPuan?: number
  siralama?: Siralama
  sayfa?: number
  boyut?: number
}

const sorgu = (f: Record<string, string | number | undefined>) => {
  const q = new URLSearchParams()
  for (const [k, v] of Object.entries(f)) if (v !== undefined && v !== '') q.set(k, String(v))
  return q.toString()
}

const json = (method: string, body?: unknown): RequestInit => ({
  method,
  ...(body === undefined ? {} : { body: JSON.stringify(body) }),
})

export const kitapAra = (f: AramaFiltresi) => api<Sayfa<KitapOzeti>>(`/catalog/kitaplar?${sorgu(f)}`)
export const kitapDetayi = (id: number) => api<KitapDetayi>(`/catalog/kitaplar/${id}`)
export const turler = () => api<Secenek[]>('/catalog/turler')
export const yayinevleri = () => api<Secenek[]>('/catalog/yayinevleri')
export const yazarAra = (ara: string) => api<YazarSecenek[]>(`/catalog/yazarlar?${sorgu({ ara })}`)

// ---- Yönetim -------------------------------------------------------------------------------
export type KitapIstegi = {
  baslik: string
  isbn: string | null
  yayineviId: number | null
  yayinYili: number | null
  sayfaSayisi: number | null
  dil: string | null
  aciklama: string | null
  yazarIdler: number[]
  turIdler: number[]
}
export type YazarSatiri = {
  yazarId: number
  adSoyad: string
  dogumYili: number | null
  ulke: string | null
  biyografi: string | null
  kitapSayisi: number
}
export type YazarIstegi = Omit<YazarSatiri, 'yazarId' | 'kitapSayisi'>
export type TurSatiri = { turId: number; ad: string; aciklama: string | null; kitapSayisi: number; ilgilenenSayisi: number }
export type TurIstegi = Pick<TurSatiri, 'ad' | 'aciklama'>
export type YayineviSatiri = { yayineviId: number; ad: string; sehir: string | null; webSitesi: string | null; kitapSayisi: number }
export type YayineviIstegi = Omit<YayineviSatiri, 'yayineviId' | 'kitapSayisi'>

const Y = '/catalog/yonetim'
export const yonetim = {
  kitapEkle: (i: KitapIstegi) => api<{ kitapId: number }>(`${Y}/kitaplar`, json('POST', i)),
  kitapGuncelle: (id: number, i: KitapIstegi) => api<void>(`${Y}/kitaplar/${id}`, json('PUT', i)),
  kitapSil: (id: number) => api<{ silinen: number; cikarilanListe: number }>(`${Y}/kitaplar/${id}`, json('DELETE')),

  yazarlar: (ara: string, sayfa: number) => api<Sayfa<YazarSatiri>>(`${Y}/yazarlar?${sorgu({ ara, sayfa })}`),
  yazarEkle: (i: YazarIstegi) => api<{ yazarId: number }>(`${Y}/yazarlar`, json('POST', i)),
  yazarGuncelle: (id: number, i: YazarIstegi) => api<void>(`${Y}/yazarlar/${id}`, json('PUT', i)),
  yazarSil: (id: number) => api<void>(`${Y}/yazarlar/${id}`, json('DELETE')),

  turler: () => api<TurSatiri[]>(`${Y}/turler`),
  turEkle: (i: TurIstegi) => api<{ turId: number }>(`${Y}/turler`, json('POST', i)),
  turGuncelle: (id: number, i: TurIstegi) => api<void>(`${Y}/turler/${id}`, json('PUT', i)),
  turSil: (id: number) => api<{ silinen: number; silinenIlgi: number }>(`${Y}/turler/${id}`, json('DELETE')),

  yayinevleri: () => api<YayineviSatiri[]>(`${Y}/yayinevleri`),
  yayineviEkle: (i: YayineviIstegi) => api<{ yayineviId: number }>(`${Y}/yayinevleri`, json('POST', i)),
  yayineviGuncelle: (id: number, i: YayineviIstegi) => api<void>(`${Y}/yayinevleri/${id}`, json('PUT', i)),
  yayineviSil: (id: number) =>
    api<{ silinen: number; yayinevisizKalanKitap: number }>(`${Y}/yayinevleri/${id}`, json('DELETE')),
}

export const puanYazi = (p: number | null) => (p == null ? 'puan yok' : p.toFixed(2).replace('.', ','))
