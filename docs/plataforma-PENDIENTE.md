# Rediseño del panel de plataforma — pendiente

## Línea base (antes de cambios)
- [ ] Abrir `docs/maquetas/maqueta-plataforma.html` y revisar su CSS/JS. **Bloqueo:** ese archivo y la carpeta `docs/maquetas/` no están en el checkout. Se revisó como referencia parcial `Prototipo/Nexo Gestión · Prototipo.html` y su HTML/CSS/JS.
- [x] Levantar el frontend y capturar la maqueta disponible y `/plataforma` en 1366×768 con Playwright. Evidencia local en archivos ignorados: `Front/.angular/platform-mockup-1366x768.png` y `Front/.angular/platform-current-1366x768.png`. La app se abrió con respuestas API simuladas porque API y base de datos no están levantadas.
- [x] Anotar las diferencias observadas antes de modificar código.

## Checklist
- [x] T1 — Layout superadministrador. Archivos: `Front/src/app/core/navigation.ts`, `Front/src/app/core/auth/guards.ts`, `Front/src/app/app.routes.ts`, `Front/src/app/features/platform/platform.routes.ts`, `Front/src/app/features/platform/password-admin-page.ts`, `Front/src/app/features/platform/platform-status-page.ts` (nuevo), `Front/src/app/features/platform/platform-billing-page.ts` (nuevo), `Front/src/app/layout/platform/sidebar/platform-sidebar.{ts,html,css}`, `Front/src/app/layout/platform/header/platform-header.{ts,html,css}`, `Front/src/app/layout/platform/mobile-nav/platform-mobile-nav.{ts,html,css}`. Sidebar con identidad violeta, grupos y contadores; header limpio con búsqueda Ctrl+K, entorno, campana y Crear espacio; rutas antiguas redirigen; Facturación muestra Próximamente. El grupo de API `/api/v1/platform` ya exige policy `PlatformAdmin`; se añadió CanMatch además de CanActivate.
- [x] T2 — Encabezado del panel, fecha/hora local y filtro Hoy/7 días/30 días persistido en query params. Archivos: `Front/src/app/features/platform/dashboard-page.ts`, `Front/src/app/features/platform/platform.css`. Eliminados los botones repetidos; el periodo por defecto es 7 días y se sincroniza con `?periodo=`. El estado queda como “consultando…” hasta T3.
- [x] T3 — Estado del sistema y franja visible. Archivos: `Front/src/app/api/platform/platform-api.ts`, `Front/src/app/features/platform/platform-status-strip.ts` (nuevo), `Front/src/app/features/platform/platform-status-page.ts`, `Front/src/app/features/platform/dashboard-page.ts`, `Front/src/app/features/platform/platform.css`, `Back/src/Nexo.Api/Program.cs`, `Back/src/Nexo.Api/Modules/ModuleEndpoints.cs`, `Back/src/Nexo.Api/Modules/SupportEndpoints.cs`, `Back/src/Nexo.Api/Modules/PlatformSystemEndpoints.cs` (nuevo). Endpoint protegido `/api/v1/platform/status`, `SELECT 1`, configuración SMTP/WhatsApp/Hangfire, conexiones SignalR y caché 30 s; la UI actualiza cada 60 s si la pestaña está visible.
- [x] T4 — Indicadores por periodo con métricas de actividad, órdenes, tickets y usuarios. Archivos: `Back/src/Nexo.Application/Platform/PlatformSummary.cs` (nuevo), `Back/src/Nexo.Api/Modules/ModuleEndpoints.cs`, `Front/src/app/api/platform/platform-api.ts`, `Front/src/app/interfaces/platform/platform-contracts.ts`, `Front/src/app/interfaces/platform/index.ts`, `Front/src/app/features/platform/dashboard-page.ts`, `Front/src/app/features/platform/platform.css`. El resumen acepta 1d/7d/30d y las tarjetas enlazan a sus vistas.
- [ ] T5 — Atención prioritaria, invitaciones vencidas agrupadas, empresas al límite/suspendidas y errores 500 agrupados. Parcial en `Front/src/app/features/platform/dashboard-page.ts` y `Front/src/app/features/platform/platform.css`: lista actual de tickets abiertos, invitaciones vencidas agrupadas con confirmación de reenvío, empresas al límite y suspendidas, estado vacío. Pendiente endpoint consolidado, filtro de tickets sin respuesta >24 h, ErrorServidor + middleware y agrupación de errores 500.
- [x] T6 — Tarjeta de los cuatro tickets recientes con empresa, autor/último mensaje, tiempo relativo, no leídos y estado. Archivos: `Front/src/app/features/platform/dashboard-page.ts`, `Front/src/app/features/platform/platform.css`, `Front/src/app/features/support/support-api.ts`, `Back/src/Nexo.Application/Support/TicketService.cs`. Se añade filtro `recientes` al listado existente, manteniendo intacto el orden de prioridad de la bandeja.
- [ ] T7 — Panel de empresas con búsqueda, estados, ocultar pruebas, uso del plan, acciones y paginación del listado completo. Parcial: resumen convertido en tabla de 5 ordenadas por última actividad; API añade `city` y `lastActivity`, barras de uso, estado y acceso al detalle. Archivos: `Back/src/Nexo.Application/Platform/Platform.cs`, `Front/src/app/interfaces/platform/platform-contracts.ts`, `Front/src/app/features/platform/dashboard-page.ts`, `Front/src/app/features/platform/platform.css`. Pendiente: reenvío/reactivación directa en fila, ocultar pruebas con toggle, filtros/tabs contados y paginación server-side del directorio completo.
- [ ] T8 — Acceso de soporte con motivo/duración/solo lectura, sesión auditada, aviso al propietario, expiración y barra de salida.
- [ ] T9 — EsPrueba y migración de espacios de prueba; filtro provisional de T4 usa slugs E2E y nombre que contenga E2E hasta que exista la marca persistida.
- [ ] T10 — Gráfico mensual apilado real/prueba y aviso si predominan los espacios de prueba.
- [ ] T11 — Tarjeta de auditoría con cinco eventos, fechas relativas e internacionalización central de roles.
- [ ] T12 — Responsive y verificación/capturas finales Playwright a 1920×1000, 1366×768 y 390×844.

