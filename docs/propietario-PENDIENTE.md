# Inicio del propietario · Pendientes

## Checklist

- [x] T1 · Sidebar por grupos, permisos, selector y contadores.
- [ ] T2 · Ayuda, cuenta, Mi día y altura compacta.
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
