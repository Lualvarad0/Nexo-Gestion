# Recordatorios de pendientes

Primera entrega en Desarrollo/QA (8081). Sin cambios en el perfil público ni envíos a clientes.

- [x] R1 Consultar pendientes por empresa y permiso. Técnico solo asignaciones propias. Propietario y administrador ven la empresa. Excluir cancelados, entregados, visitas finalizadas y herramientas devueltas.
- [x] R2 Ampliar la campana de empresa con conteo, vencidos primero y enlaces. Conservar soporte. Actualizar al abrir y al cambiar de empresa, respetando canales de Mi perfil.
- [x] R3 Compartir la consulta con un resumen diario por correo a las 08:00 locales. Respetar No molestar. Omitir listas vacías y evitar repetir el correo por empresa, usuario y fecha.
- [x] R4 Probar con Marco y Hernán, verificar el resumen en Mailpit y guardar capturas.

## Criterios iniciales

Órdenes activas con promesa vencida o para hoy, listas para entregar, pendientes de aprobación desde hace al menos 24 horas, visitas sin cerrar hasta hoy y devoluciones de herramientas vencidas o para hoy. Cada elemento ocupa una sola posición aunque coincida con varias reglas. Se retira al resolverlo en el módulo de origen. Los tickets conservan su contador propio de soporte. El resumen se dirige al equipo interno, sin WhatsApp.

## Funcionamiento y verificación del 14/12/2026

- GET /api/v1/profile/pendientes usa el usuario y la empresa de la sesión. La campana se actualiza al abrirla y filtra los canales Nexo de orden, visita y herramienta. Conserva el acceso a soporte y su contador.
- El resumen tiene su propia preferencia de correo. Incluye hasta 10 filas y el total completo. Hangfire revisa cada hora a partir de las 08:00 en la zona de la empresa. Si no hay pendientes o está activo No molestar, vuelve a comprobarlo en la siguiente ejecución. En Development con Mailpit también se ejecuta al arrancar la API.
- Se usa el registro de auditoría PendingDigestSent por empresa, destinatario y día local tras aceptar SMTP el mensaje. Hangfire serializa las ejecuciones. Si el envío falla se permite reintentar. No se modificó el esquema. Una interrupción entre la aceptación SMTP y el registro en base podría causar un reenvío.
- Playwright con la API real de 8081, en 1366×768. Marco Vélez vio 8 pendientes propios, 2 vencidos. Hernán Mendoza vio 16 de empresa, 10 vencidos. Desde las dos campanas se abrió correctamente una visita por fecha e identificador y una orden de servicio.
- API y Angular compilaron, lint sin errores. PostgreSQL de integración, 7 pruebas aprobadas entre PendingRemindersTests y FieldVisitsTests. Incluyen permisos, empresa ajena, orden de prioridad, fallo de correo con reintento y segundo envío omitido.
- Evidencia de QA en Front/.angular, archivos campana-tecnico.png, campana-propietario.png, resumen-mailpit.png y Visita-V-322-final.pdf. Los archivos de QA no se versionan.
- Mailpit en 8026 recibió 9 resúmenes únicos en QA. Tras recrear la API se conservaron los mismos 9, incluido un solo resumen para Hernán con 16 pendientes y 10 vencidos. Se verificó la ejecución al arrancar, sin esperar al horario de la mañana.

## Segunda entrega · QA del 15/12/2026

