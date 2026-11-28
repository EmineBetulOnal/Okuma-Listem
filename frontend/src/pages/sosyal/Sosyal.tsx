import '../../sosyal.css'
import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { useAuth } from '../../auth/AuthContext'
import { durumEtiketi, tarih, yildiz } from '../../api/reading'
import {
  akis,
  hedefKoy,
  hedefSil,
  ilgiCikar,
  ilgiEkle,
  kullaniciAra,
  kullaniciProfili,
  takipcilerim,
  takipEttiklerim,
  turler,
  type AkisOgesi,
  type KullaniciKarti,
  type KullaniciProfili,
  type KullaniciSayfasi,
  type Tur,
} from '../../api/social'
import IstatistikKarti from '../../components/IstatistikKarti'
import TakipButonu from '../../components/TakipButonu'

type Sekme = 'akis' | 'kisiler' | 'takip' | 'ilgi' | 'istatistik'
const sekmeler: { id: Sekme; baslik: string }[] = [
  { id: 'akis', baslik: 'Akış' },
  { id: 'kisiler', baslik: 'Kişi bul' },
  { id: 'takip', baslik: 'Takip' },
  { id: 'ilgi', baslik: 'İlgi türlerim' },
  { id: 'istatistik', baslik: 'İstatistiklerim' },
]

// Sosyal (#4): takip ettiklerimin hareketleri, okur arama, takip listeleri, ilgi türleri,
// kendi istatistiklerim ve yıllık okuma hedefim.
export default function Sosyal() {
  const [sekme, setSekme] = useState<Sekme>('akis')
  return (
    <section>
      <h2>Sosyal</h2>
      <div className="sekmeler" role="tablist">
        {sekmeler.map((s) => (
          <button key={s.id} role="tab" aria-selected={sekme === s.id} className={sekme === s.id ? 'aktif' : ''}
                  onClick={() => setSekme(s.id)}>
            {s.baslik}
          </button>
        ))}
      </div>
      {sekme === 'akis' && <Akis />}
      {sekme === 'kisiler' && <KisiBul />}
      {sekme === 'takip' && <TakipListeleri />}
      {sekme === 'ilgi' && <IlgiTurleri />}
      {sekme === 'istatistik' && <Istatistiklerim />}
    </section>
  )
}

// --- Akış ----------------------------------------------------------------------
function Akis() {
  const [ogeler, setOgeler] = useState<AkisOgesi[] | null>(null)
  const [devami, setDevami] = useState(false)
  const [hata, setHata] = useState<string | null>(null)
  const LIMIT = 30

  const yukle = useCallback(async (once?: string) => {
    setHata(null)
    try {
      const yeni = await akis(once, LIMIT)
      setOgeler((eski) => (once && eski ? [...eski, ...yeni] : yeni))
      setDevami(yeni.length === LIMIT)
    } catch (err) {
      setHata((err as Error).message)
    }
  }, [])
  useEffect(() => {
    yukle()
  }, [yukle])

  if (hata) return <p className="hata">{hata}</p>
  if (!ogeler) return <p className="not">Yükleniyor…</p>
  if (ogeler.length === 0)
    return <p className="not">Akışın boş. "Kişi bul" sekmesinden okurları takip edersen hareketleri burada görünür.</p>

  return (
    <>
      <ul className="liste-sade">
        {ogeler.map((o) => (
          <li key={`${o.tur}-${o.kullaniciId}-${o.kitapId}-${o.tarih}`} className="kart-satir">
            <div className="satir">
              <Link to={`/kullanici/${o.kullaniciId}`}><strong>{o.kullaniciAdi}</strong></Link>
              {o.tur === 'durum' && o.durum ? (
                <span>
                  <Link to={`/kitap/${o.kitapId}`}>{o.baslik}</Link> kitabını{' '}
                  <span className="etiket">{durumEtiketi[o.durum]}</span> rafına koydu
                </span>
              ) : (
                <span>
                  <Link to={`/kitap/${o.kitapId}`}>{o.baslik}</Link> için review yazdı{' '}
                  {o.puan !== null && <span className="yildiz">{yildiz(o.puan)}</span>}
                </span>
              )}
              <span className="sag not">{tarih(o.tarih)}</span>
            </div>
            {o.metin && <p className="review-metin">{o.metin}</p>}
          </li>
        ))}
      </ul>
      {devami && (
        <button className="ikincil" onClick={() => yukle(ogeler[ogeler.length - 1].tarih)}>
          Daha fazla
        </button>
      )}
    </>
  )
}

