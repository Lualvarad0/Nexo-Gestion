# Inicio del propietario · Pendientes

## Checklist

- [x] T1 · Sidebar por grupos, permisos, selector y contadores.
- [x] T2 · Ayuda, cuenta, Mi día y altura compacta.
- [ ] T3 · Inicio según el rol.
- [ ] T4 · Encabezado, periodo y sucursal.
- [ ] T5 · Indicadores y API de resumen.
- [ ] T6 · Ingresos, meta mensual y taller.
- [ ] T7 · Necesita tu decisión.
- [ ] T8 · Equipo y caja.
- [ ] T9 · Responsive, API real y regresión del técnico.

## Línea base · 1366×768

Playwright abrió la maqueta local y la aplicación publicada en localhost:8080 con el propietario de TecnoSur. Capturas en `Front/.angular/propietario/maqueta-antes.png` y `Front/.angular/propietario/app-antes.png`.

- La app agrupaba los enlaces en General y Operación. La maqueta pone Inicio primero y usa Clientes y ventas, Taller, Inventario y Negocio. El selector mostraba el rol y la maqueta muestra ciudad y sucursales.
- La app mostraba Mi día y tres enlaces de soporte. La maqueta concentra el soporte en un menú ascendente y deja visible el rol en la cuenta.
- La portada actual mostraba Agendar visita, Registrar equipo y datos personales de taller. La maqueta muestra filtros de periodo y sucursal, cinco indicadores, ingresos diarios apilados, taller, decisiones, equipo y caja.
- El CSS de la maqueta usa tarjetas con radio de 12 px, títulos de 15 y 22 px, y compacta el menú por debajo de 760 px. Su JavaScript representa días futuros en gris, alterna el periodo y cierra el menú de ayuda con Esc o clic fuera.

## Verificación de T1 y T2

- Docker Compose publicó API y web en localhost:8080. Pasó el lint de Angular. La compilación conservó las advertencias de presupuesto del paquete inicial y de platform.css.
- Playwright verificó los once enlaces completos y sin superposición a 1366×640, el menú ascendente, navegación con flechas, cierre con Esc y devolución del foco. Contraído, el menú abrió a la derecha. La captura está en `Front/.angular/propietario/sidebar-1366x640.png`.
- TecnoSur mostró Guayaquil, tres sucursales activas y 42 órdenes abiertas con sus datos reales. La diferencia de cantidad de sucursales respecto a la maqueta viene de los datos de TecnoSur.
- El propietario y el administrador no mostraron Mi día. El técnico conservó Mi día y Mis órdenes de trabajo.

## Estado para retomar

- T3 · El punto de entrada es `Front/src/app/app.routes.ts`, ruta hija `inicio`. El panel y sus tarjetas están en `Front/src/app/features/home/home-page.{ts,html,css}`. El siguiente paso es extraer la tarjeta reutilizable y elegir el nuevo componente con el rol activo, incluidos los cambios de empresa que conservan la ruta.
- T4–T5 · Falta conectar filtros de periodo y sucursal en la URL a consultas por empresa y zona horaria. Los módulos de ventas y servicio ya tienen consultas separadas en `Back/src/Nexo.Application/Sales/Sales.cs` y `Back/src/Nexo.Application/Service/ServiceOrders.cs`.
- T6 · Falta ingresos, taller y meta. La migración de `Empresa.MetaMensual` queda pendiente junto con su aplicación y prueba.
- T7 · La búsqueda en Front y Back no encontró un flujo existente de aprobación de descuentos por límite del vendedor. Mantener esa regla como pendiente hasta que exista un flujo de aprobación. Faltan las demás decisiones y sus acciones.
- T8 · Faltan equipo y caja.
- T9 · Faltan el responsive del tablero nuevo y la comparación con la maqueta a las cuatro resoluciones.
