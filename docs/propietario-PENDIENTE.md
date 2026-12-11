# Inicio del propietario · Pendientes

## Checklist

- [x] T1 · Sidebar por grupos, permisos, selector y contadores.
- [x] T2 · Ayuda, cuenta, Mi día y altura compacta.
- [x] T3 · Inicio según el rol.
- [x] T4 · Encabezado, periodo y sucursal.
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

## Verificación de T3

- Angular en Windows pasó de **840,72 kB** a **841,03 kB** de paquete inicial (+0,31 kB), y de 138,77 kB a 138,83 kB de transferencia estimada. En Docker pasó de 843,12 kB a 843,43 kB. Permanece la advertencia del presupuesto inicial.
- La ruta selecciona el panel por rol antes de cargarlo. Los dos paneles comparten tarjeta y saludo. Los chunks de ruta del service worker pasan a descargarse bajo demanda para evitar la precarga del panel del propietario.
- Playwright contra localhost:8080 confirmó que propietario y administrador ven el panel, que el técnico conserva Mi día y su inicio, y que el navegador del técnico no pidió el chunk del propietario. Capturas en `Front/.angular/propietario/t3-propietario-1366x768.png` y `Front/.angular/propietario/t3-tecnico-1366x768.png`.
- La sesión real de Carla cambió de TecnoSur (Gerente general) a Climatec Andina (Supervisor) conservando la página y la URL. Los datos existentes no tienen una membresía activa multicompañía que cruce entre el panel de propietario y el panel anterior. Ambos destinos se verificaron con sesiones reales separadas.
- Compilaron Front y Back y pasó lint. EF desde localhost:5433 confirmó las 30 migraciones aplicadas hasta `20261210070000_GrantServerErrorAccess` y el modelo coincide con la última migración.

## Verificación de T4

- El inicio del propietario muestra el saludo en la zona horaria de su empresa, la antigüedad del resumen y los filtros Hoy, Semana y Mes (predeterminado), con un selector de sucursal. El filtro de fecha aplica al movimiento del periodo y el recuento de órdenes abiertas representa el estado actual de la sucursal.
- Playwright verificó el estado inicial, el cambio de periodo y sucursal con solicitudes reales, y la persistencia al recargar la URL. La API respondió 400 para una sucursal fuera de la lista activa y 403 para una sesión técnica. Se verificó el botón Nuevo en el header y la ausencia de accesos duplicados en la portada.
- Compilaron API y web con Docker Compose, compiló Back en Windows y pasó lint. Capturas T4 en `Front/.angular/propietario/t4-propietario-1366x768.png` y `Front/.angular/propietario/t4-maqueta-1366x768.png`.

## Estado para retomar

- T5 · Continuar en `Back/src/Nexo.Application/Home/OwnerHome.cs` con `OwnerHomeHandler` y el endpoint de `Back/src/Nexo.Api/Modules/OwnerHomeEndpoints.cs`. El resumen actual solo devuelve ventas del periodo, saldo de esas ventas y órdenes abiertas/listas. Completar el contrato con los cinco KPI, la comparación al mismo punto del periodo anterior y la policy `PropietarioOAdministrador`. Los datos de ventas, órdenes e ingresos se cruzan por la empresa del token y, cuando corresponde, por sucursal. Extender `Front/src/app/features/home/owner-home-page.html` con las cinco tarjetas y sus destinos filtrados.
- T6 · Falta ingresos, taller y meta. La migración de `Empresa.MetaMensual` queda pendiente junto con su aplicación y prueba.
- T7 · La búsqueda en Front y Back no encontró un flujo existente de aprobación de descuentos por límite del vendedor. Aprobación de descuentos · fuera de alcance. No se muestra esa fila. Faltan presupuestos sin respuesta, productos bajo el mínimo, equipos sin retirar y uso del plan, con sus acciones.
- T8 · Faltan equipo y caja.
- T9 · Faltan el responsive del tablero nuevo y la comparación con la maqueta a las cuatro resoluciones.
