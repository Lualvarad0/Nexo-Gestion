import { Directive, TemplateRef, ViewContainerRef, effect, inject, input } from '@angular/core';
import type { CompanyRole } from '../../interfaces/auth';
import { AuthStore } from './auth-store';

@Directive({ selector: '[nxSiRol]' })
export class IfRole {
  readonly nxSiRol = input.required<CompanyRole | readonly CompanyRole[]>();

  constructor() {
    const auth = inject(AuthStore);
    const template = inject(TemplateRef<unknown>);
    const container = inject(ViewContainerRef);
    effect(() => {
      const expected = this.nxSiRol();
      const role = auth.workspace()?.role;
      const allowed = !auth.support() && !!role &&
        (typeof expected === 'string' ? role === expected : expected.includes(role));
      if (allowed && !container.length) container.createEmbeddedView(template);
      if (!allowed && container.length) container.clear();
    });
  }
}
