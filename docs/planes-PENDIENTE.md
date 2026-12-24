# Planes y límites

Maqueta: `docs/maquetas/maqueta-planes.html` (versión por plan). Rama `planes-limites`, desde `primer-ingreso`. Un commit por tarea. QA en 8081; 8080 no se toca.

- [x] PL1 Modelo de plan, semilla y migración.
- [x] PL2 Suscripción de empresa y diálogo de asignar o cambiar plan, con motivo, Auditoría y correo al propietario.
- [x] PL3 Interruptor de cobros activos en la franja, apagado por defecto. «Cobrado este mes» y lo que entraría salen solo de planes pagados.
- [x] PL4 Límites aplicados: módulos, usuarios con gracia, sucursales, espacio de fotos y órdenes por mes. Avisos al propietario y en «Requiere tu atención». Vencimientos con la tarea `plan-rules`, cada hora.
- [x] PL5 Página por plan: franja, pestañas, detalle, comparación, lista con filtros, crear y editar planes, gracia configurable e historial. El aviso del panel abre la pestaña con la empresa buscada.
- [x] PL6 «Plan y límites» en la Configuración de la empresa: condiciones, uso y qué incluye, sin precios ni datos de pago. «Mejorar mi plan» abre un ticket de soporte.
- [ ] PL7 Pruebas y capturas a 1440 y 390.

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
