// Tüm servis çağrıları gateway üzerinden /api/<servis>/... yoluyla yapılır.
const STORAGE_KEY = 'okuma-listem.kullanici'

/** Token süresi dolmuş ya da hesap silinmişse yayılır; AuthProvider oturumu kapatır. */
export const OTURUM_DUSTU = 'okuma-listem:oturum-dustu'

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const raw = localStorage.getItem(STORAGE_KEY)
  const token = raw ? (JSON.parse(raw) as { token?: string }).token : undefined

  const res = await fetch(`/api${path}`, {
    ...init,
    headers: {
      'Content-Type': 'application/json',
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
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