- Recuperación automática de PostgreSQL completada tras el apagado. Fin del WAL con longitud 0, redo y checkpoint completados, sin PANIC ni avisos de corrupción de páginas. pg_dump completo a /dev/null correcto (lectura, sin generar copia). 41 migraciones aplicadas hasta CustomerProfiles, sin pendientes. Cero índices inválidos. 21 clientes y 13 órdenes, mismas huellas de los 12 clientes y 11 vínculos de C1. Visitas no tenía totales históricos. Línea base de IDs ordenados y unidos por coma en MD5 para 17 visitas f7eed9e587a2c0bdd0b40d5051384018 y 131 movimientos de stock 63ed9b91537ca83c54061f81402b2618.
- Canceladas por API con motivo y versión, sin avisar al cliente, V-088, V-089, V-309 y V-311 a V-315. Cero abiertas del 1 al 3 de diciembre. No se simuló trabajo realizado.
- [x] R5 Menos ruido. Los avisos de aprobación sin vencimiento esperan 24 h. Las visitas de hoy se agrupan por técnico en la agenda y la campana prioriza solo la próxima de cada técnico, además de todas las vencidas. El correo conserva la agenda completa.
- [x] R6 Propietario y administración ven una acción por orden en campana y correo para asignación, aprobación demorada o entrega vencida. No se duplican filas.
- [x] R7 Posponer una hora y Ya lo vi hasta el siguiente día local, por usuario, empresa y versión del pendiente. Auditoría reutilizada. Se aplican también al resumen. Pruebas de aislamiento y correo en PostgreSQL aprobadas.
- [x] R8 SignalR avisa al grupo de empresa tras escrituras correctas de la API. Solo transmite una invalidación, cada usuario vuelve a consultar sus propios pendientes. Refresco adicional al reconectar y cada minuto para plazos y cambios de fondo.
- [x] R9 Web Push opcional desde la campana, un navegador por usuario y empresa. Clave P-256 PKCS#8 en base64 en QA_PUSH_KEY de .env.qa, nunca versionada. Suscripción protegida en user_tokens. Cada cinco minutos se comparan las claves activas, respetando canales y No molestar, con un aviso genérico sin datos personales. Prueba de firma VAPID y destinos admitidos aprobada.
- [x] R10 Una consulta compartida para la campana y los contadores de Servicio, Visitas e Inventario (herramientas). Stock bajo y soporte mantienen sus indicadores propios.
- [x] R11 Publicación y pruebas en QA 8081. API y web compiladas, lint de archivos modificados correcto, tres pruebas de integración y dos Playwright en Front/e2e/recordatorios.spec.ts aprobadas. Sin cambios de esquema.
  - En 1366×768, Marco vio 9 pendientes propios (3 vencidos) y Hernán 11 de empresa (5 vencidos). Capturas locales Front/.angular/r11-Marco.png y r11-Hernan.png antes de probar acciones. Posponer de Marco y Ya lo vi de Hernán devolvieron 204, con actualización SignalR recibida en las dos sesiones. El contador visible después de las acciones puede diferir.
  - Chrome de Playwright en incógnito rechazó la suscripción. En perfil temporal persistente de Chrome, permiso concedido, alta correcta, notificación real nexo-pending recibida en la ejecución de Hangfire de las 13:05, retirada y baja verificada. Cero suscripciones de prueba activas.
  - Mailpit quedó vacío tras el apagado. Se conservaron los nueve registros de resumen diario de hoy. Para ver el correo actualizado sin reenviar ni modificar el registro diario, la API admite dotnet Nexo.Api.dll --preview-digest solo en Development con Mailpit y URL de QA. Pasar por entrada estándar el UUID de empresa y el UUID del destinatario en líneas separadas. Se comprobó una vista previa de Hernán, 11 pendientes y 5 vencidos, en Front/.angular/resumen-mailpit.png. Tras la prueba quedaron nueve registros diarios.
  - QA admite 120 solicitudes de autenticación por IP y minuto de forma predeterminada. Doce solicitudes de login vacías llegaron a validación (400) sin 429. El valor público sigue en 10. No se probó el perfil público.

## Revisión R11 · Orden y presentación

- Decisiones agrupadas primero para propietario y administrador. Se suman existencias por producto de la empresa, igual que en el resumen de stock. El plan cuenta miembros activos con el mismo límite y sobrescritura que Plataforma. Las órdenes listas y las aprobaciones de al menos 24 h se agrupan por estado y abren la lista filtrada. Los contadores laterales conservan el número de órdenes individuales.
- El resto se clasifica por día local en Vencidos, Hoy y Esta semana hasta el domingo incluido. Se ocultan grupos vacíos. Campana y resumen comparten fechas relativas. Mailpit confirmó los vencimientos de 21 días, 2 días, ayer y la visita en 3 días.
- TecnoSur en 8081. Hernán tiene 4 decisiones (4 productos, 3 presupuestos, 3 equipos y plan al 108 % con 13 de 12 usuarios), 5 vencidos y 1 de esta semana. Marco tiene 3 vencidos, 6 para hoy y 1 esta semana. Las capturas en Front/.angular son revision-Hernan-1366.png, revision-Hernan-390.png, revision-Marco-1366.png y revision-Marco-390.png.
- Compilación de API y web, lint, cuatro pruebas de integración y dos Playwright correctas. Comprobados hover, teclado, menú táctil, anchos sin desbordamiento y botón Verificaciones y avisos completo antes del panel. En móvil se ocultan las acciones de cabecera mientras está abierto. Se repitieron las capturas tras un fallo temporal de descarga de fuentes.
