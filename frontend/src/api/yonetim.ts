// reading-service yönetici uç noktaları (#13): Review Moderasyonu.
import { api } from './client'

export type ModerasyonReview = {
  reviewId: number
  kitapId: number
  baslik: string
  kullaniciAdi: string
  puan: number
  metin: string | null
  olusturmaTarihi: string
  guncellemeTarihi: string
  begeniSayisi: number
}

export type ModerasyonSayfasi = {
  toplam: number
  sayfa: number
  sayfaBoyutu: number
  reviewlar: ModerasyonReview[]
}

export const moderasyonReviewlari = (filtre: { ara?: string; puan?: number; sayfa?: number }) => {
  const q = new URLSearchParams()
  if (filtre.ara) q.set('ara', filtre.ara)
  if (filtre.puan) q.set('puan', String(filtre.puan))
  if (filtre.sayfa) q.set('sayfa', String(filtre.sayfa))
  return api<ModerasyonSayfasi>(`/reading/yonetim/reviewlar?${q}`)
}

export const moderasyonlaSil = (reviewId: number) =>
  api<{ kitapId: number; silinenBegeni: number; ortalamaPuan: number | null }>(
    `/reading/yonetim/reviewlar/${reviewId}`,
    { method: 'DELETE' },
  )