## Diferencias observadas antes de cambiar
- La maqueta indicada (`docs/maquetas/maqueta-plataforma.html`) no existe en este checkout. La captura usa la maqueta antigua `Prototipo/Nexo Gestión · Prototipo.html`; al reponer el archivo aprobado habrá que repetir la comparación.
- Sidebar: la referencia muestra una identidad de plataforma sencilla y navegación breve; la app tenía accesos planos a control, planes, contraseñas y crear espacio. No tenía los grupos Operación/Sistema/Comercial ni contadores.
- Header: la referencia antigua muestra controles mínimos; la app repetía «Nexo Gestión / Panel de plataforma» y no tenía búsqueda ni crear espacio en el header.
- Contenido: la app mostraba una alerta roja de invitación vencida y 4 métricas; pide alertas accionables agrupadas y 5 métricas coloreadas con selector temporal.
- Zona central: la app anteponía «Acceso a empresas» y «Cupos por revisar»; la referencia antigua solo mostraba gráfico de barras horizontales y auditoría. La maqueta nueva pide estado, soporte, directorio y gráfico mensual apilado.
- Auditoría: la app queda vacía con los datos de referencia simulados; la maqueta antigua contiene acciones recientes.
- La vista actual necesitaba scroll vertical en 1366×768; densidad y jerarquía no coinciden con la composición solicitada.

## Decisiones
- La base de datos de este checkout es PostgreSQL/Npgsql, no SQL Server; el chequeo usa `SELECT 1` con el proveedor existente. Correo, WhatsApp y Hangfire reflejan configuración, no una prueba de extremo a extremo.
- Tiempo real cuenta conexiones al hub de soporte existente; el backend no tiene un hub de servicio separado.
- La referencia exacta falta en el checkout; se usó la maqueta antigua de `Prototipo/` solo como comparación parcial. No se inventó contenido para sustituir el diseño ausente.
- El chip del entorno se infiere del hostname (`localhost` = Desarrollo, `*.vercel.app` = Pruebas, dominio personalizado = Producción), ya que el frontend estático no recibe `ASPNETCORE_ENVIRONMENT`.
- Facturación queda como Próximamente porque no hay módulo ni proveedor de pagos conectado.

## Notas para continuar
- El fragmento visual parcial de T5 compila y pasa lint, pero la tarea sigue sin marcar: completar primero el endpoint de atención y su persistencia de errores antes de considerarla hecha.
- T1 dejó `PlatformStatusPage` temporal para conectarla en T3 al endpoint real. T2 sincroniza el selector Hoy/7 días/30 días con `?periodo=`, actualiza fecha/hora cada minuto en America/Guayaquil y deja el estado pendiente de T3. Build y lint pasan tras T2; `platform.css` alcanza 10,79 kB frente al presupuesto de 10 kB. La búsqueda del header enruta por patrón a soporte, usuarios o empresas; no se creó un índice de búsqueda nuevo.
- Desde `Front/`: `npm.cmd run build` y `npm.cmd run lint`. Ambos pasan tras T1. Angular avisa que el bundle inicial (840,12 kB) supera el presupuesto de 650 kB; también hay una advertencia preexistente de `platform.css` (10,27 kB frente a 10 kB).
- API/DB no están ejecutándose en este equipo; las capturas iniciales interceptaron las llamadas de red con respuestas de ejemplo.
- Repositorio: Nexo Gestión, frontend Angular bajo `Front/`, backend .NET bajo `Back/`. No incluir archivos ajenos ya sin seguimiento.
- Revisar estado actual del árbol de Git antes de cada commit.
- Las migraciones EF Core deben generarse, aplicarse y verificarse completas en la misma tarea/commit.
