import { Injectable, signal } from '@angular/core';

export interface Toast {
  id: number;
  text: string;
  tone: 'ok' | 'err' | 'info';
}

@Injectable({ providedIn: 'root' })
export class Toaster {
  private next = 1;
  readonly items = signal<Toast[]>([]);

  show(text: string, tone: Toast['tone'] = 'ok'): void {
    const toast = { id: this.next++, text, tone };
    this.items.update((list) => [...list, toast]);
    setTimeout(() => this.dismiss(toast.id), 4500);
  }

  dismiss(id: number): void {
    this.items.update((list) => list.filter((t) => t.id !== id));
  }
}
