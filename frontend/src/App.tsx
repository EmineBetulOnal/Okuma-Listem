import { Navigate, Route, Routes } from 'react-router-dom'
import { useAuth } from './auth/AuthContext'
import { menuler } from './menu'
import Layout from './layout/Layout'
import GirisSayfasi from './pages/GirisSayfasi'
import YapimAsamasinda from './pages/YapimAsamasinda'
import KitapDetay from './pages/KitapDetay'

export default function App() {
  const { kullanici } = useAuth()

  if (!kullanici) {
    return (
      <Routes>
        <Route path="/giris" element={<GirisSayfasi />} />
        <Route path="*" element={<Navigate to="/giris" replace />} />
      </Routes>
    )
  }

  const menu = menuler[kullanici.rol]
  return (
    <Routes>
      <Route element={<Layout menu={menu} />}>
        {menu.map((m) => (
          <Route key={m.yol} path={m.yol} element={<YapimAsamasinda baslik={m.baslik} sorumlu={m.sorumlu} />} />
        ))}
        <Route path="/kitap/:id" element={<KitapDetay />} />
        <Route path="*" element={<Navigate to={menu[0].yol} replace />} />
      </Route>
    </Routes>
  )
}
