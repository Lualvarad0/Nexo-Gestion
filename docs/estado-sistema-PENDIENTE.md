# Estado del sistema · QA 8081

- [x] S1 Nueve sondas y acceso de plataforma
- [x] S2 Reglas de aviso
- [x] S3 Muestras cada cinco minutos, retención y disponibilidad
- [x] S4 Incidentes y despliegues
- [x] S5 Resumen, tarjetas y detalle
- [x] S6 Tareas y auditoría
- [x] S7 Infraestructura y diagnóstico
- [x] S8 Tarjetas móviles
- [x] S9 Pruebas y capturas

## Funcionamiento

- Acceso de plataforma en /plataforma/estado. GET /api/plataforma/estado y POST /api/plataforma/estado/tareas/{id} requieren la política PlatformAdmin.
- Las tarjetas y la insignia comparten la consulta en vivo cada 30 segundos. Comprobar ahora vuelve a consultar. Solo la tarea platform.health guarda muestras cada cinco minutos, también si se ejecuta manualmente.
- Migración 20261223182752_SystemHealthSnapshots aplicada en QA. Se comprobó escritura con el rol de la aplicación y se revirtió la fila de prueba. EF no indicó migraciones pendientes.
- La disponibilidad cuenta las muestras operativas o en aviso sobre el total observado. Un día gris no entra al cálculo. Cada barra usa el peor estado de cada día de Guayaquil. Los datos se conservan 90 días, así que los incidentes anteriores a la ventana solo se reconstruyen desde la primera muestra disponible. Si PostgreSQL está inaccesible no se puede persistir esa muestra.
- El selector de periodo cambia disponibilidad agregada y p95. Los errores son de las últimas 24 horas, el acumulado de trabajos proviene de Hangfire y las conexiones son del hub de soporte en la instancia de API. Web Push comprueba la firma VAPID local. SMTP verifica conexión y NOOP sin enviar correo.
- El panel integrado de Hangfire consulta servidores, colas, resultados y tareas recurrentes. No expone el dashboard nativo con payloads y excepciones. La ejecución manual requiere confirmación y registra health.trigger en auditoría de plataforma.
- El build recibe NEXO_COMMIT desde Compose. La fecha corresponde al primer arranque registrado de esa versión y commit. Los archivos cuentan adjuntos de órdenes, visitas y soporte. La sección de contenedores muestra la API y la conectividad de sus dependencias, sin acceso al socket de Docker ni inventario del host.
- El diagnóstico se genera a partir de una lista explícita de campos. No incluye configuración de proveedores, cadenas de conexión, argumentos de tareas ni respuestas de error.

## Verificación en localhost:8081

- 12 pruebas de HealthRulesTests correctas. Incluyen SMTP de pruebas en producción, umbrales de disco, configuración de Evolution, migraciones e índices, disponibilidad y peor estado diario.
- Durante la publicación se corrigieron dos problemas de permisos. El arranque comprueba la existencia de la tabla sin leer el historial EF con el rol de empresa. La auditoría manual usa ISystemDbContext.
- Playwright confirmó 401 sin sesión, 403 para Marco y 200 para Andrés. Los filtros devolvieron 9 servicios, 5 internos y 4 externos. Evolution configurado no respondió desde QA. No se modificó esa instancia ni el entorno público.
- La ejecución de platform.health devolvió 202, finalizó con Succeeded y dejó un registro health.trigger en PostgreSQL. Se verificaron dos muestras de API y SMTP y un despliegue. El portapapeles pasó la revisión de patrones sensibles.
- Capturas locales Front/.angular/estado-{1600,390}{,-correo,-tareas}.png a 1600×1000 y 390×844. El ancho del documento coincidió con el viewport. Se verificaron tarjetas, cabecera, tareas y panel sin desbordamiento horizontal.
- Angular compiló con advertencia de tamaño de la hoja de estilos de la vista (13,40 kB, aviso en 10 kB, límite 16 kB).
