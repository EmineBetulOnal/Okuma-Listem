import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from 'react'
import { OTURUM_DUSTU } from '../api/client'
import type { GirisYaniti } from '../api/identity'

export type Rol = 'okuyucu' | 'yonetici'
export type Kullanici = {
  kullaniciId: number
  kullaniciAdi: string
  rol: Rol
  token: string
  gecerlilikSonu: string
}

type AuthState = {
  kullanici: Kullanici | null
  girisYap: (yanit: GirisYaniti) => void
  cikisYap: () => void
  /** Profilde kullanıcı adı değişince kenar çubuğundaki adı günceller. */
  kullaniciAdiGuncelle: (kullaniciAdi: string) => void
}

const AuthContext = createContext<AuthState | null>(null)
const STORAGE_KEY = 'okuma-listem.kullanici'

function kayitliOturum(): Kullanici | null {
  const raw = localStorage.getItem(STORAGE_KEY)
  if (!raw) return null
  const k = JSON.parse(raw) as Partial<Kullanici>
  // Eski geçici girişten kalan (token'sız) veya süresi dolmuş oturum geçersizdir.
  if (!k.token || !k.gecerlilikSonu || new Date(k.gecerlilikSonu) <= new Date()) {
    localStorage.removeItem(STORAGE_KEY)
    return null
  }
  return k as Kullanici
}

// Oturum: identity-service'in verdiği JWT localStorage'da tutulur; api() her isteğe ekler.
export function AuthProvider({ children }: { children: ReactNode }) {
  const [kullanici, setKullanici] = useState<Kullanici | null>(kayitliOturum)

  const kaydet = (k: Kullanici | null) => {
    if (k) localStorage.setItem(STORAGE_KEY, JSON.stringify(k))
    else localStorage.removeItem(STORAGE_KEY)
    setKullanici(k)
  }

  const girisYap = (y: GirisYaniti) =>
    kaydet({
      kullaniciId: y.kullaniciId,
      kullaniciAdi: y.kullaniciAdi,
      rol: y.rol,
      token: y.token,
      gecerlilikSonu: y.gecerlilikSonu,
    })
  const cikisYap = useCallback(() => kaydet(null), [])
  const kullaniciAdiGuncelle = (kullaniciAdi: string) => kullanici && kaydet({ ...kullanici, kullaniciAdi })

  // Sunucu 401 döndürürse (süre doldu, hesap silindi) ya da süre dolunca oturumu kapat.
  useEffect(() => {
    window.addEventListener(OTURUM_DUSTU, cikisYap)
    return () => window.removeEventListener(OTURUM_DUSTU, cikisYap)
  }, [cikisYap])

  useEffect(() => {
    if (!kullanici) return
    const kalan = new Date(kullanici.gecerlilikSonu).getTime() - Date.now()
    const t = setTimeout(cikisYap, Math.max(kalan, 0))
    return () => clearTimeout(t)
  }, [kullanici, cikisYap])

  return (
    <AuthContext.Provider value={{ kullanici, girisYap, cikisYap, kullaniciAdiGuncelle }}>
      {children}
    </AuthContext.Provider>
  )
}

export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth, AuthProvider içinde kullanılmalı')
  return ctx
}
