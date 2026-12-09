# Servicio en sitio · pendientes

## Fase 0 · Cuenta
- [x] Quitar cuenta del header y conservar búsqueda, fecha, Nuevo, notificaciones y navegación móvil.
- [x] Botón de cuenta en pie, foto o iniciales, nombre, rol y empresa. Menú arriba expandido/drawer, a la derecha en riel con 260 px. Perfil, preferencias, configuración solo administradores, atajos con ?, cierre rojo. Flechas, Escape, clic fuera y devolución de foco.
- [x] Retirar configuración del sidebar; verificar Visitas en sitio y contador de hoy.

## Fase 1 · Entradas
- [x] Nuevo y Ctrl+K ofrecen Equipo recibido (N), Servicio en sitio, Nuevo cliente modal y Agendar visita sin orden, con permisos y rutas distintas. Menú Nuevo usa íconos en cuadros suaves.

## Fase 2 · API
- [x] Direcciones por cliente: alias, dirección, referencia, latitud/longitud, contacto/teléfono, principal. Migrar el campo anterior a principal y ofrecer GET/POST.
- [ ] Catálogo configurable por empresa con duración 90/120/30/60 y campos. Instalación: proveedor, conexión, puntos y metros. Mantenimiento: número y tipo de equipos. Retiro/entrega: orden lista o equipo nuevo. Revisión sin extras. Sugerencias de materiales y mano de obra.
- [ ] Visita guarda dirección usada, coordenadas, contacto, tipo, campos JSON, confirmación y recordatorio.
- [x] Disponibilidad real en Ecuador, inicio cada 30 minutos dentro del horario configurable 08:00–18:30; excluir visitas, bloqueos y horas pasadas. Indicar bloques ocupados y libres.
- [x] POST /api/servicio/en-sitio transaccional con orden, visita, reserva de kit o bodega y abono. Revalidar disponibilidad y 409; WhatsApp real o enlace wa.me. Empresa desde token. Pruebas de disponibilidad y transacción.

## Fases 3 y 4 · Asistente
- [x] Ruta actual y entradas desde Visitas y búsqueda; precarga clienteId/fecha. Una card centrada de 720px y cuatro pasos con progreso, validación por paso, foco y datos retenidos.
- [x] Cliente y lugar: consulta única servidor 300 ms, ficha e iniciales, alta rápida, direcciones principales u otra guardable, referencia, contacto, ubicación Maps.
- [ ] Trabajo: cuatro tipos en dos columnas, campos dinámicos, duración sugerida, detalle mínimo 10. Materiales sugeridos, búsqueda de inventario, kit/bodega, cantidades y precio.
- [x] Fecha: técnico, duración, días y datepicker, horas libres según API, bloques ocupados; borrar selección al cambiar datos.
- [ ] Confirmar: filas editables, valor y abono, saldo, plantilla WhatsApp con vista previa y recordatorio. Resultado con orden, visita, reservas y aviso. Manejar 409 y salida con diálogo propio.

## Fase 5 · Accesibilidad y verificación
- [x] Responsive, pasos semánticos, aria-live, errores descritos, controles de 44px e inputs 16px, pie sticky.
- [x] E2E escritorio/móvil, hora ocupada, menú cuenta en las tres ubicaciones, exclusividad por rol y cuatro entradas Nuevo. Revisión visual 1920×1000, 1366×768 y 390×844.

## Decisiones

- El workspace ya contiene cambios de Visitas y del tablero de servicio que se deben preservar.

## Notas para continuar

- Compilar/lint desde Front; backend en ../Back. Aplicar y probar cada migración en PostgreSQL antes de cerrar su tarea.

### Cuenta y entradas
- company-header.ts/html, company-sidebar.ts/html/css y search-palette.ts definen el menú y los accesos con permisos. El menú de cuenta usa Angular CDK. En Perfil se usan iniciales porque SessionUser no expone foto.
- Preferencias ofrece la preferencia de navegación existente (mostrar o contraer el sidebar). Configuración de la empresa se muestra solo a propietarios y administradores. Agendar visita abre el modal existente y crea una visita sin orden.
- Compilaron Angular y lint. Playwright comprobó tres posiciones del menú, foco restaurado, permiso del técnico y destinos distintos de Nuevo. La prueba con el propietario de TecnoSur comprobó el acceso a Configuración.

### Backend
- FieldVisitAvailability.cs cruza visitas y bloqueos de calendario en Ecuador. La ventana de atención se configura en TechnicalPreferences, con 08:00–18:30 por defecto. Falta exponer el horario en Configuración y modelar atención por día de la semana.
- OnSiteAddresses.cs, CustomerAddress.cs, Customer.cs y Configurations.cs exponen direcciones por empresa y migran las existentes. VisitField.cs conserva una copia del lugar de la cita.
- FieldVisitEndpoints.cs, FieldVisits.cs, ServiceOrderOnSite.cs y OnSiteMaterials.cs crean orden EnSitio, visita pendiente, abono opcional y reservas usando la transacción y el libro de inventario existentes. Se elige una sola ubicación por material, primero el kit si cubre la cantidad completa y, en su defecto, la bodega. El abono se registra como efectivo.
- OnSiteTypes.cs y CompanySettings.cs ofrecen el catálogo por empresa y reutilizan las recetas de inventario para sugerencias. Falta el selector de órdenes listas para Retiro o entrega y una pantalla de edición del catálogo.
- La respuesta devuelve enlace wa.me para confirmar manualmente. Se persiste la preferencia de recordatorio y existe un campo para registrar la confirmación. Quedan por conectar un proveedor, registrar la confirmación efectiva y programar el envío del día anterior.
- Migraciones CustomerSiteAddresses y OnSiteWorkDetails, con sus diseñadores y NexoDbContextModelSnapshot.cs. Aplicadas en PostgreSQL de pruebas. Ocho pruebas de FieldVisitsTests.cs verificaron disponibilidad, concurrencia de horario, permisos y creación con reservas, entre otros casos.

### Asistente
- on-site-page.ts, on-site-page.html, on-site-page.css, on-site-api.ts y app.routes.ts implementan el asistente y la protección al salir. El enlace de Visitas en sitio se conserva.
- En Trabajo quedan disponibles los campos configurables, materiales y estimación. Retiro o entrega usa el detalle libre hasta poder seleccionar la orden relacionada.
- La confirmación muestra una vista previa propia y devuelve el enlace manual a WhatsApp. El recordatorio se registra como preferencia y queda pendiente su envío automático.
- Angular de producción y ESLint pasaron. Angular advierte que el bundle inicial supera el presupuesto de 650 kB.
- Las pruebas de navegador están en on-site-wizard.spec.ts y new-menu.spec.ts.

### Verificación en Chrome
- 1920×1000 y 1366×768: tarjeta centrada de 720 px y cuatro etiquetas de progreso visibles. La cuenta permanece al pie del sidebar.
- 390×844: una columna, solo la etiqueta del paso actual y navegación desde el drawer. El pie del formulario acompaña el desplazamiento.
- Pasaron por separado las dos pruebas del menú Nuevo, la posición y devolución del foco del menú de cuenta, el acceso a Configuración con el propietario de TecnoSur y los recorridos completos a 390 y 1920 px. Ambos recorridos forzaron un 409 y agendaron con una segunda selección válida, con reserva real. Playwright bloquea el service worker para poder interceptar el 409 simulado; las pruebas del backend también producen un 409 real.
- Capturas e informe en Front/.angular/en-sitio-evidencia; los archivos de ejecución se excluyen del commit.
