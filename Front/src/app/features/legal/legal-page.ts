import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { BrandMark } from '../../layout/shared/brand';

interface LegalDocument {
  title: string;
  intro: string;
  sections: { title: string; text: string }[];
}

/** Textos base: deben pasar por revisión legal antes de publicarse (ver docs/primer-ingreso-PENDIENTE.md). */
const DOCUMENTS: Record<'terms' | 'privacy', LegalDocument> = {
  terms: {
    title: 'Términos de uso',
    intro: 'Condiciones para usar Nexo Gestión, desarrollado por Cornerstone Develop en Guayaquil, Ecuador.',
    sections: [
      { title: 'Tu cuenta', text: 'Tu acceso es personal. Cuida tu contraseña y avísanos si crees que alguien más la conoce. Cada empresa decide quién entra a su espacio y con qué permisos.' },
      { title: 'Uso del servicio', text: 'Usa Nexo Gestión para administrar tu negocio y respeta la ley. La empresa responde por la información que registra y por contar con autorización de sus clientes para guardar sus datos.' },
      { title: 'Tu información', text: 'Los datos que registras son de tu empresa. No los usamos para otros fines ni los compartimos con otras empresas.' },
      { title: 'Plan y disponibilidad', text: 'El plan contratado define los límites de uso. Podemos hacer mantenimientos y mejoras; si un cambio te afecta, lo avisaremos.' },
    ],
  },
  privacy: {
    title: 'Política de privacidad',
    intro: 'Qué datos guardamos cuando usas Nexo Gestión y para qué.',
    sections: [
      { title: 'Qué guardamos', text: 'Tu nombre, correo, celular y rol; los accesos a tu cuenta (fecha, dispositivo e IP) y la información que tu empresa registra.' },
      { title: 'Para qué', text: 'Para darte acceso, enviarte los avisos que elijas, proteger tu cuenta y dejar constancia de los cambios importantes.' },
      { title: 'Correos', text: 'Contamos si los correos de Nexo se abren y si se usa su botón, para saber si llegan bien. No vendemos ni compartimos esa información.' },
      { title: 'Quién puede verlos', text: 'Las personas autorizadas de tu empresa. El soporte de Nexo solo entra a un espacio dejando registrado el motivo y la duración.' },
      { title: 'Tus derechos', text: 'Puedes pedir acceso, corrección o eliminación de tus datos personales escribiendo al soporte o a la persona que administra tu empresa.' },
    ],
  },
};

@Component({
  selector: 'nx-legal-page',
  imports: [BrandMark],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="mx-auto flex max-w-[720px] flex-col gap-5 px-4 py-10">
      <div class="flex items-center gap-2.5 font-display text-lg font-bold"><nx-brand-mark [size]="32" /> Nexo Gestión</div>
      <h1 class="m-0 text-2xl">{{ document.title }}</h1>
      <p class="muted m-0">{{ document.intro }}</p>
      @for (section of document.sections; track section.title) {
        <section><h2 class="m-0 mb-1 text-base">{{ section.title }}</h2><p class="m-0">{{ section.text }}</p></section>
      }
    </main>
  `,
})
export class LegalPage {
  protected readonly document = DOCUMENTS[inject(ActivatedRoute).snapshot.data['document'] as 'terms' | 'privacy'];
}
