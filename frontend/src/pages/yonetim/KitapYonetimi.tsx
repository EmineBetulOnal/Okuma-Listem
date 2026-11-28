import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import {
  kitapAra,
  kitapDetayi,
  puanYazi,
  turler as turleriGetir,
  yayinevleri as yayinevleriGetir,
  yazarAra,
  yonetim,
  type KitapIstegi,
  type KitapOzeti,
  type Sayfa,
  type Secenek,
  type YazarSecenek,
} from '../../api/katalog'
import Sayfalama from '../../components/Sayfalama'

const BOYUT = 15

type Form = {
  baslik: string
  isbn: string
  yayineviId: string
  yayinYili: string
  sayfaSayisi: string
  dil: string
  aciklama: string
  yazarlar: YazarSecenek[]
  turIdler: number[]
}
const bosForm: Form = {
  baslik: '', isbn: '', yayineviId: '', yayinYili: '', sayfaSayisi: '', dil: 'Türkçe', aciklama: '',
  yazarlar: [], turIdler: [],
}
const sayi = (s: string) => (s.trim() === '' ? null : Number(s))
const metin = (s: string) => (s.trim() === '' ? null : s.trim())

// Katalog Yönetimi › Kitaplar: ara, seç, düzenle; yeni kitap ekle; sil (okuma kaydı/review'u varsa sunucu 409 döner).
export default function KitapYonetimi({ baslangicKitap }: { baslangicKitap?: number }) {
  const [ara, setAra] = useState('')
  const [sorgu, setSorgu] = useState({ ara: '', sayfa: 1 })
  const [liste, setListe] = useState<Sayfa<KitapOzeti> | null>(null)
  const [turler, setTurler] = useState<Secenek[]>([])
  const [yayinevleri, setYayinevleri] = useState<Secenek[]>([])
  const [seciliId, setSeciliId] = useState<number | null>(null)
  const [form, setForm] = useState<Form>(bosForm)
  const [hata, setHata] = useState<string | null>(null)
  const [mesaj, setMesaj] = useState<string | null>(null)
  const [kaydediliyor, setKaydediliyor] = useState(false)

  const listeyiYukle = useCallback(() => {
    kitapAra({ ara: sorgu.ara, siralama: 'baslik', sayfa: sorgu.sayfa, boyut: BOYUT })
      .then(setListe)
      .catch((e: Error) => setHata(e.message))
  }, [sorgu])
  useEffect(listeyiYukle, [listeyiYukle])

  useEffect(() => {
    turleriGetir().then(setTurler).catch(() => {})
    yayinevleriGetir().then(setYayinevleri).catch(() => {})
  }, [])

  const sec = useCallback(async (id: number) => {
    setHata(null)
    setMesaj(null)
    try {
      const k = await kitapDetayi(id)
      setSeciliId(id)
      setForm({
        baslik: k.baslik,
        isbn: k.isbn ?? '',
        yayineviId: k.yayineviId ? String(k.yayineviId) : '',
        yayinYili: k.yayinYili ? String(k.yayinYili) : '',
        sayfaSayisi: k.sayfaSayisi ? String(k.sayfaSayisi) : '',
        dil: k.dil,
        aciklama: k.aciklama ?? '',
        yazarlar: k.yazarlar,
        turIdler: k.turler.map((t) => t.id),
      })
    } catch (e) {
      setHata((e as Error).message)
    }
  }, [])

  // Kitap detay sayfasındaki "Bu kitabı düzenle" bağlantısı (?kitap=ID).
  useEffect(() => {
    if (baslangicKitap) sec(baslangicKitap)
  }, [baslangicKitap, sec])

  const yeni = () => {
    setSeciliId(null)
    setForm(bosForm)
    setHata(null)
    setMesaj(null)
  }

  const kaydet = async (e: FormEvent) => {
    e.preventDefault()
    setHata(null)
    setMesaj(null)
    const istek: KitapIstegi = {
      baslik: form.baslik,
      isbn: metin(form.isbn),
      yayineviId: sayi(form.yayineviId),
      yayinYili: sayi(form.yayinYili),
      sayfaSayisi: sayi(form.sayfaSayisi),
      dil: metin(form.dil),
      aciklama: metin(form.aciklama),
      yazarIdler: form.yazarlar.map((y) => y.yazarId),
      turIdler: form.turIdler,
    }
    setKaydediliyor(true)
    try {
      if (seciliId) {
        await yonetim.kitapGuncelle(seciliId, istek)
        setMesaj('Kitap güncellendi.')
      } else {
        const { kitapId } = await yonetim.kitapEkle(istek)
        setSeciliId(kitapId)
        setMesaj('Kitap eklendi.')
      }
      listeyiYukle()
    } catch (err) {
      setHata((err as Error).message)
    } finally {
      setKaydediliyor(false)
    }
  }

  const sil = async () => {
    if (!seciliId || !confirm(`"${form.baslik}" katalogdan silinsin mi? Bu işlem geri alınamaz.`)) return
    setHata(null)
    try {
      const s = await yonetim.kitapSil(seciliId)
      yeni()
      setMesaj(`Kitap silindi${s.cikarilanListe ? `; ${s.cikarilanListe} okuma listesinden çıkarıldı` : ''}.`)
      listeyiYukle()
    } catch (err) {
      setHata((err as Error).message) // ör. "Bu kitap silinemez: 1204 okurun rafında …"
    }
  }

  return (
    <div className="yonetim-panel">
      <div>
        <form
          className="arac-cubugu satir"
          onSubmit={(e) => {
            e.preventDefault()
            setSorgu({ ara: ara.trim(), sayfa: 1 })
          }}
        >
          <input value={ara} onChange={(e) => setAra(e.target.value)} placeholder="Başlık veya ISBN ara" style={{ flex: 1 }} />
          <button type="submit">Ara</button>
          <button type="button" className="ikincil" onClick={yeni}>
            + Yeni kitap
          </button>
        </form>
        {liste && <p className="not">{liste.toplam.toLocaleString('tr-TR')} kitap</p>}
        <table className="tablo">
          <thead>
            <tr>
              <th>Başlık</th>
              <th>Yazar</th>
              <th>Yıl</th>
              <th>Puan</th>
              <th>Okur</th>
            </tr>
          </thead>
          <tbody>
            {liste?.kayitlar.map((k) => (
              <tr key={k.kitapId} className={k.kitapId === seciliId ? 'secili' : ''} onClick={() => sec(k.kitapId)}
                  style={{ cursor: 'pointer' }}>
                <td>{k.baslik}</td>
                <td>{k.yazarlar.join(', ')}</td>
                <td>{k.yayinYili ?? '—'}</td>
                <td>{k.ortalamaPuan == null ? '—' : puanYazi(k.ortalamaPuan)}</td>
                <td>{k.okurSayisi}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {liste && (
          <Sayfalama sayfa={sorgu.sayfa} toplam={liste.toplam} boyut={BOYUT}
                     degistir={(s) => setSorgu({ ...sorgu, sayfa: s })} />
        )}
      </div>

      <form className="form-kart" onSubmit={kaydet}>
        <h3>{seciliId ? 'Kitabı düzenle' : 'Yeni kitap'}</h3>
        {seciliId && (
          <Link to={`/kitap/${seciliId}`} className="not">
            Kitap sayfasını aç →
          </Link>
        )}
        <label>
          Başlık *
          <input value={form.baslik} onChange={(e) => setForm({ ...form, baslik: e.target.value })} required maxLength={300} />
        </label>
        <YazarSecici secili={form.yazarlar} degistir={(yazarlar) => setForm({ ...form, yazarlar })} />
        <div className="iki">
          <label>
            ISBN
            <input value={form.isbn} onChange={(e) => setForm({ ...form, isbn: e.target.value })} placeholder="978-…" />
          </label>
          <label>
            Yayınevi
            <select value={form.yayineviId} onChange={(e) => setForm({ ...form, yayineviId: e.target.value })}>
              <option value="">—</option>
              {yayinevleri.map((y) => (
                <option key={y.id} value={y.id}>
                  {y.ad}
                </option>
              ))}
            </select>
          </label>
          <label>
            Yayın yılı
            <input type="number" value={form.yayinYili} onChange={(e) => setForm({ ...form, yayinYili: e.target.value })} />
          </label>
          <label>
            Sayfa sayısı
            <input type="number" min={1} value={form.sayfaSayisi}
                   onChange={(e) => setForm({ ...form, sayfaSayisi: e.target.value })} />
          </label>
        </div>
        <label>
          Dil
          <input value={form.dil} onChange={(e) => setForm({ ...form, dil: e.target.value })} maxLength={30} />
        </label>
        <div>
          <span style={{ fontSize: '0.85rem' }}>Türler</span>
          <div className="tur-secimi">
            {turler.map((t) => (
              <label key={t.id}>
                <input
                  type="checkbox"
                  checked={form.turIdler.includes(t.id)}
                  onChange={(e) =>
                    setForm({
                      ...form,
                      turIdler: e.target.checked ? [...form.turIdler, t.id] : form.turIdler.filter((x) => x !== t.id),
                    })
                  }
                />
                {t.ad}
              </label>
            ))}
          </div>
        </div>
        <label>
          Açıklama
          <textarea rows={3} value={form.aciklama} onChange={(e) => setForm({ ...form, aciklama: e.target.value })}
                    maxLength={5000} />
        </label>

        {hata && <p className="hata">{hata}</p>}
        {mesaj && <p className="basari">{mesaj}</p>}
        <div className="satir">
          <button type="submit" disabled={kaydediliyor}>
            {seciliId ? 'Kaydet' : 'Ekle'}
          </button>
          {seciliId && (
            <button type="button" className="ikincil tehlike" onClick={sil}>
              Sil
            </button>
          )}
        </div>
      </form>
    </div>
  )
}

// Yazar seçimi: ada göre ara, ekle; sıra kapaktaki sıradır (↑ ile değiştirilir).
function YazarSecici({ secili, degistir }: { secili: YazarSecenek[]; degistir: (y: YazarSecenek[]) => void }) {
  const [ara, setAra] = useState('')
  const [oneriler, setOneriler] = useState<YazarSecenek[]>([])

  useEffect(() => {
    if (ara.trim().length < 2) {
      setOneriler([])
      return
    }
    const t = setTimeout(() => yazarAra(ara.trim()).then(setOneriler).catch(() => {}), 250)
    return () => clearTimeout(t)
  }, [ara])

  const ekle = (y: YazarSecenek) => {
    if (!secili.some((s) => s.yazarId === y.yazarId)) degistir([...secili, y])
    setAra('')
  }
  const yukari = (i: number) => {
    const yeni = [...secili]
    ;[yeni[i - 1], yeni[i]] = [yeni[i], yeni[i - 1]]
    degistir(yeni)
  }

  return (
    <div>
      <span style={{ fontSize: '0.85rem' }}>Yazarlar</span>
      <ul className="secili-yazarlar liste-sade" style={{ margin: '0.25rem 0' }}>
        {secili.map((y, i) => (
          <li key={y.yazarId}>
            <span>
              {i + 1}. {y.adSoyad}
            </span>
            {i > 0 && (
              <button type="button" className="ikincil" onClick={() => yukari(i)} title="Yukarı taşı">
                ↑
              </button>
            )}
            <button type="button" className="ikincil" onClick={() => degistir(secili.filter((s) => s.yazarId !== y.yazarId))}
                    title="Çıkar">
              ×
            </button>
          </li>
        ))}
      </ul>
      <input value={ara} onChange={(e) => setAra(e.target.value)} placeholder="Yazar ekle: adını yazın…" style={{ width: '100%' }} />
      {oneriler.length > 0 && (
        <div className="oneri-kutusu">
          {oneriler.map((y) => (
            <button type="button" key={y.yazarId} onClick={() => ekle(y)}>
              {y.adSoyad} <span className="not">#{y.yazarId}</span>
            </button>
          ))}
        </div>
      )}
    </div>
  )
}
