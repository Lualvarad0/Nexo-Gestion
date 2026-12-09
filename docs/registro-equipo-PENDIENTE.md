# Registro de equipo recibido · pendientes

## Fase 1 · Modelo y configuración

- [x] Revisar OrdenServicio, Cliente, membresías de técnicos, endpoints, almacenamiento, tokens y Lucide. Preservar el layout global y las entradas existentes.
- [x] Modelar tipos globales y por empresa, con código, nombre, ícono, orden, activo, marcas, accesorios, daños, fallas frecuentes y placeholder. Modelar campos configurables de texto, selección, secreto y número con opciones, ayuda y obligatoriedad.
- [x] Completar la orden existente con tipo configurable, encendido, accesorios, daños, prioridad, entrega estimada, pago cancelado, firma y token de seguimiento. Conservar campos históricos. Persistir valores dinámicos, secretos cifrados y fotos por empresa.
- [x] Agregar días de entrega por defecto y condiciones del comprobante a la configuración de empresa.
- [x] Sembrar los siete tipos globales en la migración y aplicarla en PostgreSQL. Laptop (PIN, respaldo, SO), escritorio (clave, respaldo, procesador/RAM), impresora (contador, tinta, niveles), router/red (subtipo, ISP, conexión, MAC, IPv4, credenciales admin, SSID, clave WiFi, luces, conservar configuración), UPS (VA, batería), celular/tablet (IMEI, PIN/patrón, cuenta Google/iCloud) y otro (descripción). Cada tipo lleva el catálogo de marcas, accesorios, daños y fallas.
- [x] Cifrar con Data Protection, propósito `Nexo.OrdenSecretos`, auditar la lectura con permiso específico y borrar el contenido al entregar.

Archivos de fase 1: EquipmentIntake.cs, ServiceOrder.cs, CompanySettings.cs, Permissions.cs, Abstractions.cs, ServiceOrders.cs, NexoDbContext.cs, EquipmentIntakeConfiguration.cs y migración 20261206210711_EquipmentIntake con Designer y snapshot. Compilación .NET y cinco pruebas TenantIsolationTests pasaron. La migración se aplicó en PostgreSQL de pruebas.

## Fase 2 · API

- [x] Publicar tipos activos globales y propios, historial rápido por serie con última orden/trabajo/fecha/garantía y código tentativo con asignación real concurrente y segura.
- [x] Recibir multipart `datos`, hasta ocho fotos JPEG/PNG/WebP/HEIC de 10 MB y firma PNG. Validar empresa desde el token, cliente activo, tipo, técnico, falla de 10 caracteres, dinero, fecha y campos dinámicos, incluyendo MAC, IPv4 e IMEI Luhn. Crear la orden y su evento inicial; devolver id, código, comprobante y seguimiento.
- [x] Procesar imágenes en servidor, limitar a 1600 px, comprimir, quitar EXIF y servir mediante acceso autorizado. Guardar fuera de wwwroot. Preservar etiqueta y orden.
- [x] Generar PDF A5 o ticket 80 con logo, QR de seguimiento público, equipo, recepción, pagos, fecha, condiciones y firma. Excluir claves y datos sensibles del seguimiento.
- [x] Implementar entrega por integración WhatsApp existente o enlace wa.me de respaldo.
- [x] Cubrir formatos, validación, concurrencia, aislamiento, cifrado, auditoría y borrado con pruebas.

## Fase 3 · Formulario

- [x] Implementar ruta `/app/servicio-tecnico/recepcion` con enlace desde las entradas actuales y precarga `clienteId` y `serie`. Encabezado propio, formulario de máximo 1500 px, resumen sticky de 340 px y una columna por debajo de 1150 px.
- [x] Cliente (verde): combobox servidor con debounce 300 ms, datos y equipos en taller. Alta rápida con identificación ecuatoriana validada.
- [x] Equipo (azul): tarjetas por tipo, marcas sugeridas, modelo, serie con historial tras blur o 500 ms y garantía; campos dinámicos con confirmación al cambiar, validaciones y botón de visibilidad para secretos.
- [x] Estado (ámbar): encendido segmentado, chips para accesorios y daños (incluye libre), condición y hasta ocho fotos con vista previa, cámara, etiqueta, eliminación, drag and drop y compresión en navegador.
- [x] Problema (violeta): sugerencias de falla, texto mínimo 10, técnico, fecha estimada y prioridad.
- [x] Pago (turquesa): estimado, abono, forma de pago, cancelado, observaciones y metadatos de recepción de solo lectura.

## Fase 4 · Resumen y resultado

- [x] Resumen vivo con código, cliente, equipo, accesorios, fotos, técnico, fecha, saldo y checklist. Selección de PDF, WhatsApp y firma por lienzo.
- [x] Errores por campo, foco al primero, CanDeactivate y beforeunload. Borrador local sin secretos ni fotos, con recuperación explícita. Mantener los datos ante fallo y mostrar progreso de subida.
- [x] Pantalla de éxito con resumen, PDF, WhatsApp, ver orden y registrar otra conservando técnico. Ejecutar PDF/WhatsApp según opciones.

## Fase 5 · Accesibilidad y pruebas

