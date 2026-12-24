import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, ElementRef, afterRenderEffect, computed, effect, inject, linkedSignal, signal, untracked, viewChild } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LucideCircleMinus, LucideDynamicIcon, LucideGift, LucideImage, LucideLifeBuoy, LucideMinus } from '@lucide/angular';
import { forkJoin } from 'rxjs';
import { PlatformApi } from '../../../api/platform';
import type { CompanyItem, PlatformPlan } from '../../../interfaces/platform';
import { CompanyLogo } from '../../../layout/shared/brand';
import { todayInEcuador } from '../../../shared/date';
import { ICONS } from '../../../shared/icons';
import { LoadError, Loading } from '../../../shared/ui';
import { GraceDialog } from './grace-dialog';
import { PlanDialog } from './plan-dialog';
import { PlanEditor } from './plan-editor';
import { PlanHistory } from './plan-history';
import { chargeText, isOver, matches, pays, tags, used, type PlanFilter } from './plan-list';
import { PlanStrip } from './plan-strip';
import { price, shortDate } from './plan-text';

const SHOWN = 8;
const FILTERS: [PlanFilter, string][] = [['all', 'Todas'], ['limit', 'Al límite'], ['courtesy', 'Cortesía'], ['trial', 'En prueba'], ['suspended', 'Suspendidas']];
const plain = (text: string): string => text.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase();
const limit = (value: number | null): string => value === null ? 'Sin límite' : String(value);

