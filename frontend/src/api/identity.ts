import { api } from './client'
import type { Rol } from '../auth/AuthContext'

// identity-service (#3) uç noktaları: /api/identity/...

export type GirisYaniti = {
  token: string
  gecerlilikSonu: string
  kullaniciId: number
  kullaniciAdi: string
  rol: Rol
}

export type Profil = {
  kullaniciId: number
  kullaniciAdi: string
  eposta: string
  adSoyad: string | null
  rol: Rol
  kayitTarihi: string
  sonGiris: string | null
  biyografi: string | null // yalnızca okuyucu
  profilGizli: boolean | null // yalnızca okuyucu
}

export type KullaniciOzeti = Omit<Profil, 'biyografi' | 'profilGizli'>
export type KullaniciSayfasi = { toplam: number; sayfa: number; boyut: number; kayitlar: KullaniciOzeti[] }

const json = (method: string, body: unknown): RequestInit => ({ method, body: JSON.stringify(body) })

export const identityApi = {
  kayit: (k: { kullaniciAdi: string; eposta: string; sifre: string; adSoyad?: string }) =>
    api<GirisYaniti>('/identity/kayit', json('POST', k)),

  giris: (kullaniciAdi: string, sifre: string) =>
    api<GirisYaniti>('/identity/giris', json('POST', { kullaniciAdi, sifre })),

  profil: () => api<Profil>('/identity/ben'),

  profilGuncelle: (p: {
    kullaniciAdi: string
    eposta: string
    adSoyad: string
    biyografi?: string
    profilGizli?: boolean
  }) => api<Profil>('/identity/ben', json('PUT', p)),

  sifreDegistir: (mevcutSifre: string, yeniSifre: string) =>
    api<void>('/identity/ben/sifre', json('PUT', { mevcutSifre, yeniSifre })),

  kullaniciAra: (q: { ara?: string; rol?: Rol | ''; sayfa?: number; boyut?: number }) => {
    const p = new URLSearchParams()
    if (q.ara) p.set('ara', q.ara)
    if (q.rol) p.set('rol', q.rol)
    p.set('sayfa', String(q.sayfa ?? 1))
    p.set('boyut', String(q.boyut ?? 20))
    return api<KullaniciSayfasi>(`/identity/yonetim/kullanicilar?${p}`)
  },

  kullaniciSil: (id: number) => api<void>(`/identity/yonetim/kullanicilar/${id}`, { method: 'DELETE' }),
}
