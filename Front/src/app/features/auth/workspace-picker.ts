import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import { AuthStore } from '../../core/auth/auth-store';
import { BrandMark, CompanyLogo } from '../../layout/shared/brand';
import { ICONS } from '../../shared/icons';
import { COMPANY_STATUS } from '../../shared/labels';
import { StatusBadge, Toaster } from '../../shared/ui';

@Component({
  selector: 'nx-workspace-picker',
  imports: [LucideDynamicIcon, BrandMark, CompanyLogo, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './auth.css',
  template: `
    <div class="picker">
      <div class="w-full max-w-[480px]">
        <div class="mb-6 flex items-center gap-2.5 font-display text-lg font-bold"><nx-brand-mark [size]="32" /> Nexo Gestión</div>
        <h1 class="m-0 mb-1 text-2xl">Elige tu espacio de trabajo</h1>
        <p class="muted mt-0 mb-5">Hola, {{ auth.user()?.fullName }}. Perteneces a varias empresas; sus datos se mantienen separados.</p>
        <div class="flex flex-col gap-2.5">
          @for (w of auth.session()?.workspaces; track w.id) {
            <button class="ws-option" [disabled]="w.status !== 'Active' || busy()" (click)="choose(w.id)">
              <nx-company-logo [slug]="w.slug" [initials]="w.logoInitials" [background]="w.logoBackground" />
              <span class="min-w-0 flex-1"><b class="block">{{ w.name }}</b><span class="small muted">{{ w.roleName }}</span></span>
              @if (w.status !== 'Active') {
                <nx-status [look]="status[w.status]" />
              } @else if (w.id === auth.workspace()?.id) {
                <span class="small muted">Último usado</span>
              }
              <svg [lucideIcon]="icons.chevronRight" class="size-4 text-ink-2" aria-hidden="true"></svg>
            </button>
          }
        </div>
      </div>
    </div>
  `,
})
export class WorkspacePicker {
  protected readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toaster = inject(Toaster);
  protected readonly icons = ICONS;
  protected readonly status = COMPANY_STATUS;
  protected readonly busy = signal(false);

  protected async choose(companyId: string): Promise<void> {
    this.busy.set(true);
    try {
      if (companyId !== this.auth.workspace()?.id) await this.auth.switchCompany(companyId);
      await this.router.navigateByUrl('/app');
    } catch (error) {
      this.toaster.show((error as Error).message, 'err');
    } finally {
      this.busy.set(false);
    }
  }
}
