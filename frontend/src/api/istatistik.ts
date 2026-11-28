// catalog-service (#10): Yönetici › İstatistik Raporları.
import { api } from './client'

export type Ozet = {
  kitap: number
  okuyucu: number
  rafKaydi: number
  okunuyor: number
  bitirilen: number
  yarimBirakilan: number
  review: number
  dnfOrani: number | null
}
export type PopulerKitap = {
  kitapId: number
  baslik: string
  yazarlar: string | null
  okurSayisi: number
  okuyan: number
  bitiren: number
  yarimBirakan: number
  ortalamaPuan: number | null
}
export type DnfKitap = {
  kitapId: number
  baslik: string
  yazarlar: string | null
  baslayan: number
  yarimBirakan: number
  dnfOrani: number
  ortalamaPuan: number | null
}
export type TurOkuma = {
  turId: number
  ad: string
  kitapSayisi: number
  okurSayisi: number
  rafKaydi: number
  bitirilen: number
  yarimBirakilan: number
  dnfOrani: number | null
  ortalamaPuan: number | null
  ilgilenenOkur: number
}
export type AktifOkur = {
  kullaniciId: number
  kullaniciAdi: string
  adSoyad: string | null
  bitirilen: number
  okunanSayfa: number
  review: number
  aldigiBegeni: number
  sonGiris: string | null
}

const I = '/catalog/yonetim/istatistik'
const q = (p: Record<string, number | undefined>) =>
  new URLSearchParams(Object.entries(p).filter(([, v]) => v !== undefined).map(([k, v]) => [k, String(v)])).toString()

export const istatistik = {
  ozet: () => api<Ozet>(`${I}/ozet`),
  populer: (gun?: number, limit = 10) => api<PopulerKitap[]>(`${I}/populer-kitaplar?${q({ gun, limit })}`),
  dnf: (gun?: number, limit = 10, enAz = 20) => api<DnfKitap[]>(`${I}/dnf-oranlari?${q({ gun, limit, enAz })}`),
  turler: (gun?: number) => api<TurOkuma[]>(`${I}/turler?${q({ gun })}`),
  aktifOkurlar: (gun?: number, limit = 10) => api<AktifOkur[]>(`${I}/aktif-okurlar?${q({ gun, limit })}`),
}
