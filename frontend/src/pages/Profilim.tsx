import '../kimlik.css'
import { useEffect, useState, type FormEvent } from 'react'
import { useAuth } from '../auth/AuthContext'
import { identityApi, type Profil } from '../api/identity'

const tarih = (s: string | null) => (s ? new Date(s).toLocaleString('tr-TR') : '—')

export default function Profilim() {
  const [profil, setProfil] = useState<Profil | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    identityApi.profil().then(setProfil).catch((e: Error) => setHata(e.message))
  }, [])

  if (hata) return <p className="hata">{hata}</p>
  if (!profil) return <p className="not">Yükleniyor…</p>

  return (
    <section className="sayfa-dar">
      <h2>Profilim</h2>
      <p className="not">
        {profil.rol === 'yonetici' ? 'Yönetici' : 'Okuyucu'} · Kayıt: {tarih(profil.kayitTarihi)} · Son giriş:{' '}
        {tarih(profil.sonGiris)}
      </p>
      <ProfilFormu profil={profil} onKaydedildi={setProfil} />
      <SifreFormu />
    </section>
  )
}

function ProfilFormu({ profil, onKaydedildi }: { profil: Profil; onKaydedildi: (p: Profil) => void }) {
  const { kullaniciAdiGuncelle } = useAuth()
  const okuyucu = profil.rol === 'okuyucu'
  const [form, setForm] = useState({
    kullaniciAdi: profil.kullaniciAdi,
    eposta: profil.eposta,
    adSoyad: profil.adSoyad ?? '',
    biyografi: profil.biyografi ?? '',
    profilGizli: profil.profilGizli ?? false,
  })
  const [mesaj, setMesaj] = useState<{ tur: 'ok' | 'hata'; metin: string } | null>(null)

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    setMesaj(null)
    try {
      const yeni = await identityApi.profilGuncelle(
        okuyucu ? form : { kullaniciAdi: form.kullaniciAdi, eposta: form.eposta, adSoyad: form.adSoyad },
      )
      onKaydedildi(yeni)
      kullaniciAdiGuncelle(yeni.kullaniciAdi)
      setMesaj({ tur: 'ok', metin: 'Profil kaydedildi.' })
    } catch (err) {
      setMesaj({ tur: 'hata', metin: (err as Error).message })
    }
  }

  return (
    <form onSubmit={gonder} className="kart genis">
      <h3>Profil bilgileri</h3>
      <label>
        Kullanıcı adı
        <input value={form.kullaniciAdi} onChange={(e) => setForm({ ...form, kullaniciAdi: e.target.value })}
               required minLength={3} maxLength={30} pattern="[A-Za-z0-9_.]+" />
      </label>
      <label>
        E-posta
        <input type="email" value={form.eposta} onChange={(e) => setForm({ ...form, eposta: e.target.value })} required />
      </label>
      <label>
        Ad soyad
        <input value={form.adSoyad} onChange={(e) => setForm({ ...form, adSoyad: e.target.value })} maxLength={100} />
      </label>
      {okuyucu && (
        <>
          <label>
            Biyografi
            <textarea rows={4} value={form.biyografi} maxLength={1000}
                      onChange={(e) => setForm({ ...form, biyografi: e.target.value })} />
          </label>
          <label className="satir">
            <input type="checkbox" checked={form.profilGizli}
                   onChange={(e) => setForm({ ...form, profilGizli: e.target.checked })} />
            Profilimi gizle (raflarım ve istatistiklerim yalnızca bana görünsün)
          </label>
        </>
      )}
      {mesaj && <p className={mesaj.tur === 'ok' ? 'basari' : 'hata'}>{mesaj.metin}</p>}
      <button type="submit">Kaydet</button>
    </form>
  )
}

function SifreFormu() {
  const [form, setForm] = useState({ mevcut: '', yeni: '', tekrar: '' })
  const [mesaj, setMesaj] = useState<{ tur: 'ok' | 'hata'; metin: string } | null>(null)

  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    setMesaj(null)
    if (form.yeni !== form.tekrar) {
      setMesaj({ tur: 'hata', metin: 'Yeni şifreler eşleşmiyor.' })
      return
    }
    try {
      await identityApi.sifreDegistir(form.mevcut, form.yeni)
      setForm({ mevcut: '', yeni: '', tekrar: '' })
      setMesaj({ tur: 'ok', metin: 'Şifre değiştirildi.' })
    } catch (err) {
      setMesaj({ tur: 'hata', metin: (err as Error).message })
    }
  }

  return (
    <form onSubmit={gonder} className="kart genis">
      <h3>Şifre değiştir</h3>
      <label>
        Mevcut şifre
        <input type="password" value={form.mevcut} autoComplete="current-password" required
               onChange={(e) => setForm({ ...form, mevcut: e.target.value })} />
      </label>
      <label>
        Yeni şifre <span className="not">(en az 8 karakter)</span>
        <input type="password" value={form.yeni} autoComplete="new-password" required minLength={8}
               onChange={(e) => setForm({ ...form, yeni: e.target.value })} />
      </label>
      <label>
        Yeni şifre (tekrar)
        <input type="password" value={form.tekrar} autoComplete="new-password" required minLength={8}
               onChange={(e) => setForm({ ...form, tekrar: e.target.value })} />
      </label>
      {mesaj && <p className={mesaj.tur === 'ok' ? 'basari' : 'hata'}>{mesaj.metin}</p>}
      <button type="submit">Şifreyi değiştir</button>
    </form>
  )
}
