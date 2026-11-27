// reading-service (#12) istemcisi: Kütüphanem, review'lar, okuma listeleri.
import { api } from './client'

export type Durum = 'TBR' | 'okunuyor' | 'bitirildi' | 'DNF'
export const durumlar: Durum[] = ['TBR', 'okunuyor', 'bitirildi', 'DNF']
export const durumEtiketi: Record<Durum, string> = {
  TBR: 'Okunacak',
  okunuyor: 'Okunuyor',
  bitirildi: 'Bitirildi',
  DNF: 'Yarım bıraktım',
}

export type RafKaydi = {
  kitapId: number
  baslik: string
  durum: Durum
  baslamaTarihi: string | null
  bitisTarihi: string | null
  eklenmeTarihi: string
  guncellemeTarihi: string
  benimPuanim: number | null
  ortalamaPuan: number | null
}

export type Review = {
  reviewId: number
  kitapId: number
  baslik: string
  kullaniciAdi: string
  puan: number
  metin: string | null
  olusturmaTarihi: string
  guncellemeTarihi: string
  begeniSayisi: number
  benBegendim: boolean
  benim: boolean
}

export type ListeOzet = {
  listeId: number
  ad: string
  aciklama: string | null
  gizli: boolean
  olusturmaTarihi: string
  kitapSayisi: number
  sahipKullaniciAdi: string
  benim: boolean
}

export type ListeKitabi = {
  kitapId: number
  baslik: string
  sira: number
  eklenmeTarihi: string
  ortalamaPuan: number | null
}

export type ListeIstegi = { ad: string; aciklama: string | null; gizli: boolean }

const json = (method: string, body?: unknown): RequestInit => ({
  method,
  body: body === undefined ? undefined : JSON.stringify(body),
})

// --- Kütüphanem ---------------------------------------------------------------
export const rafim = (durum?: Durum) =>
  api<RafKaydi[]>(`/reading/kutuphanem${durum ? `?durum=${durum}` : ''}`)
export const rafOzeti = () => api<Record<Durum, number>>('/reading/kutuphanem/ozet')
export const rafKaydi = (kitapId: number) => api<RafKaydi>(`/reading/kutuphanem/${kitapId}`)
export const rafaKoy = (kitapId: number, durum: Durum, tarihler: { baslamaTarihi?: string; bitisTarihi?: string } = {}) =>
  api<RafKaydi>(`/reading/kutuphanem/${kitapId}`, json('PUT', { durum, ...tarihler }))
export const raftanCikar = (kitapId: number) => api<void>(`/reading/kutuphanem/${kitapId}`, json('DELETE'))

// --- Review -------------------------------------------------------------------
export const reviewlarim = () => api<Review[]>('/reading/reviewlarim')
export const kitapReviewlari = (kitapId: number, sayfa = 1) =>
  api<Review[]>(`/reading/kitaplar/${kitapId}/reviewlar?sayfa=${sayfa}`)
export const benimReviewum = (kitapId: number) => api<Review>(`/reading/kitaplar/${kitapId}/review`)
export const reviewKaydet = (kitapId: number, puan: number, metin: string | null) =>
  api<Review>(`/reading/kitaplar/${kitapId}/review`, json('PUT', { puan, metin }))
export const reviewSil = (kitapId: number) => api<void>(`/reading/kitaplar/${kitapId}/review`, json('DELETE'))
// Kitabı bitir ve değerlendir (#13): raf → bitirildi + review + ortalama puan tek transaction'da.
export const bitirVeDegerlendir = (kitapId: number, puan: number, metin: string | null, bitisTarihi?: string) =>
  api<{ raf: RafKaydi; review: Review }>(
    `/reading/kitaplar/${kitapId}/bitir`,
    json('POST', { puan, metin, bitisTarihi: bitisTarihi || null }),
  )
export const begen = (reviewId: number, begeniyor: boolean) =>
  api<{ begeniSayisi: number; benBegendim: boolean }>(
    `/reading/reviewlar/${reviewId}/begeni`,
    json(begeniyor ? 'PUT' : 'DELETE'),
  )

// --- Okuma listeleri ----------------------------------------------------------
export const listelerim = () => api<ListeOzet[]>('/reading/listelerim')
export const listeOlustur = (istek: ListeIstegi) => api<ListeOzet>('/reading/listelerim', json('POST', istek))
export const liste = (listeId: number) =>
  api<{ liste: ListeOzet; kitaplar: ListeKitabi[] }>(`/reading/listeler/${listeId}`)
export const listeGuncelle = (listeId: number, istek: ListeIstegi) =>
  api<ListeOzet>(`/reading/listeler/${listeId}`, json('PUT', istek))
export const listeSil = (listeId: number) => api<void>(`/reading/listeler/${listeId}`, json('DELETE'))
// sira verilmezse sona eklenir. Kitap rafta yoksa "Okunacak" (TBR) olarak rafa da eklenir (#13).
export const listeyeEkle = (listeId: number, kitapId: number, sira?: number) =>
  api<{ sira: number; rafaEklendi: boolean }>(
    `/reading/listeler/${listeId}/kitaplar`,
    json('POST', { kitapId, sira: sira ?? null }),
  )
export const listedenCikar = (listeId: number, kitapId: number) =>
  api<void>(`/reading/listeler/${listeId}/kitaplar/${kitapId}`, json('DELETE'))
export const listeyiSirala = (listeId: number, kitapIdler: number[]) =>
  api<void>(`/reading/listeler/${listeId}/sira`, json('PUT', { kitapIdler }))

// --- Öneriler (#14) -----------------------------------------------------------
export type Oneri = {
  kitapId: number
  baslik: string
  skor: number
  onerenOkurSayisi: number
  ortalamaPuan: number | null
}
export type OneriYaniti = {
  kaynak: 'mv' | 'canli'
  yenilenmeTarihi: string | null
  ilgiTuruVar: boolean
  oneriler: Oneri[]
}
// canli=true: materialized view yerine view'dan anlık hesaplanır (en son okumalar dahil).
export const onerilerim = (canli = false, limit = 20) =>
  api<OneriYaniti>(`/reading/onerilerim?limit=${limit}${canli ? '&canli=true' : ''}`)

// --- Biçimlendirme ------------------------------------------------------------
export const tarih = (s: string | null) => (s ? new Date(s).toLocaleDateString('tr-TR') : '—')
export const yildiz = (puan: number) => '★'.repeat(puan) + '☆'.repeat(5 - puan)
