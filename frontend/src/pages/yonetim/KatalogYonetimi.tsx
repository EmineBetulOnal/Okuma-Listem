import '../../kimlik.css'
import '../../katalog.css'
import { useCallback, useEffect, useState, type FormEvent, type ReactNode } from 'react'
import { useSearchParams } from 'react-router-dom'
import {
  yonetim,
  type Sayfa,
  type TurSatiri,
  type YayineviSatiri,
  type YazarSatiri,
} from '../../api/katalog'
import Sayfalama from '../../components/Sayfalama'
import KitapYonetimi from './KitapYonetimi'

type Sekme = 'kitap' | 'yazar' | 'tur' | 'yayinevi'
const sekmeler: Record<Sekme, string> = { kitap: 'Kitaplar', yazar: 'Yazarlar', tur: 'Türler', yayinevi: 'Yayınevleri' }

// Katalog Yönetimi (#9, yönetici): kitap / yazar / tür / yayınevi ekle-güncelle-sil.
// Silme kuralları veritabanındadır (V101): sunucunun döndürdüğü RESTRICT mesajı olduğu gibi gösterilir.
export default function KatalogYonetimi() {
  const [params, setParams] = useSearchParams()
  const kitap = params.get('kitap') ? Number(params.get('kitap')) : undefined
  const sekme = (params.get('sekme') as Sekme | null) ?? 'kitap'

  return (
    <section>
      <h2>Katalog Yönetimi</h2>
      <div className="sekmeler">
        {(Object.keys(sekmeler) as Sekme[]).map((s) => (
          <button key={s} className={s === sekme ? 'aktif' : ''} onClick={() => setParams(s === 'kitap' ? {} : { sekme: s })}>
            {sekmeler[s]}
          </button>
        ))}
      </div>
      {sekme === 'kitap' && <KitapYonetimi baslangicKitap={kitap} />}
      {sekme === 'yazar' && <YazarYonetimi />}
      {sekme === 'tur' && <TurYonetimi />}
      {sekme === 'yayinevi' && <YayineviYonetimi />}
    </section>
  )
}

// ---- Ortak düzen: sol tablo + sağ form ------------------------------------------------------
function Panel({ tablo, form }: { tablo: ReactNode; form: ReactNode }) {
  return (
    <div className="yonetim-panel">
      <div>{tablo}</div>
      {form}
    </div>
  )
}

function FormKart(props: {
  baslik: string
  duzenleniyor: boolean
  hata: string | null
  mesaj: string | null
  gonder: (e: FormEvent) => void
  sil: () => void
  iptal: () => void
  children: ReactNode
}) {
  return (
    <form className="form-kart" onSubmit={props.gonder}>
      <h3>{props.baslik}</h3>
      {props.children}
      {props.hata && <p className="hata">{props.hata}</p>}
      {props.mesaj && <p className="basari">{props.mesaj}</p>}
      <div className="satir">
        <button type="submit">{props.duzenleniyor ? 'Kaydet' : 'Ekle'}</button>
        {props.duzenleniyor && (
          <>
            <button type="button" className="ikincil" onClick={props.iptal}>
              Vazgeç
            </button>
            <button type="button" className="ikincil tehlike" onClick={props.sil}>
              Sil
            </button>
          </>
        )}
      </div>
    </form>
  )
}

/** Form durumu + mesajlar; işlem başarılıysa mesajı gösterir, hata olursa sunucunun mesajını. */
function useIslem(yenile: () => void) {
  const [hata, setHata] = useState<string | null>(null)
  const [mesaj, setMesaj] = useState<string | null>(null)
  const calistir = async (is: () => Promise<string | void>) => {
    setHata(null)
    setMesaj(null)
    try {
      const m = await is()
      if (m) setMesaj(m)
      yenile()
      return true
    } catch (e) {
      setHata((e as Error).message)
      return false
    }
  }
  const temizle = () => {
    setHata(null)
    setMesaj(null)
  }
  return { hata, mesaj, calistir, temizle }
}

