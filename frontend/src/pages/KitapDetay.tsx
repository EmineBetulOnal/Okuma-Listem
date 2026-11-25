import { useParams } from 'react-router-dom'

// Kitap Detayı sayfası (#9, Burak).
export default function KitapDetay() {
  const { id } = useParams()
  return (
    <section>
      <h2>Kitap #{id}</h2>
      <p className="not">Bu sayfa henüz yapılmadı (Burak · #9).</p>
    </section>
  )
}
