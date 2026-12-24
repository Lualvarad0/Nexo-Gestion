import { describe, expect, it } from 'vitest';
import { SECTIONS, changesIn, grouped, search } from './settings-data';

describe('Configuración de la plataforma', () => {
  it('reparte 13 apartados en 4 grupos', () => {
    expect(SECTIONS).toHaveLength(13);
    expect(grouped(SECTIONS).map((g) => [g.label, g.items.length])).toEqual([['Plataforma', 4], ['Seguridad', 2], ['Servidor (AWS)', 5], ['Para ti', 2]]);
    expect(new Set(SECTIONS.map((s) => s.slug)).size).toBe(13);
  });

  it('busca sin importar tildes ni el orden de las palabras', () => {
    const found = (text: string) => search(SECTIONS, text).map((s) => s.slug);
    expect(found('auditoria')).toContain('copias');
    expect(found('GMAIL')).toEqual(['correo']);
    expect(found('soporte modo')).toContain('soporte');
    expect(found('  ')).toHaveLength(13);
    expect(found('zzz')).toEqual([]);
  });

  it('cuenta cada ajuste cambiado y las listas como uno', () => {
    expect(changesIn({ a: 1, b: null }, { a: 1 })).toBe(0);
    expect(changesIn({ a: 1, list: ['x'] }, { a: 2, list: ['x', 'y'] })).toBe(2);
    expect(changesIn({ channels: { service: { push: true, email: true } } }, { channels: { service: { push: false, email: false } } })).toBe(2);
  });
});