/** Una página por plan: qué incluye a la izquierda y sus empresas a la derecha. */
@Component({
  selector: 'nx-platform-plans',
  imports: [CdkMenu, CdkMenuItem, CdkMenuTrigger, CompanyLogo, FormsModule, GraceDialog, LoadError, Loading, LucideDynamicIcon, PlanDialog, PlanEditor, PlanHistory, PlanStrip, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './plans-page.html',
  styleUrl: './plans-page.css',
})
export class PlansPage {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly params = toSignal(this.route.queryParamMap, { requireSync: true });
  private readonly tabsBox = viewChild<ElementRef<HTMLElement>>('tabs');
  protected readonly icons = ICONS;
  protected readonly gift = LucideGift.icon;
  protected readonly minus = LucideCircleMinus.icon;
  protected readonly minusPlain = LucideMinus.icon;
  protected readonly money = price;
  /** Todo se lee junto para que los conteos cuadren. Las empresas de prueba no vienen. */
  protected readonly data = rxResource({ stream: () => forkJoin({ plans: this.api.plans(), billing: this.api.billing(), companies: this.api.companies() }) });
  protected readonly yearly = signal(false);
  protected readonly assigning = signal<CompanyItem | null>(null);
  protected readonly history = signal<CompanyItem | null>(null);
  protected readonly grace = signal(false);
  protected readonly editing = signal<{ plan: PlatformPlan | null; companies: number } | null>(null);

  private readonly companies = computed(() => (this.data.value()?.companies ?? []).filter((c) => c.status !== 'Archived' && !c.isTest)
    .sort((a, b) => a.name.localeCompare(b.name, 'es', { sensitivity: 'base' })));
  /** 'todas', 'sin-plan' o la clave de un plan. */
  protected readonly selected = computed(() => {
    const key = this.params().get('plan');
    return key === 'sin-plan' || this.data.value()?.plans.some((p) => p.key === key) ? key! : 'todas';
  });
  protected readonly plan = computed(() => this.data.value()?.plans.find((p) => p.key === this.selected()) ?? null);
  protected readonly courtesy = computed(() => this.companies().filter((c) => c.subscription?.payment === 'Courtesy').map((c) => c.name));
  protected readonly overCount = computed(() => this.companies().filter(isOver).length);
  protected readonly tabItems = computed(() => {
    const plans = this.data.value()?.plans ?? [];
    const item = (key: string, name: string, color: string, text: string, list: CompanyItem[], income = '') => ({
      key, name, color, price: text, count: list.length, income, over: list.filter(isOver).length, courtesy: list.filter((c) => matches(c, 'courtesy')).length,
    });
    return [
      item('todas', 'Todas', '#141a2b', `${plans.length} planes`, this.companies()),
      ...plans.map((p) => {
        const list = this.of(p.key);
        return item(p.key, p.name, p.color, this.yearly() ? `${price(p.yearlyPrice)} / año` : `${price(p.monthlyPrice)} / mes`, list, ` · ${price(list.filter(pays).length * p.monthlyPrice)}/mes`);
      }),
      item('sin-plan', 'Sin plan', '#d97706', 'no pueden activarse', this.of('sin-plan')),
    ];
  });
  protected readonly comparison = computed(() => {
    const plans = this.data.value()?.plans ?? [];
    return plans.length ? this.limits(plans[0]).map((l, i) => ({ label: l.label, values: plans.map((p) => this.limits(p)[i].value) })) : [];
  });

  private readonly base = computed(() => this.of(this.selected()));
  protected readonly filter = linkedSignal<string, PlanFilter>({ source: this.selected, computation: () => 'all' });
  protected readonly query = linkedSignal<string, string>({ source: this.selected, computation: () => '' });
  protected readonly showAll = linkedSignal<string, boolean>({ source: () => `${this.selected()} ${this.filter()} ${this.query()}`, computation: () => false });
  protected readonly filters = computed(() => FILTERS.map(([key, label]) => ({ key, label, count: this.base().filter((c) => matches(c, key)).length })).filter((f) => f.key === 'all' || f.count));
  protected readonly filtered = computed(() => {
    const query = plain(this.query().trim());
    return this.base().filter((c) => matches(c, this.filter()) && (!query || plain(`${c.name} ${c.legalName}`).includes(query)));
  });
  protected readonly rows = computed(() => {
    const { plans, billing } = this.data.value()!;
    const today = todayInEcuador();
    return (this.showAll() ? this.filtered() : this.filtered().slice(0, SHOWN)).map((company) => {
      const plan = plans.find((p) => p.key === company.plan);
      return {
        company, plan, tags: tags(company), used: used(company), percent: company.userLimit ? Math.min(100, (used(company) / company.userLimit) * 100) : 0,
        charge: chargeText(company, plan, billing.active, today),
        initials: company.logoInitials || company.name.split(/\s+/).map((w) => w[0]).join('').slice(0, 2).toUpperCase(),
      };
    });
  });
  protected readonly listTitle = computed(() => this.plan() ? `Empresas en ${this.plan()!.name}` : this.selected() === 'sin-plan' ? 'Empresas sin plan' : 'Todas las empresas');

  constructor() {
    // Un aviso del panel llega con la empresa: se abre su pestaña con ella ya buscada.
    effect(() => {
      const id = this.params().get('empresa');
      const company = id ? this.companies().find((c) => c.id === id) : null;
      if (!company) return;
      const key = company.plan ?? 'sin-plan';
      if (this.selected() !== key) this.select(key, id);
      else untracked(() => this.query.set(company.name));
    });
    afterRenderEffect(() => {
      this.selected();
      const box = this.tabsBox()?.nativeElement;
      const tab = box?.querySelector<HTMLElement>('[aria-selected=true]');
      if (box && tab) box.scrollLeft = tab.offsetLeft - box.offsetLeft - (box.clientWidth - tab.offsetWidth) / 2;
    });
  }

  private of(key: string): CompanyItem[] {
    return this.companies().filter((c) => key === 'todas' || (key === 'sin-plan' ? !c.plan : c.plan === key));
  }

  protected count(key: string): number {
    return this.of(key).length;
  }

  protected select(key: string, empresa: string | null = null): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: { plan: key === 'todas' ? null : key, empresa }, replaceUrl: true });
  }

  protected move(event: KeyboardEvent): void {
    const keys = this.tabItems().map((t) => t.key);
    const at = keys.indexOf(this.selected());
    const to = { ArrowRight: (at + 1) % keys.length, ArrowLeft: (at - 1 + keys.length) % keys.length, Home: 0, End: keys.length - 1 }[event.key];
    if (to === undefined) return;
    event.preventDefault();
    this.select(keys[to]);
    this.tabsBox()?.nativeElement.querySelectorAll<HTMLElement>('[role=tab]')[to].focus();
  }

  protected limits(p: PlatformPlan) {
    return [
      { icon: ICONS.users, label: 'Usuarios', value: limit(p.maxUsers) },
      { icon: ICONS.store, label: 'Sucursales', value: limit(p.maxBranches) },
      { icon: LucideImage.icon, label: 'Fotos y PDF', value: p.storageGb === null ? 'Sin límite' : `${p.storageGb} GB` },
      { icon: LucideLifeBuoy.icon, label: 'Soporte', value: `${p.supportHours} h` },
      // Solo ocupa lugar cuando algún plan limita las órdenes.
      ...(this.data.value()?.plans.some((x) => x.ordersPerMonth !== null) ? [{ icon: ICONS.wrench, label: 'Órdenes al mes', value: limit(p.ordersPerMonth) }] : []),
    ];
  }

  protected saving(p: PlatformPlan): string {
    const months = p.monthlyPrice ? 12 - p.yearlyPrice / p.monthlyPrice : 0;
    return months >= 1 && Number.isInteger(months) ? ` (${months} ${months === 1 ? 'mes' : 'meses'} gratis)` : '';
  }

  protected round(value: number): number {
    return Math.round(value * 100) / 100;
  }

  protected date(iso: string): string {
    return shortDate(new Date(Date.parse(iso) - 5 * 3_600_000).toISOString());
  }

  /** «Cambiar plan» y «Dar cortesía» abren el mismo diálogo, que empieza en Cortesía. */
  protected assign(company: CompanyItem): void {
    this.assigning.set(company);
  }

  protected edited(plan: PlatformPlan): void {
    this.editing.set(null);
    this.data.reload();
    this.select(plan.key);
  }
}
