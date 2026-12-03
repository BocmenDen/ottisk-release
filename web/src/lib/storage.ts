const mem = new Map<string, string>();

function raw(): Storage | null {
  try { const s = window.localStorage; s.getItem('_'); return s; } catch { return null; }
}

export const store = {
  get<T>(key: string): T | null {
    try {
      const v = raw()?.getItem(key) ?? mem.get(key) ?? null;
      return v === null ? null : (JSON.parse(v) as T);
    } catch { return null; }
  },
  set(key: string, value: unknown): void {
    const v = JSON.stringify(value);
    mem.set(key, v);
    try { raw()?.setItem(key, v); } catch {   }
  },
  remove(key: string): void {
    mem.delete(key);
    try { raw()?.removeItem(key); } catch {   }
  },
};
