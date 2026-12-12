import { ChangeDetectionStrategy, Component, computed, ElementRef, HostListener, input, output, signal, viewChild } from '@angular/core';
import { LucideDynamicIcon } from '@lucide/angular';
import { ICONS } from '../../shared/icons';

const groups = [
  { name: 'Acceso', hint: 'Entrar y controlar sesiones', icon: ICONS.doorEnter, tone: 'violet', actions: [
    ['support', 'Entrar como soporte'], ['owner', 'Entrar como propietario'],
    ['sessions', 'Cerrar todas las sesiones'], ['twofactor', 'Exigir verificación en dos pasos'],
  ] },
  { name: 'Usuarios', hint: 'Usuarios e invitaciones', icon: ICONS.users, tone: 'blue', actions: [
    ['usuarios', 'Ver y editar usuarios'], ['invitaciones', 'Gestionar invitaciones'],
    ['transfer', 'Transferir propiedad'], ['password', 'Restablecer contraseña de un usuario'],
  ] },
  { name: 'Plan y cobros', hint: 'Plan y límites contratados', icon: ICONS.package, tone: 'green', actions: [
    ['plan', 'Cambiar plan'], ['invitaciones', 'Ajustar límite de usuarios'],
    ['discount', 'Dar días gratis o descuento'], ['payments', 'Ver facturas y pagos'],
  ] },
  { name: 'Módulos', hint: 'Funciones del espacio', icon: ICONS.box, tone: 'cyan', actions: [
    ['modulos', 'Encender o apagar módulos'], ['experiment', 'Activar funciones en prueba'], ['whatsapp', 'Conectar número de WhatsApp'],
  ] },
  { name: 'Datos', hint: 'Exportación y respaldos', icon: ICONS.inbox, tone: 'amber', actions: [
    ['datos', 'Exportar resumen de la empresa'], ['import', 'Importar clientes o productos'],
    ['backup', 'Crear respaldo ahora'], ['restore', 'Restaurar un respaldo'],
  ] },
  { name: 'Estado de la cuenta', hint: 'Acciones que cortan el servicio', icon: ICONS.warning, tone: 'red', actions: [
    ['suspend', 'Suspender'], ['archive', 'Archivar'], ['delete', 'Eliminar definitivamente'],
  ] },
];

const shortcuts = [
  { id: 'password', label: 'Restablecer contraseña', icon: ICONS.lock },
  { id: 'invitaciones', label: 'Ampliar usuarios', icon: ICONS.users },
  { id: 'datos', label: 'Exportar resumen', icon: ICONS.inbox },
  { id: 'sessions', label: 'Cerrar sesiones', icon: ICONS.history },
  { id: 'discount', label: 'Dar días gratis', icon: ICONS.calendar },
];

const normalize = (value: string) => value.toLowerCase().normalize('NFD').replace(/\p{Diacritic}/gu, '').trim();

@Component({
  selector: 'nx-company-control-summary',
  imports: [LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-control-summary.html',
  styleUrl: './company-control-summary.css',
})
export class CompanyControlSummary {
  readonly name = input.required<string>();
  readonly active = input.required<boolean>();
  readonly daily = input.required<number[]>();
  readonly health = input.required<{ text: string; tone: string }[]>();
  readonly activate = output<string>();
  protected readonly groups = groups;
  protected readonly shortcuts = shortcuts;
  protected readonly icons = ICONS;
  protected readonly search = viewChild.required<ElementRef<HTMLInputElement>>('search');
  protected readonly query = signal('');
  protected readonly expanded = signal(false);
  protected readonly focused = signal(-1);
  protected readonly hits = computed(() => {
    const terms = normalize(this.query()).split(/\s+/);
    return this.query().trim() ? groups.flatMap(group => group.actions)
      .filter(action => terms.every(term => normalize(action[1]).includes(term))) : [];
  });
  protected readonly max = computed(() => Math.max(1, ...this.daily()));

  protected available(id: string): boolean {
    return (['support', 'owner'].includes(id) && this.active()) ||
      ['usuarios', 'invitaciones', 'tecnica', 'datos', 'plan', 'modulos', 'suspend', 'archive', 'password'].includes(id);
  }

  protected select(id: string): void {
    if (!this.available(id)) return;
    this.expanded.set(false);
    this.query.set('');
    this.focused.set(-1);
    this.activate.emit(id);
  }

  protected update(value: string): void {
    this.query.set(value);
    this.expanded.set(true);
    this.focused.set(this.hits().findIndex(action => this.available(action[0])));
  }

  protected keys(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      this.expanded.set(false);
      return;
    }
    const hits = this.hits();
    if (!hits.length || !['ArrowDown', 'ArrowUp', 'Enter'].includes(event.key)) return;
    event.preventDefault();
    this.expanded.set(true);
    if (event.key === 'Enter') {
      const action = hits[this.focused()];
      if (action) this.select(action[0]);
      return;
    }
    const available = hits.flatMap((action, index) => this.available(action[0]) ? [index] : []);
    if (!available.length) return;
    const current = available.indexOf(this.focused());
    const next = current < 0 && event.key === 'ArrowUp' ? available.length - 1 :
      (current + (event.key === 'ArrowDown' ? 1 : -1) + available.length) % available.length;
    this.focused.set(available[next]);
    document.getElementById('company-action-' + available[next])?.scrollIntoView({ block: 'nearest' });
  }

  @HostListener('document:keydown', ['$event'])
  protected shortcut(event: KeyboardEvent): void {
    const target = event.target;
    if (event.key !== '/' || event.ctrlKey || event.altKey || event.metaKey ||
      (target instanceof HTMLElement && target.closest('input, textarea, select, [contenteditable], [role="dialog"]')) ||
      document.querySelector('[aria-modal="true"]')) return;
    event.preventDefault();
    this.search().nativeElement.focus();
  }
}