// --- Kişi bul ------------------------------------------------------------------
function KisiBul() {
  const [ara, setAra] = useState('')
  const [sayfa, setSayfa] = useState(1)
  const [sonuc, setSonuc] = useState<KullaniciSayfasi | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  const getir = useCallback((metin: string, s: number) => {
    setHata(null)
    kullaniciAra(metin, s).then(setSonuc).catch((e: Error) => setHata(e.message))
  }, [])
  useEffect(() => {
    getir('', 1)
  }, [getir])

  const gonder = (e: FormEvent) => {
    e.preventDefault()
    setSayfa(1)
    getir(ara, 1)
  }

  const sayfaSayisi = sonuc ? Math.max(1, Math.ceil(sonuc.toplam / sonuc.boyut)) : 1
  return (
    <>
      <form onSubmit={gonder} className="arac-cubugu">
        <input placeholder="Kullanıcı adı veya ad soyad" value={ara} onChange={(e) => setAra(e.target.value)} />
        <button type="submit">Ara</button>
      </form>
      {hata && <p className="hata">{hata}</p>}
      {sonuc && sonuc.kayitlar.length === 0 && <p className="not">Okur bulunamadı.</p>}
      {sonuc && sonuc.kayitlar.length > 0 && (
        <KisiListesi kisiler={sonuc.kayitlar} onDegisti={(k) =>
          setSonuc({ ...sonuc, kayitlar: sonuc.kayitlar.map((x) => (x.kullaniciId === k.kullaniciId ? k : x)) })} />
      )}
      {sonuc && sayfaSayisi > 1 && (
        <div className="sayfalama">
          <button className="ikincil" disabled={sayfa <= 1} onClick={() => { setSayfa(sayfa - 1); getir(ara, sayfa - 1) }}>
            ‹ Önceki
          </button>
          <span className="not">{sayfa} / {sayfaSayisi}</span>
          <button className="ikincil" disabled={sayfa >= sayfaSayisi} onClick={() => { setSayfa(sayfa + 1); getir(ara, sayfa + 1) }}>
            Sonraki ›
          </button>
        </div>
      )}
    </>
  )
}

function KisiListesi({ kisiler, onDegisti }: { kisiler: KullaniciKarti[]; onDegisti: (k: KullaniciKarti) => void }) {
  return (
    <ul className="liste-sade">
      {kisiler.map((k) => (
        <li key={k.kullaniciId} className="kart-satir satir">
          <Link to={`/kullanici/${k.kullaniciId}`}><strong>{k.kullaniciAdi}</strong></Link>
          {k.adSoyad && <span className="not">{k.adSoyad}</span>}
          <span className="not">· {k.takipciSayisi} takipçi</span>
          {k.beniTakipEdiyor && <span className="etiket">Seni takip ediyor</span>}
          <span className="sag">
            <TakipButonu kullaniciId={k.kullaniciId} takipEdiyorum={k.takipEdiyorum}
                         onDegisti={(t) => onDegisti({ ...k, takipEdiyorum: t, takipciSayisi: k.takipciSayisi + (t ? 1 : -1) })} />
          </span>
        </li>
      ))}
    </ul>
  )
}

// --- Takip listeleri -----------------------------------------------------------
function TakipListeleri() {
  const [yon, setYon] = useState<'edilenler' | 'takipciler'>('edilenler')
  const [kisiler, setKisiler] = useState<KullaniciKarti[] | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    setKisiler(null)
    setHata(null)
    ;(yon === 'edilenler' ? takipEttiklerim() : takipcilerim()).then(setKisiler).catch((e: Error) => setHata(e.message))
  }, [yon])

  return (
    <>
      <div className="satir" style={{ marginBottom: '1rem' }}>
        <label className="satir"><input type="radio" checked={yon === 'edilenler'} onChange={() => setYon('edilenler')} /> Takip ettiklerim</label>
        <label className="satir"><input type="radio" checked={yon === 'takipciler'} onChange={() => setYon('takipciler')} /> Takipçilerim</label>
      </div>
      {hata && <p className="hata">{hata}</p>}
      {kisiler?.length === 0 && (
        <p className="not">{yon === 'edilenler' ? 'Henüz kimseyi takip etmiyorsun.' : 'Henüz takipçin yok.'}</p>
      )}
      {kisiler && kisiler.length > 0 && (
        <KisiListesi kisiler={kisiler}
                     onDegisti={(k) => setKisiler(kisiler.map((x) => (x.kullaniciId === k.kullaniciId ? k : x)))} />
      )}
    </>
  )
}

