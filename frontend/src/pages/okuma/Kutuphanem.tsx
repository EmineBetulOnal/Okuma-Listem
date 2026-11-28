import { Fragment, useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import {
  durumEtiketi,
  durumlar,
  rafaKoy,
  rafim,
  rafOzeti,
  raftanCikar,
  tarih,
  yildiz,
  type Durum,
  type RafKaydi,
} from '../../api/reading'
import BitirVeDegerlendir from '../../components/BitirVeDegerlendir'

// Kütüphanem (#12): raflar, rafa göre filtre, durum değiştirme.
// Kitaplar rafa kitap detay sayfasından eklenir (RafDurumu bileşeni).
// "Bitirdim": rafı bitirildi yapar ve review'u kaydeder, tek transaction'da (#13).
export default function Kutuphanem() {
  const [filtre, setFiltre] = useState<Durum | undefined>(undefined)
  const [kayitlar, setKayitlar] = useState<RafKaydi[] | null>(null)
  const [ozet, setOzet] = useState<Record<Durum, number> | null>(null)
  const [hata, setHata] = useState<string | null>(null)
  const [bitirilen, setBitirilen] = useState<number | null>(null)

  const yukle = useCallback(() => {
    setHata(null)
    rafim(filtre).then(setKayitlar).catch((e: Error) => setHata(e.message))
    rafOzeti().then(setOzet).catch(() => {})
  }, [filtre])
  useEffect(() => {
    yukle()
  }, [yukle])

  const toplam = ozet ? durumlar.reduce((t, d) => t + ozet[d], 0) : undefined

  const durumDegistir = async (kitapId: number, durum: Durum) => {
    try {
      await rafaKoy(kitapId, durum)
      yukle()
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  const cikar = async (k: RafKaydi) => {
    if (!confirm(`"${k.baslik}" rafından çıkarılsın mı?`)) return
    try {
      await raftanCikar(k.kitapId)
      yukle()
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  return (
    <section>
      <h2>Kütüphanem</h2>

      <div className="sekmeler" role="tablist">
        <button role="tab" aria-selected={!filtre} className={!filtre ? 'aktif' : ''} onClick={() => setFiltre(undefined)}>
          Tümü {toplam !== undefined && <span className="sayi">{toplam}</span>}
        </button>
        {durumlar.map((d) => (
          <button key={d} role="tab" aria-selected={filtre === d} className={filtre === d ? 'aktif' : ''} onClick={() => setFiltre(d)}>
            {durumEtiketi[d]} {ozet && <span className="sayi">{ozet[d]}</span>}
          </button>
        ))}
      </div>

      {hata && <p className="hata">{hata}</p>}
      {kayitlar === null && !hata && <p className="not">Yükleniyor…</p>}
      {kayitlar?.length === 0 && (
        <p className="not">
          {filtre ? 'Bu rafta kitap yok.' : 'Rafın boş. Kitap detay sayfasından kitap ekleyebilirsin.'}
        </p>
      )}

      {kayitlar && kayitlar.length > 0 && (
        <table className="tablo">
          <thead>
            <tr>
              <th>Kitap</th>
              <th>Raf</th>
              <th>Başlama</th>
              <th>Bitiş</th>
              <th>Puanım</th>
              <th>Ortalama</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {kayitlar.map((k) => (
              <Fragment key={k.kitapId}>
              <tr>
                <td>
                  <Link to={`/kitap/${k.kitapId}`}>{k.baslik}</Link>
                </td>
                <td>
                  <select value={k.durum} onChange={(e) => durumDegistir(k.kitapId, e.target.value as Durum)} aria-label="Raf">
                    {durumlar.map((d) => (
                      <option key={d} value={d}>
                        {durumEtiketi[d]}
                      </option>
                    ))}
                  </select>
                </td>
                <td>{tarih(k.baslamaTarihi)}</td>
                <td>{tarih(k.bitisTarihi)}</td>
                <td className="yildiz">{k.benimPuanim ? yildiz(k.benimPuanim) : '—'}</td>
                <td>{k.ortalamaPuan?.toFixed(2) ?? '—'}</td>
                <td>
                  <div className="satir">
                  {k.durum !== 'bitirildi' && (
                    <button className="ikincil" onClick={() => setBitirilen(bitirilen === k.kitapId ? null : k.kitapId)}>
                      Bitirdim…
                    </button>
                  )}
                  <button className="ikincil tehlike" onClick={() => cikar(k)}>
                    Çıkar
                  </button>
                  </div>
                </td>
              </tr>
              {bitirilen === k.kitapId && (
                <tr>
                  <td colSpan={7}>
                    <BitirVeDegerlendir
                      kitapId={k.kitapId}
                      bitti={() => {
                        setBitirilen(null)
                        yukle()
                      }}
                      iptal={() => setBitirilen(null)}
                    />
                  </td>
                </tr>
              )}
              </Fragment>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}
