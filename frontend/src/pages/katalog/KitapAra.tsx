import '../../katalog.css'
import { useEffect, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import {
  kitapAra,
  puanYazi,
  siralamaEtiketi,
  turler as turleriGetir,
  type KitapOzeti,
  type Sayfa,
  type Secenek,
  type Siralama,
} from '../../api/katalog'
import Sayfalama from '../../components/Sayfalama'

const BOYUT = 20

// Kitap Ara (#9): başlık/ISBN, yazar ve türe göre arama + sıralama + sayfalama.
// Filtreler URL'de tutulur (?ara=…&turId=…&sayfa=…): geri tuşu ve paylaşılan bağlantı aramayı korur.
export default function KitapAra() {
  const [params, setParams] = useSearchParams()
  const filtre = {
    ara: params.get('ara') ?? '',
    yazar: params.get('yazar') ?? '',
    turId: params.get('turId') ? Number(params.get('turId')) : undefined,
    enAzPuan: params.get('enAzPuan') ? Number(params.get('enAzPuan')) : undefined,
    siralama: (params.get('siralama') as Siralama | null) ?? 'populer',
    sayfa: Number(params.get('sayfa') ?? 1),
  }

  const [form, setForm] = useState(filtre)
  const [turler, setTurler] = useState<Secenek[]>([])
  const [sonuc, setSonuc] = useState<Sayfa<KitapOzeti> | null>(null)
  const [hata, setHata] = useState<string | null>(null)
  const [yukleniyor, setYukleniyor] = useState(false)

  useEffect(() => {
    turleriGetir().then(setTurler).catch(() => {})
  }, [])

  const anahtar = params.toString()
  useEffect(() => {
    setHata(null)
    setYukleniyor(true)
    kitapAra({ ...filtre, boyut: BOYUT })
      .then(setSonuc)
      .catch((e: Error) => setHata(e.message))
      .finally(() => setYukleniyor(false))
    // filtre her render'da yeniden oluşur; URL değişince (anahtar) aramak yeterli.
  }, [anahtar])

  const uygula = (f: typeof filtre) => {
    const q = new URLSearchParams()
    if (f.ara.trim()) q.set('ara', f.ara.trim())
    if (f.yazar.trim()) q.set('yazar', f.yazar.trim())
    if (f.turId) q.set('turId', String(f.turId))
    if (f.enAzPuan) q.set('enAzPuan', String(f.enAzPuan))
    if (f.siralama !== 'populer') q.set('siralama', f.siralama)
    if (f.sayfa > 1) q.set('sayfa', String(f.sayfa))
    setParams(q)
  }

  const gonder = (e: FormEvent) => {
    e.preventDefault()
    uygula({ ...form, sayfa: 1 })
  }

  // Seçim kutuları değişince arama hemen yenilenir; metin alanları "Ara" ile.
  const hemen = (degisiklik: Partial<typeof filtre>) => {
    const yeni = { ...form, ...degisiklik, sayfa: 1 }
    setForm(yeni)
    uygula(yeni)
  }

  return (
    <section>
      <h2>Kitap Ara</h2>

      <form className="arama-formu" onSubmit={gonder}>
        <label>
          Başlık veya ISBN
          <input value={form.ara} onChange={(e) => setForm({ ...form, ara: e.target.value })} placeholder="ör. Bahçe" />
        </label>
        <label>
          Yazar
          <input value={form.yazar} onChange={(e) => setForm({ ...form, yazar: e.target.value })} placeholder="ör. Yılmaz" />
        </label>
        <label>
          Tür
          <select value={form.turId ?? ''} onChange={(e) => hemen({ turId: e.target.value ? Number(e.target.value) : undefined })}>
            <option value="">Tüm türler</option>
            {turler.map((t) => (
              <option key={t.id} value={t.id}>
                {t.ad} ({t.kitapSayisi})
              </option>
            ))}
          </select>
        </label>
        <label>
          En az puan
          <select
            value={form.enAzPuan ?? ''}
            onChange={(e) => hemen({ enAzPuan: e.target.value ? Number(e.target.value) : undefined })}
          >
            <option value="">Hepsi</option>
            {[4.5, 4, 3.5, 3].map((p) => (
              <option key={p} value={p}>
                {String(p).replace('.', ',')}+
              </option>
            ))}
          </select>
        </label>
        <label>
          Sıralama
          <select value={form.siralama} onChange={(e) => hemen({ siralama: e.target.value as Siralama })}>
            {(Object.keys(siralamaEtiketi) as Siralama[]).map((s) => (
              <option key={s} value={s}>
                {siralamaEtiketi[s]}
              </option>
            ))}
          </select>
        </label>
        <button type="submit">Ara</button>
      </form>

      {hata && <p className="hata">{hata}</p>}
      {sonuc && (
        <p className="not">
          {sonuc.toplam === 0 ? 'Aramaya uyan kitap yok.' : `${sonuc.toplam.toLocaleString('tr-TR')} kitap`}
          {yukleniyor && ' · yükleniyor…'}
        </p>
      )}
      {!sonuc && !hata && <p className="not">Yükleniyor…</p>}

      <ul className="kitap-listesi">
        {sonuc?.kayitlar.map((k) => (
          <li key={k.kitapId} className="kitap-kart">
            <Link className="baslik" to={`/kitap/${k.kitapId}`}>
              {k.baslik}
            </Link>
            <div className="sag-blok">
              <div className="buyuk-puan">{k.ortalamaPuan == null ? '—' : puanYazi(k.ortalamaPuan)}</div>
              <div className="not">{k.reviewSayisi} review</div>
              <div className="not">{k.okurSayisi.toLocaleString('tr-TR')} okur</div>
            </div>
            <span className="yazar">{k.yazarlar.join(', ') || 'Yazar bilinmiyor'}</span>
            <span className="not">
              {[k.yayinevi, k.yayinYili, k.sayfaSayisi && `${k.sayfaSayisi} sayfa`].filter(Boolean).join(' · ')}
            </span>
            <span className="turler-satir">
              {k.turler.map((t) => (
                <span key={t} className="etiket">
                  {t}
                </span>
              ))}
            </span>
          </li>
        ))}
      </ul>

      {sonuc && (
        <Sayfalama
          sayfa={filtre.sayfa}
          toplam={sonuc.toplam}
          boyut={BOYUT}
          degistir={(s) => {
            uygula({ ...filtre, sayfa: s })
            window.scrollTo(0, 0)
          }}
        />
      )}
    </section>
  )
}
