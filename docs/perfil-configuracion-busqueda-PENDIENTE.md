# Perfil, configuración y búsqueda · pendientes

## A · Layout y seguridad
- [x] Verificar header sin cuenta en escritorio y móvil, acceso Nuevo preservado y visitas con el nombre Visitas en sitio.
- [x] Verificar menú CDK del pie en expandido, riel y drawer. Avatar o iniciales, nombre, correo, empresa, rol, enlaces Perfil, Preferencias y Configuración solo administradores, atajos ?, Ctrl+K, /, Ctrl+B y N. Escape, foco, flechas, clic fuera y revocar sesión al salir.
- [x] Proteger las rutas actuales de Configuración con toast y redirección a Inicio; aplicar la directiva de rol y la policy de empresa en lectura/escritura. Exponer entrega y pagos en GET /api/v1/configuracion/servicio/publica.
- [ ] Completar el endpoint público con umbrales, garantía, tipos y abonos cuando exista el contrato completo en C. Probar por navegador la redirección y el menú.
- [x] Verificar ConfirmDialogService CDK, foco seguro, hoja móvil, HasUnsavedChanges/CanDeactivate, beforeunload y lint contra diálogos nativos.

## B · Mi perfil
- [ ] Backend de datos propios y administración: nombre, ciudad, nacimiento, teléfono E.164 verificado, foto y firma; restringir correo, cargo y cédula validada al administrador. Foto cuadrada 400px ≤2 MB sin EXIF, firma PNG recortada reutilizada en comprobantes. Teléfono por WhatsApp, código 6 dígitos, vence 10 min y máximo 5 intentos; verificar antes de cambiarlo.
- [ ] Seguridad: contraseña actual y nueva de ≥8 caracteres con mayúscula, número y símbolo; revocar otras sesiones; TOTP con QR y códigos de respaldo; listar y revocar sesiones con actividad, dispositivo y ubicación aproximada si disponible.
- [ ] Notificaciones y preferencias: 7 eventos (visita y orden asignadas, presupuesto aprobado, respuesta soporte, devolución herramienta, reponer kit y resumen diario) × Nexo/correo/WhatsApp; No molestar por defecto 20:00–07:00 afecta canales externos. Tema, sidebar contraído, pantalla inicial, vista del tablero y Recientes aplicados al iniciar.
- [ ] Perfil con URL /datos, /seguridad, /notificaciones, /preferencias, /empresas. Encabezado avatar, rol, empresa y correo; pestañas con subrayado. Foto y firma táctil; datos bloqueados explicados; fortaleza de contraseña y respaldo 2FA; sesiones; tabla de canales y horario; miniaturas de tema y preferencias; empresas, sucursales, fecha de alta, permisos y cambio de empresa.
- [ ] Estado de edición transversal, barra fija de guardado y confirmación al salir, actualizar avatar/nombre en sidebar. Pruebas de contraseña, verificación, sesiones, preferencias y navegador.

## C · Configuración técnica
- [ ] Modelo por empresa con RowVersion y seed: prefijo y secuencia (mayor a última orden), días de entrega 3, garantía 90, reparación sin aprobación, umbrales 3/7 con rojo mayor; comprobante (título, A5/A4/Ticket80, copias, logo, 12 flags, abandono 90, condiciones y pie); avisos por WhatsApp y frecuencia/máximo del retiro; pagos y mínimo fijo/porcentaje (mayor de ambos).
- [ ] GET/PUT configuración con 409; POST/DELETE logo ≤300KB PNG/JPG/WebP 400px; PDF prueba sin guardar con la plantilla real. Validar variables permitidas en servidor (empresa, dias_abandono, dias_garantia, telefono_empresa en condiciones; cliente, equipo, codigo, saldo, enlace_seguimiento, empresa, horario en avisos).
- [ ] CRUD y activación de tipos/campos; conservar tipos globales y personalizar por copia, chips, campos dinámicos, orden arrastrable y secretos cifrados.
- [ ] Ruta /app/configuracion/servicio-tecnico con URL /ordenes, /comprobante, /recordatorios, /pagos. Cards, encabezado con rol, pestañas subrayadas. Numeración y barra proporcional; formato, copias, logo y 12 switches; variables con inserción al cursor; vista previa en vivo compartida con real (hoja dividida, ticket 80, PDF prueba); avisos con burbuja y pagos/abonos.
- [ ] Estado transversal, barra fija, validación y foco, conflicto CDK, guard de cambios. Integrar recepción, tablero y PDF real; caché invalidada al guardar y job de avisos (wa.me como alternativa). Pruebas de umbrales, variables, concurrencia y ticket real.

