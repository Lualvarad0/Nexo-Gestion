import { DestroyRef, Directive, ElementRef, afterNextRender, inject } from '@angular/core';

@Directive({ selector: '[nxCompleteRows]' })
export class CompleteRows {
  private readonly host: HTMLElement = inject(ElementRef).nativeElement;
  private readonly destroy = inject(DestroyRef);

  constructor() {
    afterNextRender(() => {
      const element = this.host;
      const fit = () => {
        const limit = element.getBoundingClientRect().bottom;
        const rows = element.querySelectorAll<HTMLElement>('[data-fit-row]');
        let shown = 0;
        for (const row of rows) {
          const visible = row.getBoundingClientRect().bottom <= limit + 0.5;
          row.style.visibility = visible ? '' : 'hidden';
          if (visible) shown++;
        }
        element.classList.toggle('no-complete-rows', shown === 0);
      };
      const resize = new ResizeObserver(fit);
      resize.observe(element);
      const mutations = new MutationObserver(fit);
      mutations.observe(element, { childList: true, subtree: true, characterData: true });
      this.destroy.onDestroy(() => {
        resize.disconnect();
        mutations.disconnect();
      });
      fit();
    });
  }
}
