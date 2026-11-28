// Tüm servis çağrıları gateway üzerinden /api/<servis>/... yoluyla yapılır.
const STORAGE_KEY = 'okuma-listem.kullanici'

/** Token süresi dolmuş ya da hesap silinmişse yayılır; AuthProvider oturumu kapatır. */
export const OTURUM_DUSTU = 'okuma-listem:oturum-dustu'

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const raw = localStorage.getItem(STORAGE_KEY)
  const oturum = raw ? (JSON.parse(raw) as { token?: string; kullaniciAdi?: string }) : undefined

  const res = await fetch(`/api${path}`, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...(oturum?.token ? { Authorization: `Bearer ${oturum.token}` } : {}),
      // GEÇİCİ (#3 gelene kadar): token yokken servisler okuyucuyu kullanıcı adından bulur.
      // Yalnızca Development ortamındaki servisler bu başlığı dikkate alır.
      ...(!oturum?.token && oturum?.kullaniciAdi ? { 'X-Kullanici-Adi': oturum.kullaniciAdi } : {}),
      ...init.headers,
    },
  })
  if (!res.ok) {
    if (res.status === 401 && raw) window.dispatchEvent(new Event(OTURUM_DUSTU))
    const problem = await res.json().catch(() => null)
    throw new Error(problem?.title ?? `${res.status} ${res.statusText}`)
  }
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T)
}
