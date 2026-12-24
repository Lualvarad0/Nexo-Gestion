# Planes y límites

Maqueta: `docs/maquetas/maqueta-planes.html` (versión por plan). Rama `planes-limites`, desde `primer-ingreso`. Un commit por tarea. QA en 8081; 8080 no se toca.

- [x] PL1 Modelo de plan, semilla y migración.
- [x] PL2 Suscripción de empresa y diálogo de asignar o cambiar plan, con motivo, Auditoría y correo al propietario.
- [x] PL3 Interruptor de cobros activos en la franja, apagado por defecto. «Cobrado este mes» y lo que entraría salen solo de planes pagados.
- [x] PL4 Límites aplicados: módulos, usuarios con gracia, sucursales, espacio de fotos y órdenes por mes. Avisos al propietario y en «Requiere tu atención». Vencimientos con la tarea `plan-rules`, cada hora.
- [x] PL5 Página por plan: franja, pestañas, detalle, comparación, lista con filtros, crear y editar planes, gracia configurable e historial. El aviso del panel abre la pestaña con la empresa buscada.
- [x] PL6 «Plan y límites» en la Configuración de la empresa: condiciones, uso y qué incluye, sin precios ni datos de pago. «Mejorar mi plan» abre un ticket de soporte.
- [x] PL7 Pruebas y capturas a 1440 y 390, en `docs/capturas/planes`. Las empresas de la página en las capturas son datos de ejemplo con los números de la maqueta.

## Qué se tomó de lo existente
K7 de `configuracion-PENDIENTE.md` seguía sin hacer: no había nada propio que continuar. Se reutiliza lo que ya funcionaba alrededor:
- La pestaña y la ruta «Plan y límites» de la Configuración (`/app/configuracion/plan`).
- El cupo de usuarios por empresa (`InvitationUserLimit`), que sigue mandando sobre el del plan, y su bloqueo al invitar.
- Los módulos por empresa (`DisabledModules`) y el filtro que ya los oculta. El plan se suma como tope.
- «Requiere tu atención», el aviso de capacidad del resumen y las decisiones del propietario.
- La Auditoría (`company.plan_changed`), de donde sale también el historial del plan.
- Las plantillas de correo editables y el envío de avisos a la empresa.
- El panel: el ingreso estimado ahora usa los precios de la página de planes. `Platform:PlanPrices` desaparece, hay una sola fuente.

## Diferencias con la maqueta
- **Básico incluye Inventario.** En la maqueta no lo trae, pero hoy para vender hace falta un producto con stock. Para volver a la maqueta: Planes y límites → Básico → Editar → desmarcar «Inventario y bodegas». Los datos se conservan.

## Qué cubren las pruebas (PL7)
- Servidor (`PlansTests`, `PlanLimitsTests`): asignar sin motivo falla, «Pagado» bloqueado con cobros apagados, vencimiento de cortesía y prueba según su regla, gracia y tope de usuarios, módulos ocultos, precio con aviso de 30 días.
- Navegador (`planes.spec.ts`): conteos por pestaña y filtro, búsqueda, precio anual, sin desplazamiento horizontal, asignar con motivo e historial, aviso al editar el precio y la vista del propietario.

## Para tener en cuenta
- Activar los cobros permite elegir «Pagado», pero no cobra: todavía no hay pasarela de pago.
- Con cobros apagados, un precio nuevo rige de inmediato y sin correo. Con cobros activos se avisa con 30 días.
- «Permisos por sucursal» aparece en los planes, pero esa función aún no existe.
- Las empresas que ya estaban quedan como «Pagado» en el plan que tenían. Al cambiar de plan se borra el cupo propio de la empresa.
