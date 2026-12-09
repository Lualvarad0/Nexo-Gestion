import { isStaleChunkError, reloadOnceForUpdate } from './app-updates';

describe('recuperación tras publicar una versión nueva', () => {
  it('reconoce el error de una sección que ya no existe', () => {
    expect(isStaleChunkError(new TypeError('Failed to fetch dynamically imported module: http://x/chunk-B8fIxU-I.js'))).toBe(true);
    expect(isStaleChunkError(new Error('Otro error'))).toBe(false);
  });

  it('recarga una sola vez para no entrar en un ciclo', () => {
    const data = new Map<string, string>();
    const storage = { getItem: (k: string) => data.get(k) ?? null, setItem: (k: string, v: string) => void data.set(k, v) };
    let reloads = 0;
    expect(reloadOnceForUpdate(storage, () => reloads++)).toBe(true);
    expect(reloadOnceForUpdate(storage, () => reloads++)).toBe(false);
    expect(reloads).toBe(1);
  });
});
