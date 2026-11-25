import { useState, type FormEvent } from 'react'
import { useAuth, type Rol } from '../auth/AuthContext'

// GEÇİCİ: gerçek kayıt/giriş #3'te identity-service'e bağlanacak.
// Şimdilik iki menüyü görmek için rol seçerek sahte oturum açar.
export default function GirisSayfasi() {
  const { girisYap } = useAuth()
  const [kullaniciAdi, setKullaniciAdi] = useState('')
  const [rol, setRol] = useState<Rol>('okuyucu')

  const gonder = (e: FormEvent) => {
    e.preventDefault()
    girisYap({ kullaniciAdi: kullaniciAdi || 'deneme', rol, token: '' })
  }

  return (
    <div className="giris">
      <form onSubmit={gonder} className="kart">
        <h1>Okuma Listem</h1>
        <p className="not">Geliştirme girişi: gerçek kimlik doğrulama #3 ile gelecek.</p>
        <label>
          Kullanıcı adı
          <input value={kullaniciAdi} onChange={(e) => setKullaniciAdi(e.target.value)} />
        </label>
        <label>
          Rol
          <select value={rol} onChange={(e) => setRol(e.target.value as Rol)}>
            <option value="okuyucu">Okuyucu</option>
            <option value="yonetici">Yönetici</option>
          </select>
        </label>
        <button type="submit">Giriş yap</button>
      </form>
    </div>
  )
}
