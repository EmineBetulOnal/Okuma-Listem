// social-service (#4) istemcisi: takip, kullanıcı arama, ilgi türleri, akış, profil istatistikleri.
import { api } from './client'
import type { Durum } from './reading'

export type KullaniciKarti = {
  kullaniciId: number
  kullaniciAdi: string
  adSoyad: string | null
  takipciSayisi: number
  takipEdiyorum: boolean
  beniTakipEdiyor: boolean
}

export type KullaniciSayfasi = { toplam: number; sayfa: number; boyut: number; kayitlar: KullaniciKarti[] }

export type Tur = { turId: number; ad: string; aciklama: string | null; secili: boolean }

export type AkisOgesi = {
  tur: 'durum' | 'review'
  tarih: string
  kullaniciId: number
  kullaniciAdi: string
  kitapId: number
  baslik: string
  durum: Durum | null
  reviewId: number | null
  puan: number | null
  metin: string | null
}

export type OkumaHedefi = { yil: number; hedefKitap: number | null; hedefSayfa: number | null }

export type Istatistikler = {
  yil: number
  raflar: Record<Durum, number>
  reviewSayisi: number
  ortalamaPuan: number | null
  yildaBitirilen: number
  yildaOkunanSayfa: number
  hedef: OkumaHedefi | null
  enCokOkunanTurler: { ad: string; sayi: number }[]
}

export type KullaniciProfili = {
  kullaniciId: number
  kullaniciAdi: string
  adSoyad: string | null
  biyografi: string | null
  kayitTarihi: string
  profilGizli: boolean
  benim: boolean
  takipEdiyorum: boolean
  beniTakipEdiyor: boolean
  takipciSayisi: number
  takipEdilenSayisi: number
  ilgiTurleri: string[]
  istatistikler: Istatistikler | null // gizli profil ve sahibi değilsem null
}

const json = (method: string, body?: unknown): RequestInit => ({
  method,
  body: body === undefined ? undefined : JSON.stringify(body),
})

export const kullaniciAra = (ara: string, sayfa = 1) =>
  api<KullaniciSayfasi>(`/social/kullanicilar?ara=${encodeURIComponent(ara)}&sayfa=${sayfa}`)
export const kullaniciProfili = (id: number, yil?: number) =>
  api<KullaniciProfili>(`/social/kullanicilar/${id}${yil ? `?yil=${yil}` : ''}`)

export const takipEt = (id: number) => api<{ degisti: boolean }>(`/social/takip/${id}`, json('PUT'))
export const takibiBirak = (id: number) => api<{ degisti: boolean }>(`/social/takip/${id}`, json('DELETE'))
export const takipcilerim = () => api<KullaniciKarti[]>('/social/ben/takipciler')
export const takipEttiklerim = () => api<KullaniciKarti[]>('/social/ben/takip-edilenler')

export const turler = () => api<Tur[]>('/social/turler')
export const ilgiEkle = (turId: number) => api<{ degisti: boolean }>(`/social/ilgilerim/${turId}`, json('PUT'))
export const ilgiCikar = (turId: number) => api<{ degisti: boolean }>(`/social/ilgilerim/${turId}`, json('DELETE'))

// once: bir önceki sayfanın son öğesinin tarihi (sonraki sayfa).
export const akis = (once?: string, limit = 30) =>
  api<AkisOgesi[]>(`/social/akis?limit=${limit}${once ? `&once=${encodeURIComponent(once)}` : ''}`)

export const hedefKoy = (yil: number, hedefKitap: number | null, hedefSayfa: number | null) =>
  api<void>(`/social/hedefler/${yil}`, json('PUT', { hedefKitap, hedefSayfa }))
export const hedefSil = (yil: number) => api<void>(`/social/hedefler/${yil}`, json('DELETE'))
