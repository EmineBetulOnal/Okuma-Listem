import '../kimlik.css'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { identityApi } from '../api/identity'

export default function GirisSayfasi() {
  const { girisYap } = useAuth()
  const [kullaniciAdi, setKullaniciAdi] = useState('')
  const [sifre, setSifre] = useState('')
  const [hata, setHata] = useState<string | null>(null)
  const [bekliyor, setBekliyor] = useState(false)

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    setHata(null)
    setBekliyor(true)
    try {
      girisYap(await identityApi.giris(kullaniciAdi, sifre))
    } catch (err) {
      setHata((err as Error).message)
      setBekliyor(false)
    }
  }

  return (
    <div className="giris">
      <form onSubmit={gonder} className="kart">
        <h1>Okuma Listem</h1>
        <label>
          Kullanıcı adı veya e-posta
          <input value={kullaniciAdi} onChange={(e) => setKullaniciAdi(e.target.value)} autoComplete="username" required />
        </label>
        <label>
          Şifre
          <input type="password" value={sifre} onChange={(e) => setSifre(e.target.value)} autoComplete="current-password" required />
        </label>
        {hata && <p className="hata">{hata}</p>}
        <button type="submit" disabled={bekliyor}>
          {bekliyor ? 'Giriş yapılıyor…' : 'Giriş yap'}
        </button>
        <p className="not">
          Hesabınız yok mu? <Link to="/kayit">Kayıt olun</Link>
        </p>
      </form>
    </div>
  )
}
