import '../kimlik.css'
import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { identityApi } from '../api/identity'

// Kayıt yalnızca okuyucu hesabı açar; başarılı kayıttan sonra doğrudan giriş yapılmış olur.
export default function KayitSayfasi() {
  const { girisYap } = useAuth()
  const [form, setForm] = useState({ kullaniciAdi: '', eposta: '', adSoyad: '', sifre: '', sifreTekrar: '' })
  const [hata, setHata] = useState<string | null>(null)
  const [bekliyor, setBekliyor] = useState(false)

  const alan = (ad: keyof typeof form) => ({
    value: form[ad],
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [ad]: e.target.value }),
  })

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    setHata(null)
    if (form.sifre !== form.sifreTekrar) {
      setHata('Şifreler eşleşmiyor.')
      return
    }
    setBekliyor(true)
    try {
      const { sifreTekrar: _, ...istek } = form
      girisYap(await identityApi.kayit(istek))
    } catch (err) {
      setHata((err as Error).message)
      setBekliyor(false)
    }
  }

  return (
    <div className="giris">
      <form onSubmit={gonder} className="kart">
        <h1>Kayıt ol</h1>
        <label>
          Kullanıcı adı
          <input {...alan('kullaniciAdi')} autoComplete="username" required minLength={3} maxLength={30}
                 pattern="[A-Za-z0-9_.]+" title="Harf, rakam, nokta ve alt çizgi" />
        </label>
        <label>
          E-posta
          <input type="email" {...alan('eposta')} autoComplete="email" required />
        </label>
        <label>
          Ad soyad <span className="not">(isteğe bağlı)</span>
          <input {...alan('adSoyad')} autoComplete="name" maxLength={100} />
        </label>
        <label>
          Şifre <span className="not">(en az 8 karakter)</span>
          <input type="password" {...alan('sifre')} autoComplete="new-password" required minLength={8} />
        </label>
        <label>
          Şifre (tekrar)
          <input type="password" {...alan('sifreTekrar')} autoComplete="new-password" required minLength={8} />
        </label>
        {hata && <p className="hata">{hata}</p>}
        <button type="submit" disabled={bekliyor}>
          {bekliyor ? 'Kaydediliyor…' : 'Kayıt ol'}
        </button>
        <p className="not">
          Zaten hesabınız var mı? <Link to="/giris">Giriş yapın</Link>
        </p>
      </form>
    </div>
  )
}