## D · Paleta global
- [x] Overlay arriba 12vh y 660px, campo enfocado sin encabezado, Esc, pie de atajos y conteo. Abrir clic, Ctrl+K, Cmd+K y /; cerrar con Esc/fondo/elección y restaurar foco. Móvil pantalla completa con Cancelar.
- [x] Estado inicial: cinco Recientes del sidebar, acciones y destinos filtrados por rol.
- [ ] Ampliar los metadatos compartidos de Recientes para mostrar subtítulo e indicador de estado; actualmente conserva título y ruta.
- [ ] Búsqueda 200ms por único endpoint: grupos Órdenes, Clientes, Equipos por serie, Inventario y Visitas, 4 por grupo (20 filtrado), totales, chips oscuros con Tab/Shift+Tab, resaltado seguro y ver todos. Prioridad exacta y sin duplicar por código, serie, identificación y teléfono +593; lector + Enter. Acciones contextuales sin resultados.
- [ ] Navegación ↑/↓/Enter y mouse, combobox/listbox con opción activa y aria-live, registrar recientes. Backend tenant y permisos, normalización de tildes/caso/teléfono, índices y pruebas de búsqueda exacta, acentos, +593 y aislamiento.

## Verificación transversal
- [ ] Revisar 1920×1000, 1366×768, 390×844; una columna, pestañas desplazables, barra guardado, 44 px táctiles, inputs de 16px, tabs con flechas, switches reales, foco y estados anunciados.
- [ ] E2E: posiciones de cuenta y configuración URL/403; perfil foto/teléfono/contraseña/preferencias; ticket real con formato guardado; paleta y aislamiento por empresa. Anotar archivos, migraciones aplicadas y configuración de rol, WhatsApp y 2FA.

## Decisiones

## Notas para continuar
- Ejecutar npm run lint y npm run build en Front. Backend en ../Back. Mantener los cambios existentes de otros módulos al preparar los commits.

### A · Implementación verificada
- app.routes.ts, guards.ts, if-role.ts y company-sidebar.{ts,html,css}: ruta canónica protegida, redirección desde /tecnica, menú según rol y enlace de perfil marcado. Se conserva el menú CDK existente. Preferencias abre /app/perfil/preferencias desde B.
- SettingsEndpoints.cs, AppUser.cs y DependencyInjection.cs: policy AdministradorEmpresa exige empresa activa en token y rol CompanyOwner o CompanyAdmin. Las sesiones delegadas de soporte quedan excluidas. El rol se asigna desde Equipo y permisos por un propietario o administrador, según las reglas existentes. Se conserva /settings/print-profile para que el personal siga imprimiendo documentos.
- SettingsTests.cs: seis pruebas pasaron, incluyendo 403 para técnicos y gerentes sin rol de administrador, acceso del administrador y lectura de datos operativos por un técnico. Angular y lint verificados.
- ConfirmDialogService, guard reutilizable, foco seguro, hoja móvil y no-alert ya estaban implementados. No se crearon migraciones en A. Se usa el prefijo de API existente /api/v1 y el prefijo de directivas nx.

