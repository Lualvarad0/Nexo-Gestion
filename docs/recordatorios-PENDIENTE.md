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