// --- İlgi türleri --------------------------------------------------------------
function IlgiTurleri() {
  const [liste, setListe] = useState<Tur[] | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    turler().then(setListe).catch((e: Error) => setHata(e.message))
  }, [])

  const degistir = async (t: Tur) => {
    setHata(null)
    try {
      await (t.secili ? ilgiCikar(t.turId) : ilgiEkle(t.turId))
      setListe((l) => l?.map((x) => (x.turId === t.turId ? { ...x, secili: !t.secili } : x)) ?? null)
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  if (!liste) return hata ? <p className="hata">{hata}</p> : <p className="not">Yükleniyor…</p>
  return (
    <>
      <p className="not">Seçtiğin türler Önerilerim sayfasındaki önerileri etkiler (kısa süre içinde yenilenir).</p>
      {hata && <p className="hata">{hata}</p>}
      {liste.length === 0 && <p className="not">Katalogda henüz tür yok.</p>}
      <div className="tur-secici">
        {liste.map((t) => (
          <button key={t.turId} className={t.secili ? 'secili' : ''} aria-pressed={t.secili} title={t.aciklama ?? undefined}
                  onClick={() => degistir(t)}>
            {t.secili ? '✓ ' : ''}{t.ad}
          </button>
        ))}
      </div>
    </>
  )
}

// --- İstatistiklerim + okuma hedefi ---------------------------------------------
function Istatistiklerim() {
  const { kullanici } = useAuth()
  const buYil = new Date().getFullYear()
  const [yil, setYil] = useState(buYil)
  const [profil, setProfil] = useState<KullaniciProfili | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  const yukle = useCallback(() => {
    if (!kullanici) return
    kullaniciProfili(kullanici.kullaniciId, yil).then(setProfil).catch((e: Error) => setHata(e.message))
  }, [kullanici, yil])
  useEffect(() => {
    yukle()
  }, [yukle])

  if (hata) return <p className="hata">{hata}</p>
  if (!profil?.istatistikler) return <p className="not">Yükleniyor…</p>
  return (
    <>
      <div className="satir" style={{ marginBottom: '1rem' }}>
        <label className="satir">
          Yıl
          <select value={yil} onChange={(e) => setYil(Number(e.target.value))}>
            {Array.from({ length: 6 }, (_, i) => buYil - i).map((y) => <option key={y}>{y}</option>)}
          </select>
        </label>
        <span className="not">
          {profil.takipciSayisi} takipçi · {profil.takipEdilenSayisi} takip
          {profil.profilGizli && ' · Profilin gizli: istatistiklerini yalnızca sen görüyorsun'}
        </span>
      </div>
      <IstatistikKarti s={profil.istatistikler} />
      <HedefFormu key={yil} yil={yil} hedef={profil.istatistikler.hedef} onKaydedildi={yukle} />
    </>
  )
}

function HedefFormu({ yil, hedef, onKaydedildi }: {
  yil: number
  hedef: { hedefKitap: number | null; hedefSayfa: number | null } | null
  onKaydedildi: () => void
}) {
  const [kitap, setKitap] = useState(hedef?.hedefKitap?.toString() ?? '')
  const [sayfa, setSayfa] = useState(hedef?.hedefSayfa?.toString() ?? '')
  const [mesaj, setMesaj] = useState<{ tur: 'ok' | 'hata'; metin: string } | null>(null)

  const sayi = (s: string) => (s.trim() === '' ? null : Number(s))
  const gonder = async (e: FormEvent) => {
    e.preventDefault()
    setMesaj(null)
    try {
      await hedefKoy(yil, sayi(kitap), sayi(sayfa))
      setMesaj({ tur: 'ok', metin: 'Hedef kaydedildi.' })
      onKaydedildi()
    } catch (err) {
      setMesaj({ tur: 'hata', metin: (err as Error).message })
    }
  }
  const sil = async () => {
    try {
      await hedefSil(yil)
      setKitap('')
      setSayfa('')
      setMesaj({ tur: 'ok', metin: 'Hedef kaldırıldı.' })
      onKaydedildi()
    } catch (err) {
      setMesaj({ tur: 'hata', metin: (err as Error).message })
    }
  }

  return (
    <form onSubmit={gonder} className="kart yatay-form" style={{ marginTop: '1.5rem' }}>
      <h3>{yil} okuma hedefim</h3>
      <label>
        Kitap sayısı
        <input type="number" min={1} value={kitap} onChange={(e) => setKitap(e.target.value)} />
      </label>
      <label>
        Sayfa sayısı
        <input type="number" min={1} value={sayfa} onChange={(e) => setSayfa(e.target.value)} />
      </label>
      {mesaj && <p className={mesaj.tur === 'ok' ? 'basari' : 'hata'}>{mesaj.metin}</p>}
      <div className="satir">
        <button type="submit">Kaydet</button>
        {hedef && <button type="button" className="ikincil tehlike" onClick={sil}>Hedefi kaldır</button>}
      </div>
    </form>
  )
}