### B · Base del perfil
- [x] profile-page.ts, profile-contracts.ts, app.routes.ts y sidebar: cinco pestañas accesibles y enlazables en el área de empresa, estado de edición compartido entre Datos y Notificaciones, barra de cambios y guard al salir. Preferencias abre desde el menú y controla el sidebar del navegador.
- [x] Profile.cs, ProfileHandlers.cs y ProfileTests.cs: el PUT ignora cédula, cargo y teléfono incluso si el cliente incluye esos valores; ya admite nacimiento. Contraseña repetida en pantalla y símbolo requerido en servidor. Pasaron cuatro pruebas de integración y lint/build de Angular.
- Se conserva el mínimo existente de 10 caracteres y la exigencia de minúscula; evita debilitar la política de Identity.
- La preferencia general de correo usa el contrato anterior. El colapso del sidebar sigue siendo local hasta contar con preferencias persistentes por usuario. La foto, la firma, la verificación del teléfono y la matriz de canales siguen pendientes. Aprovechar los endpoints y la URI de autenticador de Identity para extender el flujo de respaldo 2FA. No se requiere migración para este corte.

### C · Navegación y reglas operativas
- [x] settings-page.{ts,html}, service-board-api.ts y app.routes.ts: cuatro pestañas en la URL, foco y flechas. Se conserva Inventario en Configuración general. Órdenes permite ajustar umbrales, garantía y reparación sin aprobación con el endpoint del tablero existente.
- [x] SettingsEndpoints.cs y Settings.cs: publicar umbrales y garantía; guardar un comprobante o tarifa conserva las preferencias del tablero y Servicio en sitio. Compilan Angular y la API, lint y seis pruebas de Settings en verde.
- La garantía usa los 30 días existentes mientras se define la migración de valores por defecto. El tablero conserva su validación (rojo mayor a ámbar, hasta 365 días). Numeración, catálogo, formatos y el guardado único requieren completar C.

### D · Paleta y verificación
- [x] company-header.{ts,html}, search-palette.{ts,html,css} y company-sidebar.ts: CDK Dialog, búsqueda a 200 ms, Ctrl+K/Cmd+K y /, navegación de opciones y filtros, coincidencia exacta y Enter durante el debounce, resaltado por fragmentos, búsqueda contextual y destinos por permisos.
- [x] GlobalSearch.cs y SearchEndpoints.cs: órdenes, clientes, equipos por serie, inventario y visitas con cuatro resultados por grupo, veinte al filtrar, conteos y selección exacta. Reutiliza las columnas e índices existentes del directorio para nombre sin tildes y teléfono. Órdenes, serie e inventario usan coincidencia sin mayúsculas; quedan pendientes los índices normalizados en esas entidades.
- [x] GlobalSearchTests.cs comprueba orden exacta, Clínica sin tildes, teléfonos nacionales e internacionales y aislamiento entre TecnoSur y Climatec. Visitas aplica el alcance del técnico.
- [x] profile-settings-search.spec.ts y perfil.spec.ts: Chrome comprobó que el propietario accede a las cuatro pestañas, que el técnico se redirige, que los cambios del perfil sobreviven a un cambio de pestaña y que el código exacto se abre con Enter. También pasó la prueba de las tres posiciones del menú de cuenta.
- [x] Evidencia a 1920×1000 y 1366×768 con paleta superior y navegación lateral, y a 390×844 con paleta a pantalla completa, pestañas desplazables y cards de una columna. Informes en Front/.angular/perfil-configuracion-{busqueda,layout}-evidencia.
- Angular y API compilaron, lint pasó y las dos pruebas de búsqueda pasaron. Docker actualizado en localhost:8080. El bundle inicial de producción supera el presupuesto de 650 kB (810,69 kB). Sin migraciones nuevas.

### Cuenta de plataforma
- [x] platform-header.{ts,html}, platform-sidebar.{ts,html,css}, platform-mobile-nav.{ts,html} y platform-account.ts trasladan el menú del superadministrador al pie. En móvil usa la barra inferior propia de plataforma. Se preservan Perfil de plataforma y el cierre de sesión sin abrir búsquedas ni configuración de empresas desde esa área.
- Chrome comprobó el menú de plataforma hacia arriba en escritorio y móvil, a la derecha en riel y la devolución del foco. Lint y build de producción pasaron.

