import '../../sosyal.css'
import { useEffect, useState } from 'react'
import { useParams } from 'react-router-dom'
import { tarih } from '../../api/reading'
import { kullaniciProfili, type KullaniciProfili } from '../../api/social'
import IstatistikKarti from '../../components/IstatistikKarti'
import TakipButonu from '../../components/TakipButonu'

// Başka bir okurun profili (#4): biyografi, ilgi türleri, takip et/bırak, istatistikler.
// Profil gizliyse istatistikler yalnızca sahibine görünür (okuyucu.profil_gizli).
export default function KullaniciProfil() {
  const id = Number(useParams().id)
  const [profil, setProfil] = useState<KullaniciProfili | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    setProfil(null)
    setHata(null)
    kullaniciProfili(id).then(setProfil).catch((e: Error) => setHata(e.message))
  }, [id])

  if (hata) return <p className="hata">{hata}</p>
  if (!profil) return <p className="not">Yükleniyor…</p>

  return (
    <section>
      <div className="satir">
        <h2 style={{ margin: 0 }}>{profil.kullaniciAdi}</h2>
        {profil.adSoyad && <span className="not">{profil.adSoyad}</span>}
        {profil.beniTakipEdiyor && <span className="etiket">Seni takip ediyor</span>}
        {!profil.benim && (
          <span className="sag">
            <TakipButonu kullaniciId={profil.kullaniciId} takipEdiyorum={profil.takipEdiyorum}
                         onDegisti={(t) => setProfil({ ...profil, takipEdiyorum: t,
                                                       takipciSayisi: profil.takipciSayisi + (t ? 1 : -1) })} />
          </span>
        )}
      </div>
      <p className="not">
        {profil.takipciSayisi} takipçi · {profil.takipEdilenSayisi} takip · Katılım: {tarih(profil.kayitTarihi)}
      </p>
      {profil.biyografi && <p className="review-metin">{profil.biyografi}</p>}
      {profil.ilgiTurleri.length > 0 && (
        <div className="satir" style={{ marginBottom: '1rem' }}>
          <span className="not">İlgi türleri:</span>
          {profil.ilgiTurleri.map((t) => <span key={t} className="etiket">{t}</span>)}
        </div>
      )}
      {profil.istatistikler ? (
        <IstatistikKarti s={profil.istatistikler} />
      ) : (
        <p className="not">Bu okurun profili gizli; rafları ve istatistikleri görünmüyor.</p>
      )}
    </section>
  )
}
