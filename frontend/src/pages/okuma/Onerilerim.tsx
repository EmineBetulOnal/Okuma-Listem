import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { onerilerim, rafaKoy, type OneriYaniti } from '../../api/reading'
import ListeyeEkle from '../../components/ListeyeEkle'

// Önerilerim (#14): benzer okurların beğendiği, henüz rafımda olmayan kitaplar.
// Benzer okur = aynı kitaplara 4+ puan vermiş ve ortak ilgi türü olan okur. Skor = o okurlarla
// ortak beğenilen kitap sayılarının toplamı. Varsayılan kaynak materialized view'dır (hızlı,
// son yenilemedeki durum); "Şimdi hesapla" view'dan anlık hesaplar.
export default function Onerilerim() {
  const [canli, setCanli] = useState(false)
  const [veri, setVeri] = useState<OneriYaniti | null>(null)
  const [eklenenler, setEklenenler] = useState<Set<number>>(new Set())
  const [hata, setHata] = useState<string | null>(null)

  const yukle = useCallback(() => {
    setHata(null)
    onerilerim(canli).then(setVeri).catch((e: Error) => setHata(e.message))
  }, [canli])
  useEffect(() => {
    yukle()
  }, [yukle])

  const rafaEkle = async (kitapId: number) => {
    try {
      await rafaKoy(kitapId, 'TBR')
      setEklenenler((s) => new Set(s).add(kitapId))
    } catch (err) {
      setHata((err as Error).message)
    }
  }

  return (
    <section>
      <h2>Önerilerim</h2>

      <div className="satir" style={{ marginBottom: '1rem' }}>
        <span className="not">
          {veri?.kaynak === 'canli'
            ? 'Şu anki okumalarına göre hesaplandı.'
            : veri?.yenilenmeTarihi && `Öneriler ${new Date(veri.yenilenmeTarihi).toLocaleString('tr-TR')} itibarıyla.`}
        </span>
        <button className="ikincil" onClick={() => setCanli((c) => !c)}>
          {canli ? 'Kayıtlı önerilere dön' : 'Şimdi hesapla'}
        </button>
      </div>

      {hata && <p className="hata">{hata}</p>}
      {veri === null && !hata && <p className="not">Yükleniyor…</p>}
      {veri && !veri.ilgiTuruVar && (
        <p className="not">
          Öneri için profilinden en az bir ilgi türü seçmelisin. Öneriler, ortak türleri sevdiğin okurlardan gelir.
        </p>
      )}
      {veri?.ilgiTuruVar && veri.oneriler.length === 0 && (
        <p className="not">
          Henüz öneri yok. Kitaplara puan verdikçe (4–5 yıldız) senin gibi okuyanlar bulunur ve öneriler çıkar.
        </p>
      )}

      {veri && veri.oneriler.length > 0 && (
        <table className="tablo">
          <thead>
            <tr>
              <th>#</th>
              <th>Kitap</th>
              <th title="Senin gibi okuyanların ortak beğeni sayılarının toplamı">Skor</th>
              <th>Öneren okur</th>
              <th>Ortalama</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {veri.oneriler.map((o, i) => (
              <tr key={o.kitapId}>
                <td className="not">{i + 1}</td>
                <td>
                  <Link to={`/kitap/${o.kitapId}`}>{o.baslik}</Link>
                </td>
                <td>{o.skor}</td>
                <td>{o.onerenOkurSayisi}</td>
                <td>{o.ortalamaPuan?.toFixed(2) ?? '—'}</td>
                <td>
                  <div className="satir">
                    {eklenenler.has(o.kitapId) ? (
                      <span className="not">Rafında ✓</span>
                    ) : (
                      <button className="ikincil" onClick={() => rafaEkle(o.kitapId)}>
                        Okunacaklara ekle
                      </button>
                    )}
                    <ListeyeEkle kitapId={o.kitapId} eklendi={() => setEklenenler((s) => new Set(s).add(o.kitapId))} />
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  )
}
