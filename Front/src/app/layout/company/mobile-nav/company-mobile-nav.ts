import { RouterLink, RouterLinkActive } from '@angular/router';
import { LucideDynamicIcon } from '@lucide/angular';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  signal,
  ElementRef,
  viewChild,
} from '@angular/core';
import type { NavModule } from '../../../core/navigation';
import { ICONS } from '../../../shared/icons';

@Component({
  selector: 'nx-company-mobile-nav',
  imports: [RouterLink, RouterLinkActive, LucideDynamicIcon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './company-mobile-nav.html',
  styleUrl: '../../shared/mobile-nav.css',
  host: { '(document:keydown.escape)': 'onEscape($event)' },
})
export class CompanyMobileNav {
  readonly modules = input.required<NavModule[]>();
  protected readonly icons = ICONS;
  private readonly moreButton = viewChild<ElementRef<HTMLButtonElement>>('moreButton');
  protected readonly moreOpen = signal(false);
  protected readonly primaryMobile = computed(() => this.modules().slice(0, 4));
  protected readonly otherMobile = computed(() => this.modules().slice(4));

  protected closeMore(): void {
    this.moreOpen.set(false);
    this.moreButton()?.nativeElement.focus();
  }

  protected onEscape(event: Event): void {
    if (event.defaultPrevented || !this.moreOpen()) return;
    event.preventDefault();
    this.closeMore();
  }
}