// ---- Yazarlar -----------------------------------------------------------------------------
const BOYUT = 20

function YazarYonetimi() {
  const [ara, setAra] = useState('')
  const [sorgu, setSorgu] = useState({ ara: '', sayfa: 1 })
  const [liste, setListe] = useState<Sayfa<YazarSatiri> | null>(null)
  const [secili, setSecili] = useState<YazarSatiri | null>(null)
  const [form, setForm] = useState({ adSoyad: '', dogumYili: '', ulke: '', biyografi: '' })

  const yukle = useCallback(() => {
    yonetim.yazarlar(sorgu.ara, sorgu.sayfa).then(setListe).catch(() => {})
  }, [sorgu])
  useEffect(yukle, [yukle])
  const islem = useIslem(yukle)

  const sec = (y: YazarSatiri | null) => {
    setSecili(y)
    islem.temizle()
    setForm({
      adSoyad: y?.adSoyad ?? '',
      dogumYili: y?.dogumYili ? String(y.dogumYili) : '',
      ulke: y?.ulke ?? '',
      biyografi: y?.biyografi ?? '',
    })
  }

  const istek = () => ({
    adSoyad: form.adSoyad,
    dogumYili: form.dogumYili.trim() ? Number(form.dogumYili) : null,
    ulke: form.ulke || null,
    biyografi: form.biyografi || null,
  })

  return (
    <Panel
      tablo={
        <>
          <form className="arac-cubugu satir" onSubmit={(e) => (e.preventDefault(), setSorgu({ ara: ara.trim(), sayfa: 1 }))}>
            <input value={ara} onChange={(e) => setAra(e.target.value)} placeholder="Yazar adı ara" style={{ flex: 1 }} />
            <button type="submit">Ara</button>
            <button type="button" className="ikincil" onClick={() => sec(null)}>
              + Yeni yazar
            </button>
          </form>
          {liste && <p className="not">{liste.toplam.toLocaleString('tr-TR')} yazar</p>}
          <table className="tablo">
            <thead>
              <tr>
                <th>Ad Soyad</th>
                <th>Doğum</th>
                <th>Ülke</th>
                <th>Kitap</th>
              </tr>
            </thead>
            <tbody>
              {liste?.kayitlar.map((y) => (
                <tr key={y.yazarId} className={y.yazarId === secili?.yazarId ? 'secili' : ''} onClick={() => sec(y)}
                    style={{ cursor: 'pointer' }}>
                  <td>{y.adSoyad}</td>
                  <td>{y.dogumYili ?? '—'}</td>
                  <td>{y.ulke ?? '—'}</td>
                  <td>{y.kitapSayisi}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {liste && <Sayfalama sayfa={sorgu.sayfa} toplam={liste.toplam} boyut={BOYUT} degistir={(s) => setSorgu({ ...sorgu, sayfa: s })} />}
        </>
      }
      form={
        <FormKart
          baslik={secili ? 'Yazarı düzenle' : 'Yeni yazar'}
          duzenleniyor={!!secili}
          hata={islem.hata}
          mesaj={islem.mesaj}
          iptal={() => sec(null)}
          gonder={(e) => {
            e.preventDefault()
            islem.calistir(async () => {
              if (secili) {
                await yonetim.yazarGuncelle(secili.yazarId, istek())
                return 'Yazar güncellendi.'
              }
              await yonetim.yazarEkle(istek())
              setForm({ adSoyad: '', dogumYili: '', ulke: '', biyografi: '' })
              return 'Yazar eklendi.'
            })
          }}
          sil={async () => {
            if (!secili || !confirm(`"${secili.adSoyad}" silinsin mi?`)) return
            if (await islem.calistir(async () => (await yonetim.yazarSil(secili.yazarId), 'Yazar silindi.'))) setSecili(null)
          }}
        >
          <label>
            Ad Soyad *
            <input value={form.adSoyad} onChange={(e) => setForm({ ...form, adSoyad: e.target.value })} required maxLength={150} />
          </label>
          <div className="iki">
            <label>
              Doğum yılı
              <input type="number" value={form.dogumYili} onChange={(e) => setForm({ ...form, dogumYili: e.target.value })} />
            </label>
            <label>
              Ülke
              <input value={form.ulke} onChange={(e) => setForm({ ...form, ulke: e.target.value })} maxLength={60} />
            </label>
          </div>
          <label>
            Biyografi
            <textarea rows={3} value={form.biyografi} onChange={(e) => setForm({ ...form, biyografi: e.target.value })} maxLength={2000} />
          </label>
          {secili && secili.kitapSayisi > 0 && (
            <p className="not">Bu yazarın {secili.kitapSayisi} kitabı var; kitapları olduğu sürece silinemez.</p>
          )}
        </FormKart>
      }
    />
  )
}

// ---- Türler -------------------------------------------------------------------------------
function TurYonetimi() {
  const [liste, setListe] = useState<TurSatiri[] | null>(null)
  const [secili, setSecili] = useState<TurSatiri | null>(null)
  const [form, setForm] = useState({ ad: '', aciklama: '' })
  const yukle = useCallback(() => {
    yonetim.turler().then(setListe).catch(() => {})
  }, [])
  useEffect(yukle, [yukle])
  const islem = useIslem(yukle)

  const sec = (t: TurSatiri | null) => {
    setSecili(t)
    islem.temizle()
    setForm({ ad: t?.ad ?? '', aciklama: t?.aciklama ?? '' })
  }
  const istek = () => ({ ad: form.ad, aciklama: form.aciklama || null })

  return (
    <Panel
      tablo={
        <>
          <div className="arac-cubugu satir">
            <span className="not" style={{ flex: 1 }}>{liste?.length ?? 0} tür</span>
            <button type="button" className="ikincil" onClick={() => sec(null)}>
              + Yeni tür
            </button>
          </div>
          <table className="tablo">
            <thead>
              <tr>
                <th>Tür</th>
                <th>Kitap</th>
                <th>İlgilenen okur</th>
              </tr>
            </thead>
            <tbody>
              {liste?.map((t) => (
                <tr key={t.turId} className={t.turId === secili?.turId ? 'secili' : ''} onClick={() => sec(t)} style={{ cursor: 'pointer' }}>
                  <td>{t.ad}</td>
                  <td>{t.kitapSayisi}</td>
                  <td>{t.ilgilenenSayisi}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      }
      form={
        <FormKart
          baslik={secili ? 'Türü düzenle' : 'Yeni tür'}
          duzenleniyor={!!secili}
          hata={islem.hata}
          mesaj={islem.mesaj}
          iptal={() => sec(null)}
          gonder={(e) => {
            e.preventDefault()
            islem.calistir(async () => {
              if (secili) {
                await yonetim.turGuncelle(secili.turId, istek())
                return 'Tür güncellendi.'
              }
              await yonetim.turEkle(istek())
              setForm({ ad: '', aciklama: '' })
              return 'Tür eklendi.'
            })
          }}
          sil={async () => {
            if (!secili) return
            const uyari = secili.ilgilenenSayisi ? ` ${secili.ilgilenenSayisi} okurun ilgi listesinden de çıkarılacak.` : ''
            if (!confirm(`"${secili.ad}" türü silinsin mi?${uyari}`)) return
            const ok = await islem.calistir(async () => {
              const s = await yonetim.turSil(secili.turId)
              return `Tür silindi${s.silinenIlgi ? `; ${s.silinenIlgi} okurun ilgisinden çıkarıldı` : ''}.`
            })
            if (ok) setSecili(null)
          }}
        >
          <label>
            Ad *
            <input value={form.ad} onChange={(e) => setForm({ ...form, ad: e.target.value })} required maxLength={60} />
          </label>
          <label>
            Açıklama
            <textarea rows={2} value={form.aciklama} onChange={(e) => setForm({ ...form, aciklama: e.target.value })} maxLength={500} />
          </label>
          {secili && secili.kitapSayisi > 0 && (
            <p className="not">Bu türde {secili.kitapSayisi} kitap var; kitapları olduğu sürece silinemez.</p>
          )}
        </FormKart>
      }
    />
  )
}

// ---- Yayınevleri --------------------------------------------------------------------------
function YayineviYonetimi() {
  const [liste, setListe] = useState<YayineviSatiri[] | null>(null)
  const [secili, setSecili] = useState<YayineviSatiri | null>(null)
  const [filtre, setFiltre] = useState('')
  const [form, setForm] = useState({ ad: '', sehir: '', webSitesi: '' })
  const yukle = useCallback(() => {
    yonetim.yayinevleri().then(setListe).catch(() => {})
  }, [])
  useEffect(yukle, [yukle])
  const islem = useIslem(yukle)

  const sec = (y: YayineviSatiri | null) => {
    setSecili(y)
    islem.temizle()
    setForm({ ad: y?.ad ?? '', sehir: y?.sehir ?? '', webSitesi: y?.webSitesi ?? '' })
  }
  const istek = () => ({ ad: form.ad, sehir: form.sehir || null, webSitesi: form.webSitesi || null })
  const gorunen = liste?.filter((y) => y.ad.toLocaleLowerCase('tr').includes(filtre.toLocaleLowerCase('tr')))

  return (
    <Panel
      tablo={
        <>
          <div className="arac-cubugu satir">
            <input value={filtre} onChange={(e) => setFiltre(e.target.value)} placeholder="Yayınevi süz" style={{ flex: 1 }} />
            <button type="button" className="ikincil" onClick={() => sec(null)}>
              + Yeni yayınevi
            </button>
          </div>
          <table className="tablo">
            <thead>
              <tr>
                <th>Yayınevi</th>
                <th>Şehir</th>
                <th>Kitap</th>
              </tr>
            </thead>
            <tbody>
              {gorunen?.map((y) => (
                <tr key={y.yayineviId} className={y.yayineviId === secili?.yayineviId ? 'secili' : ''} onClick={() => sec(y)}
                    style={{ cursor: 'pointer' }}>
                  <td>{y.ad}</td>
                  <td>{y.sehir ?? '—'}</td>
                  <td>{y.kitapSayisi}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      }
      form={
        <FormKart
          baslik={secili ? 'Yayınevini düzenle' : 'Yeni yayınevi'}
          duzenleniyor={!!secili}
          hata={islem.hata}
          mesaj={islem.mesaj}
          iptal={() => sec(null)}
          gonder={(e) => {
            e.preventDefault()
            islem.calistir(async () => {
              if (secili) {
                await yonetim.yayineviGuncelle(secili.yayineviId, istek())
                return 'Yayınevi güncellendi.'
              }
              await yonetim.yayineviEkle(istek())
              setForm({ ad: '', sehir: '', webSitesi: '' })
              return 'Yayınevi eklendi.'
            })
          }}
          sil={async () => {
            if (!secili) return
            const uyari = secili.kitapSayisi
              ? ` ${secili.kitapSayisi} kitap katalogda kalacak, yayınevi bilgisi boşalacak.`
              : ''
            if (!confirm(`"${secili.ad}" silinsin mi?${uyari}`)) return
            const ok = await islem.calistir(async () => {
              const s = await yonetim.yayineviSil(secili.yayineviId)
              return `Yayınevi silindi${s.yayinevisizKalanKitap ? `; ${s.yayinevisizKalanKitap} kitabın yayınevi boşaltıldı` : ''}.`
            })
            if (ok) setSecili(null)
          }}
        >
          <label>
            Ad *
            <input value={form.ad} onChange={(e) => setForm({ ...form, ad: e.target.value })} required maxLength={150} />
          </label>
          <label>
            Şehir
            <input value={form.sehir} onChange={(e) => setForm({ ...form, sehir: e.target.value })} maxLength={60} />
          </label>
          <label>
            Web sitesi
            <input value={form.webSitesi} onChange={(e) => setForm({ ...form, webSitesi: e.target.value })} maxLength={200} />
          </label>
        </FormKart>
      }
    />
  )
}
