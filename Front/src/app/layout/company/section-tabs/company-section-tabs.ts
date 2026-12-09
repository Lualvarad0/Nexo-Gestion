import { RouterLink, RouterLinkActive, Router, NavigationEnd } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { LucideDynamicIcon } from '@lucide/angular';
import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { filter, map } from 'rxjs';
import type { NavModule, Section } from '../../../core/navigation';

@Component({
  selector: 'nx-company-section-tabs',
  imports: [RouterLink, RouterLinkActive, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-section-tabs.html',
  styles: ':host { display: contents; }',
})
export class CompanySectionTabs {
  private readonly router = inject(Router);
  readonly current = input.required<NavModule | null>();
  readonly sections = input.required<Section[]>();
  private readonly url = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );

  /** Una pestaña con `also` también queda activa en sus rutas hermanas. */
  protected alsoActive(section: Section): boolean {
    const module = this.current();
    if (!module || !section.also?.length) return false;
    const path = this.url().split('?')[0];
    return section.also.some((p) => path === `/app/${module.path}/${p}` || path.startsWith(`/app/${module.path}/${p}/`));
  }
}
