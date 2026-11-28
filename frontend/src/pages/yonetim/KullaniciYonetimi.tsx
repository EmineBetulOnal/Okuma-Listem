import '../../kimlik.css'
import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { useAuth, type Rol } from '../../auth/AuthContext'
import { identityApi, type KullaniciOzeti, type KullaniciSayfasi } from '../../api/identity'

const BOYUT = 20
const tarih = (s: string | null) => (s ? new Date(s).toLocaleDateString('tr-TR') : '—')

// Yönetici: kullanıcı ara (kullanıcı adı / e-posta / ad soyad, role göre süz) ve okuyucu hesabı sil.
export default function KullaniciYonetimi() {
  const { kullanici: ben } = useAuth()
  const [ara, setAra] = useState('')
  const [rol, setRol] = useState<Rol | ''>('')
  const [sorgu, setSorgu] = useState({ ara: '', rol: '' as Rol | '', sayfa: 1 })
  const [sonuc, setSonuc] = useState<KullaniciSayfasi | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  const yukle = useCallback(() => {
    setHata(null)
    identityApi
      .kullaniciAra({ ...sorgu, boyut: BOYUT })
      .then(setSonuc)
      .catch((e: Error) => setHata(e.message))
  }, [sorgu])

  useEffect(yukle, [yukle])

  const gonder = (e: FormEvent) => {
    e.preventDefault()
    setSorgu({ ara: ara.trim(), rol, sayfa: 1 })
  }

  const sil = async (k: KullaniciOzeti) => {
    if (!confirm(`"${k.kullaniciAdi}" hesabı ve tüm okuma kayıtları kalıcı olarak silinsin mi?`)) return
    try {
      await identityApi.kullaniciSil(k.kullaniciId)
      yukle()
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  const sayfaSayisi = sonuc ? Math.max(1, Math.ceil(sonuc.toplam / BOYUT)) : 1

  return (
    <section>
      <h2>Kullanıcı Yönetimi</h2>
      <form onSubmit={gonder} className="arac-cubugu">
        <input placeholder="Kullanıcı adı, e-posta veya ad soyad" value={ara} onChange={(e) => setAra(e.target.value)} />
        <select value={rol} onChange={(e) => setRol(e.target.value as Rol | '')}>
          <option value="">Tüm roller</option>
          <option value="okuyucu">Okuyucu</option>
          <option value="yonetici">Yönetici</option>
        </select>
        <button type="submit">Ara</button>
      </form>

      {hata && <p className="hata">{hata}</p>}
      {sonuc && (
        <>
          <p className="not">{sonuc.toplam} kullanıcı bulundu.</p>
          <table className="kimlik-tablo">
            <thead>
              <tr>
                <th>Kullanıcı adı</th>
                <th>Ad soyad</th>
                <th>E-posta</th>
                <th>Rol</th>
                <th>Kayıt</th>
                <th>Son giriş</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {sonuc.kayitlar.map((k) => (
                <tr key={k.kullaniciId}>
                  <td>{k.kullaniciAdi}</td>
                  <td>{k.adSoyad ?? '—'}</td>
                  <td>{k.eposta}</td>
                  <td>{k.rol === 'yonetici' ? 'Yönetici' : 'Okuyucu'}</td>
                  <td>{tarih(k.kayitTarihi)}</td>
                  <td>{tarih(k.sonGiris)}</td>
                  <td>
                    {k.rol === 'okuyucu' && k.kullaniciId !== ben?.kullaniciId && (
                      <button className="tehlike" onClick={() => sil(k)}>
                        Sil
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {sayfaSayisi > 1 && (
            <div className="sayfalama">
              <button disabled={sorgu.sayfa <= 1} onClick={() => setSorgu({ ...sorgu, sayfa: sorgu.sayfa - 1 })}>
                ‹ Önceki
              </button>
              <span>
                {sorgu.sayfa} / {sayfaSayisi}
              </span>
              <button
                disabled={sorgu.sayfa >= sayfaSayisi}
                onClick={() => setSorgu({ ...sorgu, sayfa: sorgu.sayfa + 1 })}
              >
                Sonraki ›
              </button>
            </div>
          )}
        </>
      )}
    </section>
  )
}