### Encabezado de Mi perfil
- [x] profile-page.ts: avatar circular de 68 px, nombre, rol y empresa con correo. La fecha de creación se muestra en Seguridad para evitar competir con el nombre en móvil. Verificados build y lint.
- TOTP actual: en Mi perfil → Seguridad y sesiones, agrega la clave que genera Identity a una app autenticadora y confirma con el código de seis dígitos. Queda pendiente completar el QR visual, la descarga de códigos de respaldo y el flujo de desactivación.
- El teléfono permanece de solo lectura. El OTP de WhatsApp requiere un proveedor y la implementación del desafío temporal en el servidor; los enlaces wa.me existentes sirven para conversaciones manuales.

### Cierre de esta iteración
- La verificación conjunta final pasó 4/4 en Chrome con el build de producción desplegado en localhost:8080. Informe actualizado en Front/.angular/perfil-configuracion-final-evidencia/index.html. Backend: 6 pruebas de Configuración, 4 de Perfil y 2 de Búsqueda. Bundle inicial final: 810,65 kB (el presupuesto es 650 kB).
- Las tareas compuestas sin marcar retienen los requisitos pendientes. Retomar por B (foto, firma, teléfono y preferencias persistentes), seguir por C (modelo completo, PDF y avisos) y luego completar D (metadatos e índices).

### Archivos de esta iteración
- Back/src/Nexo.Api/Modules/SearchEndpoints.cs
- Back/src/Nexo.Api/Modules/SettingsEndpoints.cs
- Back/src/Nexo.Application/Identity/Profile.cs
- Back/src/Nexo.Application/Search/GlobalSearch.cs
- Back/src/Nexo.Application/Settings/Settings.cs
- Back/src/Nexo.Domain/Platform/CompanySettings.cs
- Back/src/Nexo.Infrastructure/DependencyInjection.cs
- Back/src/Nexo.Infrastructure/Identity/AppUser.cs
- Back/src/Nexo.Infrastructure/Identity/ProfileHandlers.cs
- Back/tests/Nexo.Api.IntegrationTests/GlobalSearchTests.cs
- Back/tests/Nexo.Api.IntegrationTests/ProfileTests.cs
- Back/tests/Nexo.Api.IntegrationTests/SettingsTests.cs
- Front/e2e/inventario-taller.spec.ts
- Front/e2e/perfil.spec.ts
- Front/e2e/profile-settings-search.spec.ts
- Front/src/app/api/service/service-board-api.ts
- Front/src/app/app.routes.ts
- Front/src/app/core/auth/guards.ts
- Front/src/app/core/auth/if-role.ts
- Front/src/app/features/profile/profile-page.ts
- Front/src/app/features/settings/settings-page.html
- Front/src/app/features/settings/settings-page.ts
- Front/src/app/interfaces/profile/profile-contracts.ts
- Front/src/app/layout/company/header/company-header.html
- Front/src/app/layout/company/header/company-header.ts
- Front/src/app/layout/company/header/search-palette.css
- Front/src/app/layout/company/header/search-palette.html
- Front/src/app/layout/company/header/search-palette.ts
- Front/src/app/layout/company/sidebar/company-sidebar.css
- Front/src/app/layout/company/sidebar/company-sidebar.html
- Front/src/app/layout/company/sidebar/company-sidebar.ts
- Front/src/app/layout/platform/header/platform-header.html
- Front/src/app/layout/platform/header/platform-header.ts
- Front/src/app/layout/platform/mobile-nav/platform-mobile-nav.html
- Front/src/app/layout/platform/mobile-nav/platform-mobile-nav.ts
- Front/src/app/layout/platform/sidebar/platform-account.ts
- Front/src/app/layout/platform/sidebar/platform-sidebar.css
- Front/src/app/layout/platform/sidebar/platform-sidebar.html
- Front/src/app/layout/platform/sidebar/platform-sidebar.ts
- docs/perfil-configuracion-busqueda-PENDIENTE.md
