import { createContext, useContext, useState, type ReactNode } from 'react'

export type Rol = 'okuyucu' | 'yonetici'
export type Kullanici = { kullaniciAdi: string; rol: Rol; token: string }

type AuthState = {
  kullanici: Kullanici | null
  girisYap: (k: Kullanici) => void
  cikisYap: () => void
}

const AuthContext = createContext<AuthState | null>(null)
const STORAGE_KEY = 'okuma-listem.kullanici'

// Gerçek giriş (JWT) #3 identity-gateway issue'sunda bağlanacak.
export function AuthProvider({ children }: { children: ReactNode }) {
  const [kullanici, setKullanici] = useState<Kullanici | null>(() => {
    const raw = localStorage.getItem(STORAGE_KEY)
    return raw ? (JSON.parse(raw) as Kullanici) : null
  })

  const girisYap = (k: Kullanici) => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(k))
    setKullanici(k)
  }
  const cikisYap = () => {
    localStorage.removeItem(STORAGE_KEY)
    setKullanici(null)
  }

  return <AuthContext.Provider value={{ kullanici, girisYap, cikisYap }}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth, AuthProvider içinde kullanılmalı')
  return ctx
}
