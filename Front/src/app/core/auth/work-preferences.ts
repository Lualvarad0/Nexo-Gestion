import { Injectable, signal } from '@angular/core';

export interface ProfileWorkOptions {
  collapsed: boolean;
  home: 'inicio' | 'servicio-tecnico' | 'visitas';
  board: 'bandeja' | 'lista';
  recents: boolean;
}

const key = (id: string) => 'nexo.profile.work.' + id;

export function readProfileWork(id?: string): ProfileWorkOptions | null {
  if (!id) return null;
  try {
    const saved = JSON.parse(localStorage.getItem(key(id)) ?? 'null');
    if (!saved || !['inicio', 'servicio-tecnico', 'visitas'].includes(saved.home) ||
      !['bandeja', 'lista'].includes(saved.board) || typeof saved.collapsed !== 'boolean' ||
      typeof saved.recents !== 'boolean') return null;
    return saved;
  } catch {
    return null;
  }
}

@Injectable({ providedIn: 'root' })
export class ProfileWorkPreferences {
  private readonly current = signal<{ id: string; value: ProfileWorkOptions } | null>(null);

  read(id?: string): ProfileWorkOptions | null {
    const current = this.current();
    return current && current.id === id ? current.value : readProfileWork(id);
  }

  save(id: string, value: ProfileWorkOptions): void {
    try {
      localStorage.setItem(key(id), JSON.stringify(value));
      localStorage.setItem('nexo.servicio.vista', value.board);
    } catch { /* Se conserva durante la sesión. */ }
    this.current.set({ id, value });
  }
}
