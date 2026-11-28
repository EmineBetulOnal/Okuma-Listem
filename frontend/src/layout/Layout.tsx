import { NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import type { MenuOgesi } from '../menu'

export default function Layout({ menu }: { menu: MenuOgesi[] }) {
  const { kullanici, cikisYap } = useAuth()
  return (
    <div className="layout">
      <aside className="sidebar">
        <h1 className="logo">Okuma Listem</h1>
        <nav>
          {menu.map((m) => (
            <NavLink key={m.yol} to={m.yol} className="nav-link">
              {m.baslik}
            </NavLink>
          ))}
        </nav>
        <div className="sidebar-alt">
          <NavLink to="/profilim" className="nav-link" title="Profil ve şifre">
            {kullanici?.kullaniciAdi} · {kullanici?.rol === 'yonetici' ? 'Yönetici' : 'Okuyucu'}
          </NavLink>
          <button onClick={cikisYap}>Çıkış</button>
        </div>
      </aside>
      <main className="icerik">
        <Outlet />
      </main>
    </div>
  )
}