- [x] Móvil con barra fija y safe-area, radios/checkbox reales, campos dinámicos de una columna, grid de tipos 7/4/3, 44 px táctiles e inputs de 16 px con inputmode.
- [x] Ayudas y errores asociados, avisos y saldo anunciados, etiquetas de accesibilidad para visibilidad y fotos. Comprobar 1920×1000, 1366×768 y 390×844.
- [x] Pruebas de cambio de tipo, MAC, IPv4, IMEI y saldo. Playwright con router y foto hasta éxito. Verificar compilación/lint y documentar producción de archivos y Data Protection.

## Decisiones

- La rama `main` se encontró sin commits. Cada commit debe incluir únicamente archivos explícitamente editados para esta tarea; el resto del árbol ya estaba sin seguimiento.

## Notas para continuar

- Frontend en `Front/src/app/features/service/`. Recepción previa en `/app/servicio/recepcion`; el header y el directorio enlazan esa ruta.
- Backend en `Back/src/`. La orden existente usa `ServiceOrder` y técnicos registrados como usuarios con membresía activa. Data Protection ya usa el nombre de aplicación `nexo-gestion` y `DataProtection__KeysPath`.
- Compilar con `npm.cmd run build`, `npm.cmd run lint` y `dotnet build ../Back/src/Nexo.Api --nologo` desde Front. Las pruebas de integración usan PostgreSQL desechable mediante Testcontainers. Para el servicio local, reconstruir con `docker compose build api web` y actualizar solo API/web.


### Implementación de la API de recepción

- Archivos: EquipmentIntakeService.cs, IntakeReceipts.cs, IntakeInfrastructure.cs, IntakePdf.cs, EquipmentIntakeEndpoints.cs, Program.cs, Nexo.Infrastructure.csproj, Directory.Packages.props, ServiceOrders.cs y Front/nginx.conf.
- El proxy evita registrar las URLs públicas con token. Configurar App__PublicUrl con la URL HTTPS pública y DataProtection__KeysPath con un directorio privado persistente y compartido entre réplicas (en contenedor, montar el volumen de claves en la ruta configurada). Limitar permisos al proceso, respaldar el anillo junto con la base y proteger las claves con el proveedor de secretos/certificado de la instalación.
- Fotos y firma en PostgreSQL, fuera de wwwroot y bajo controles de empresa. Incluir su tamaño al dimensionar almacenamiento y respaldos. El comprobante compartido por WhatsApp caduca a las 48 horas. En esta instalación se usa wa.me porque no existe un proveedor de WhatsApp.
- Compiló Nexo.Api en .NET 10. Nueve pruebas de integración en PostgreSQL pasaron (EquipmentIntakeTests y TenantIsolationTests). Cubren Luhn, rechazo de MAC inválida, multipart con foto, idempotencia, numeración concurrente, PDF ticket 80, seguimiento público, cifrado almacenado, auditoría y borrado al entregar. La migración se aplicó en PostgreSQL desechable y en Docker local al iniciar la API.

### Formulario y comprobación responsive

- Archivos: Front/src/app/app.routes.ts, features/service/{reception-route.ts,service.routes.ts,reception-page.ts,reception-page.html,reception-page.css,intake-form.ts,intake-form.spec.ts,serial-history-page.ts,order-detail-page.ts,order-detail-page.html}, api/service/intake-api.ts, interfaces/auth/session-contracts.ts y e2e/{registro-equipo.spec.ts,tecnico.spec.ts}.
- El alias /app/servicio-tecnico/recepcion y la entrada anterior /app/servicio/recepcion usan el mismo formulario y guard. El layout global conserva su entrada original. La consulta de claves del detalle requiere una acción explícita con permiso.
- Chrome a 1920×1000 muestra dos columnas, siete tarjetas de tipo y resumen lateral de 340 px. A 1366×768 conserva las dos columnas y usa cuatro tarjetas de tipo por fila. A 390×844 las secciones y el resumen se apilan, las tarjetas van de tres en tres y la acción queda fija al pie. Playwright comprobó columnas, ausencia de desborde del formulario y alta real de un router con foto hasta la confirmación y seguimiento público.
- Compilación Angular y lint aprobados. Cinco pruebas unitarias del formulario y el recorrido Playwright del router aprobados. El stack local está en http://localhost:8080. Chromium de Playwright no estaba instalado, se usó Chrome local con una configuración temporal de ejecución.
- Si el navegador bloquea la ventana automática de WhatsApp, el resultado ofrece el enlace para abrirlo con un clic. Los HEIC se convierten en el servidor porque la decodificación del navegador depende del dispositivo. La firma no integra el borrador.

- Prueba nueva de backend: Back/tests/Nexo.Api.IntegrationTests/EquipmentIntakeTests.cs. El escenario de entrega verifica que el cifrado quede nulo y que la API ya no devuelva la clave.
- Para producción, comprobar el volumen de claves y respaldos antes de instalar la migración 20261206210711_EquipmentIntake. El despliegue realizado en esta sesión es local.
- Evidencia visual local: Front/.angular/registro-evidencia/index.html. El segundo recorrido Playwright siguió del alta de un equipo al diagnóstico en el módulo existente.
- La garantía rápida usa la fecha de fin de garantía registrada en la orden; si está vacía, la respuesta devuelve null. No se presume garantía a partir del estado de entrega.
- El build de producción advierte que el bundle inicial excede el umbral de 650 kB, pero termina correctamente.

- Ajuste visual final en reception-page.css y reception-page.html: el botón principal de recepción usa azul sólido por el requisito específico de esta pantalla. El resumen limita su altura en escritorio para que se pueda recorrer con el formulario en portátiles. Compilación de producción y lint aprobados.
