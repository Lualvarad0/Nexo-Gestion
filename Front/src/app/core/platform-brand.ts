import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';

export interface PublicBrand {
  name: string;
  color: string;
  logo: string | null;
  showDeveloper: boolean;
  supportEmail: string;
  supportWhatsApp: string | null;
}

/** Marca de la plataforma: se usa antes de iniciar sesión, así que no depende de ella. Si no carga, queda la de Nexo. */
@Injectable({ providedIn: 'root' })
export class PlatformBrand {
  private readonly http = inject(HttpClient);
  readonly value = signal<PublicBrand>({ name: 'Nexo Gestión', color: '#2563eb', logo: null, showDeveloper: true, supportEmail: '', supportWhatsApp: null });
  /** Nulo con el color de Nexo: los tonos del sistema ya están afinados para ese azul. */
  readonly color = computed(() => (this.value().color === '#2563eb' ? null : this.value().color));
  readonly style = computed(() => {
    const color = this.color();
    return color && {
      '--color-brand': color, '--color-brand-hover': `color-mix(in srgb, ${color} 82%, black)`,
      '--color-brand-50': `color-mix(in srgb, ${color} 8%, white)`, '--color-brand-100': `color-mix(in srgb, ${color} 18%, white)`,
    };
  });

  constructor() {
    this.load();
  }

  load(): void {
    this.http.get<PublicBrand>('/api/v1/public/brand').subscribe({ next: (brand) => brand?.name && this.value.set(brand), error: () => undefined });
  }
}
