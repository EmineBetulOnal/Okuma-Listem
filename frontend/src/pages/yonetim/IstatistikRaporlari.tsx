import '../../katalog.css'
import { useEffect, useState, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import {
  istatistik,
  type AktifOkur,
  type DnfKitap,
  type Ozet,
  type PopulerKitap,
  type TurOkuma,
} from '../../api/istatistik'
import { puanYazi } from '../../api/katalog'
import { tarih } from '../../api/reading'

const donemler: { gun?: number; ad: string }[] = [
  { gun: 30, ad: 'Son 30 gün' },
  { gun: 90, ad: 'Son 90 gün' },
  { gun: 365, ad: 'Son 1 yıl' },
  { gun: undefined, ad: 'Tüm zamanlar' },
]
const sayi = (n: number) => n.toLocaleString('tr-TR')
const yuzde = (n: number | null) => (n == null ? '—' : `%${String(n).replace('.', ',')}`)

// Yönetici › İstatistik Raporları (#10): en popüler kitaplar, en yüksek DNF oranı, tür bazında okuma,
// en aktif okurlar. Dönem seçimi dört raporun hepsine uygulanır; üstteki özet dönemden bağımsızdır.
export default function IstatistikRaporlari() {
  const [gun, setGun] = useState<number | undefined>(30)
  const [enAz, setEnAz] = useState(20)
  const [ozet, setOzet] = useState<Ozet | null>(null)
  const [populer, setPopuler] = useState<PopulerKitap[] | null>(null)
  const [dnf, setDnf] = useState<DnfKitap[] | null>(null)
  const [turler, setTurler] = useState<TurOkuma[] | null>(null)
  const [okurlar, setOkurlar] = useState<AktifOkur[] | null>(null)
  const [hata, setHata] = useState<string | null>(null)

  useEffect(() => {
    istatistik.ozet().then(setOzet).catch((e: Error) => setHata(e.message))
  }, [])

  useEffect(() => {
    setHata(null)
    const h = (e: Error) => setHata(e.message)
    setPopuler(null)
    setTurler(null)
    setOkurlar(null)
    istatistik.populer(gun).then(setPopuler).catch(h)
    istatistik.turler(gun).then(setTurler).catch(h)
    istatistik.aktifOkurlar(gun).then(setOkurlar).catch(h)
  }, [gun])

  useEffect(() => {
    setDnf(null)
    istatistik.dnf(gun, 10, enAz).then(setDnf).catch((e: Error) => setHata(e.message))
  }, [gun, enAz])

  const enCokTur = Math.max(1, ...(turler ?? []).map((t) => t.rafKaydi))

  return (
    <section>
      <h2>İstatistik Raporları</h2>

      {ozet && (
        <div className="raf-sayilari">
          <div><strong>{sayi(ozet.kitap)}</strong>kitap</div>
          <div><strong>{sayi(ozet.okuyucu)}</strong>okuyucu</div>
          <div><strong>{sayi(ozet.rafKaydi)}</strong>raf kaydı</div>
          <div><strong>{sayi(ozet.okunuyor)}</strong>şu an okunuyor</div>
          <div><strong>{sayi(ozet.bitirilen)}</strong>bitirildi</div>
          <div><strong>{yuzde(ozet.dnfOrani)}</strong>genel DNF oranı</div>
          <div><strong>{sayi(ozet.review)}</strong>review</div>
        </div>
      )}

      <div className="sekmeler" style={{ marginTop: '1rem' }}>
        {donemler.map((d) => (
          <button key={d.ad} className={d.gun === gun ? 'aktif' : ''} onClick={() => setGun(d.gun)}>
            {d.ad}
          </button>
        ))}
      </div>
      {hata && <p className="hata">{hata}</p>}

      <Rapor baslik="En popüler kitaplar" aciklama="Dönemde rafına ekleyen okur sayısı (okunacaklar dahil).">
        <table className="tablo">
          <thead>
            <tr>
              <th>#</th><th>Kitap</th><th>Okur</th><th>Okuyor</th><th>Bitirdi</th><th>Bıraktı</th><th>Puan</th>
            </tr>
          </thead>
          <tbody>
            {populer?.map((k, i) => (
              <tr key={k.kitapId}>
                <td>{i + 1}</td>
                <td><KitapAdi id={k.kitapId} baslik={k.baslik} yazarlar={k.yazarlar} /></td>
                <td><strong>{sayi(k.okurSayisi)}</strong></td>
                <td>{sayi(k.okuyan)}</td>
                <td>{sayi(k.bitiren)}</td>
                <td>{sayi(k.yarimBirakan)}</td>
                <td>{puanYazi(k.ortalamaPuan)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <Bos veri={populer} />
      </Rapor>

      <Rapor
        baslik="En yüksek DNF oranına sahip kitaplar"
        aciklama="DNF oranı = yarım bırakan / (bitiren + yarım bırakan). Dönem: bitirme ya da bırakma günü."
        sag={
          <label className="not">
            En az{' '}
            <select value={enAz} onChange={(e) => setEnAz(Number(e.target.value))}>
              {[5, 10, 20, 50].map((n) => (
                <option key={n} value={n}>{n}</option>
              ))}
            </select>{' '}
            bitiren/bırakan
          </label>
        }
      >
        <table className="tablo">
          <thead>
            <tr><th>#</th><th>Kitap</th><th>DNF oranı</th><th>Bıraktı / Başlayan</th><th>Puan</th></tr>
          </thead>
          <tbody>
            {dnf?.map((k, i) => (
              <tr key={k.kitapId}>
                <td>{i + 1}</td>
                <td><KitapAdi id={k.kitapId} baslik={k.baslik} yazarlar={k.yazarlar} /></td>
                <td><strong>{yuzde(k.dnfOrani)}</strong></td>
                <td>{k.yarimBirakan} / {k.baslayan}</td>
                <td>{puanYazi(k.ortalamaPuan)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <Bos veri={dnf} mesaj="Bu dönemde eşiği geçen kitap yok; eşiği düşürmeyi deneyin." />
      </Rapor>

      <Rapor
        baslik="Tür bazında okuma"
        aciklama="Türdeki kitapların dönemde durumu değişen raf kayıtları. Bir kitap birden çok türde olabildiği için toplamlar genel toplamdan büyüktür."
      >
        <table className="tablo">
          <thead>
            <tr>
              <th>Tür</th><th style={{ width: '22%' }}>Raf kaydı</th><th>Okur</th><th>Bitirilen</th><th>DNF</th>
              <th>Puan</th><th>Kitap</th><th>İlgilenen</th>
            </tr>
          </thead>
          <tbody>
            {turler?.map((t) => (
              <tr key={t.turId}>
                <td><Link to={`/kitap-ara?turId=${t.turId}`}>{t.ad}</Link></td>
                <td>
                  <div className="yatay-cubuk">
                    <span className="cubuk">
                      <span style={{ width: `${(100 * t.rafKaydi) / enCokTur}%` }} />
                    </span>
                    <span>{sayi(t.rafKaydi)}</span>
                  </div>
                </td>
                <td>{sayi(t.okurSayisi)}</td>
                <td>{sayi(t.bitirilen)}</td>
                <td>{yuzde(t.dnfOrani)}</td>
                <td>{puanYazi(t.ortalamaPuan)}</td>
                <td>{sayi(t.kitapSayisi)}</td>
                <td>{sayi(t.ilgilenenOkur)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <Bos veri={turler} />
      </Rapor>

      <Rapor baslik="En aktif okurlar" aciklama="Dönemde bitirdiği kitap sayısı; eşitlikte okunan sayfa.">
        <table className="tablo">
          <thead>
            <tr><th>#</th><th>Okur</th><th>Bitirilen</th><th>Sayfa</th><th>Review</th><th>Aldığı beğeni</th><th>Son giriş</th></tr>
          </thead>
          <tbody>
            {okurlar?.map((o, i) => (
              <tr key={o.kullaniciId}>
                <td>{i + 1}</td>
                <td>
                  {o.kullaniciAdi}
                  {o.adSoyad && <div className="not">{o.adSoyad}</div>}
                </td>
                <td><strong>{sayi(o.bitirilen)}</strong></td>
                <td>{sayi(o.okunanSayfa)}</td>
                <td>{sayi(o.review)}</td>
                <td>{sayi(o.aldigiBegeni)}</td>
                <td>{tarih(o.sonGiris)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        <Bos veri={okurlar} />
      </Rapor>
    </section>
  )
}

function Rapor({ baslik, aciklama, sag, children }: { baslik: string; aciklama: string; sag?: ReactNode; children: ReactNode }) {
  return (
    <div style={{ marginBottom: '2rem' }}>
      <div className="satir">
        <h3 style={{ marginBottom: '0.25rem' }}>{baslik}</h3>
        {sag && <span className="sag">{sag}</span>}
      </div>
      <p className="not" style={{ marginTop: 0 }}>{aciklama}</p>
      {children}
    </div>
  )
}

function Bos({ veri, mesaj = 'Bu dönemde veri yok.' }: { veri: unknown[] | null; mesaj?: string }) {
  if (veri === null) return <p className="not">Yükleniyor…</p>
  return veri.length === 0 ? <p className="not">{mesaj}</p> : null
}

function KitapAdi({ id, baslik, yazarlar }: { id: number; baslik: string; yazarlar: string | null }) {
  return (
    <>
      <Link to={`/kitap/${id}`}>{baslik}</Link>
      {yazarlar && <div className="not">{yazarlar}</div>}
    </>
  )
}
