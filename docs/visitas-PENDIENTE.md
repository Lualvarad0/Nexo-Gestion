# Visitas en sitio

## Fase 1 · Modelo

- [x] Revisar Mis visitas, entidad, calendario, Mi día, orden EnSitio, configuración técnica y de pagos, WhatsApp, almacenamiento, permisos, tonos e íconos. Conservar el flujo anterior mientras se conecta el nuevo.
- [x] Extender Visita existente con orden opcional, duración, referencia, coordenadas, contacto, descripción, saldo, fechas de salida/llegada/finalización y versión optimista. Mantener compatibilidad de estados y datos anteriores.
- [x] Persistir informe (trabajo, lista de verificaciones, velocidad, cobro, forma de pago, firma, firmante), fotos privadas y eventos (estado anterior/nuevo, autor, fecha y motivo).
- [x] Configurar verificaciones por tipo. Sembrar las tres verificaciones de instalación y velocidad, y las dos verificaciones de mantenimiento. Considerar instalación, mantenimiento, retiro/entrega y revisión para cotizar.
- [x] Transiciones: pendiente → en camino → en sitio → completada. Reprogramar en una nueva fecha con motivo y evento, o cancelar con motivo, desde los tres estados activos. Devolver 409 si la transición es inválida.
- [x] Vincular informe, fotos y pago con la orden cuando exista. En retiro/entrega cerrar la orden al entregar mediante las reglas existentes.
- [x] Generar y aplicar migraciones de EF Core junto con seed o adaptación de datos de desarrollo.

## Fase 2 · API

- [x] Listar por rango (semana actual por defecto), resumen de siete días y próximas posteriores al día consultado (cuatro por defecto). Empresa del token. Técnico solo ve y cambia asignadas. Administrador ve todas.
- [x] Agendar y editar pendientes. Detectar cruces del técnico antes de guardar. Validar cliente, técnico, duración, contacto, fecha/hora, tipo y saldo.
- [x] Implementar salir y llegar, con geolocalización opcional y autorizada; 409 por versión obsoleta. Reprogramar y cancelar con motivo y permisos.
- [x] Finalizar multipart. Validar trabajo, comprobaciones, importe hasta saldo y firma PNG o ausencia justificada. Comprimir/limpiar fotos y firma, almacenar de forma privada y servir con autorización.
- [x] PDF autorizado con empresa, cliente, tipo, horas, trabajo, verificaciones, velocidad, fotos, cobro y firma.
- [x] Compartir el PDF con el cliente mediante un enlace firmado con caducidad o correo.
- [x] Avisos de salida y avisos configurables de reprogramación y finalización. Reutilizar correo/WhatsApp o enlace wa.me si no hay integración. Recordatorio del día anterior opcional.
- [x] Pruebas de transiciones, permisos, validaciones y concurrencia.

## Fase 3 · Pantalla

- [x] /app/visitas para todos los técnicos autorizados. Redirigir Mis visitas, renombrar el sidebar con pin y contador de pendientes de hoy. Encabezado verde, subtítulo, Solo mis visitas/Todo el equipo para admin y Agendar con permiso.
- [x] Selector de siete días con flechas, conteos, Hoy, fecha en URL y chips de visitas, completadas y próxima. Dos columnas con lateral sticky, una por debajo de 1100 px.
- [x] Línea de tiempo con hora/duración, tarjeta coloreada según tipo, estado, cliente, dirección, contacto, nota, saldo y próxima. Completadas compactas con firma, cobro e informe.
- [x] Acciones Maps/teléfono/WhatsApp, salida, llegada, finalización, reprogramación y cancelación. Actualización optimista con reversión y toast de estado/aviso.
- [x] Ruta del día con mapa y marcadores ordenados y búsqueda manual para faltantes. Próximos cuatro días de visitas, enlace a Calendario y estado vacío con Agendar/Servicio en sitio.

## Fase 4 · Finalización

- [x] Asistente de cuatro pasos con trabajo, verificaciones configuradas, velocidad, carga de fotos con cámara/vista previa/compresión, cobro y formas de pago activas.
- [x] Firma táctil escalada con borrado, nombre y ausencia justificada. Validación local, progreso, reintento sin pérdida, confirmación y enlace de informe/WhatsApp.

## Fase 5 · Conexiones

- [x] Servicio en sitio crea orden EnSitio y visita en una transacción. Visita del menú y Agendar crean visita sin orden. Formularios con precarga de dirección editable, tipo, horario, duración, técnico, contacto, descripción, valor o saldo y aviso de cruce.
- [x] Calendario usa color del tipo, y al mover fecha/hora reprograma mediante la API.
- [x] Mi día e Inicio usan la misma agenda filtrada, próximas, listos y por retirar. Fecha corta “lun 7 dic” y “Sin visitas hoy”.
- [x] Guardar visitas abiertas en Recientes.

## Fase 6 · Móvil y verificación

- [x] Móvil a 390 px con filtro de alcance, días deslizables, hora encima, tarjetas en columna, mapa bajo lista y finalización a pantalla completa.
- [x] Accesibilidad: tablist, etiquetas de tarjeta, foco/Escape en modales, firma con alternativa y avisos anunciados. Áreas de 44 px e inputs de 16.
- [x] Seguimiento sin conexión trasladado a [offline-PENDIENTE.md](offline-PENDIENTE.md). Sin implementación.
- [x] E2E móvil con salida/llegada/firma, reprogramación y 403 de otro técnico. Verificar visual a 1920×1000, 1366×768 y 390×844; compilar y lint.

## Decisiones

- El árbol contiene cambios previos sin commit del tablero de servicio. Los commits de visitas deben incluir solo cambios de esta tarea.

## Notas para continuar

- Front en Angular, backend en `../Back`. Verificar con `npm.cmd run lint`, `npm.cmd run build` y `dotnet build ../Back/src/Nexo.Api --nologo`. Probar migraciones en PostgreSQL con `Back/tests/Nexo.Api.IntegrationTests` antes de publicarlas.

### Modelo implementado

- Visit.cs y VisitField.cs amplían la entidad. Started sigue siendo el valor compatible de En sitio. Traveling representa En camino. Se reutilizan fecha y hora por separado en hora local de Ecuador, y código V-nnn.
- Configurations.cs y la migración 20261206232340_FieldVisits registran el vínculo a orden, eventos con RLS, almacenamiento binario en PostgreSQL y RowVersion con xmin. Informe en JSON de la visita y fotos en los adjuntos existentes. Se conservan datos de desarrollo existentes con duración inicial de 60 minutos.
- Visits.cs, visit-contracts.ts y labels.ts reconocen el nuevo estado. La API compiló y la migración se aplicó en PostgreSQL aislado durante las cinco pruebas TenantIsolationTests, todas aprobadas. El seed de verificaciones configurables se completa con la API.

### API implementada

- FieldVisits.cs y FieldVisitEndpoints.cs publican /api/visitas con semana, próximas, agendar/editar, salida, llegada, reprogramar, cancelar y finalizar multipart. Se comprueba empresa, asignación y RowVersion para los cambios. Los administradores de empresa pueden consultar el equipo. Solapamientos devuelven 409.
- FieldVisitPdf.cs genera documento autorizado. La firma y las fotos usan el procesador privado de recepción de equipos. Front/nginx.conf permite el multipart en el proxy. Los archivos se respaldan con PostgreSQL.
- CompanySettings.cs conserva listas y preferencias por empresa. El endpoint de configuración devuelve las listas existentes o los valores iniciales para instalar/mantener. Salida y reprogramación pueden devolver un wa.me si están activadas las preferencias, configurables todavía sin pantalla. Falta el aviso de finalización y la entrega pública del enlace.
- FieldVisitsTests.cs verificó con PostgreSQL una visita creada por el dueño y operada por el técnico asignado, versiones desactualizadas, 403 al pedir otro técnico, foto de firma y PDF autorizado. La descarga compila y funciona con token del usuario.

## Revisión inicial · Parte 1

Base 5593753. Sin cambios rastreados. API y Angular compilan. EF sobre nexo-msg-qa vía 127.0.0.1:55481, NEXO_DESIGN_CONNECTION solo de proceso. Sin pendientes hasta 20261212121335_MessageReceipts ni diferencias de modelo.
- 1366×768 con Marco, /app/visitas ya muestra FieldVisitsPage. Agenda vacía hoy. Frente a la maqueta, la semana ocupa todo el ancho con botones de 84 px frente a 61, chips sin iconos y sin borde, sin cabecera de tipo en completadas. Revisar contador personal y enlaces antiguos. Conservar sidebar agrupado y permisos de agendamiento.
- 390×844, la semana recorta el domingo seleccionado. El título y controles ocupan más alto. La maqueta apila hora y duración antes de cada tarjeta. /app/visitas/mi-dia da acceso denegado al técnico. Capturas locales en Front/.angular/{actual,maqueta}{1366,390}.png.

## Cierre Parte 1 · Pantalla del técnico

Publicado con docker-compose.qa.yml, proyecto nexo-msg-qa, --no-deps api web. Sin cambios de esquema. Puente temporal de EF retirado. Sin operaciones en público ni Evolution.
Playwright con Marco y API real en 8081. Ambas rutas antiguas redirigen a /app/visitas?fecha=2026-12-13. Semana siguiente al 20, Hoy vuelve al 13. Cuatro visitas de prueba creadas en QA, tres del día, una completada con ausencia de firma justificada y dos pendientes en el sidebar. La cuarta está agendada para el 14. Enlaces a mapa, tel y wa.me comprobados sin enviar. Dos columnas en 1100 y 1366, una en 1099 y 390, día activo visible. Capturas locales Front/.angular/visitas-1366.png y visitas-390.png. El mapa real se abre a pedido. Agendar depende de permisos.

**Retomar en Parte 2 · Flujo de visita.** Empezar por FieldVisits.cs, FieldVisitEndpoints.cs y FieldVisitsTests.cs. Revisar matriz, permisos, motivo y xmin existentes. Integrar salida con plantillas, cola, enlace público y respaldo de mensajería, además del registro de llamadas M9. Completar verificaciones configurables, materiales con líneas y stock O1, firma, cobro e integración con la orden. No duplicar modelos. Reservar recordatorios, avisos de cierre y PDF público para Parte 3.

## Revisión de Parte 1
- [x] Menú CDK con reprogramación, motivo obligatorio y ConfirmDialogService al cancelar. Filtro de alcance con CDK Menu para administradores. Orden enlazada por ID, separador e icono oficial de Tabler brand-whatsapp.
- [x] Leaflet 1.9.4 y OpenStreetMap con atribución, sin geocodificación. Se reutilizan latitude y longitude opcionales de 20261206232340_FieldVisits. Selector al agendar, en servicio en sitio y al editar ubicación. Dos puntos ilustrativos en la agenda de prueba del 13/12. Playwright en 8081 confirmó 2 marcadores, 1 línea, teselas, icono y diálogo sin cancelar.

### Parte 2 · Salida
- [x] Se reutilizan Depart, Arrive, Reschedule, Cancel y FinishField, control de asignación y xmin. Solo tras guardar la salida se intenta Evolution con la plantilla EnCamino. Respaldo wa.me. Seguimiento de la visita en la pantalla pública existente con enlace protegido por siete días. El aviso de salida usa el transporte de Evolution directamente después de la transición. No se registra como aviso de presupuesto ni se crea una orden ficticia.

- [x] Materiales: se conserva nx-materiales-usados, OrderMaterial, las reservas y StockLedger. MayEdit exige En sitio y el informe rechaza líneas guardadas sin confirmar. Se conserva el cobro del informe, firma PNG o ausencia justificada, fotos y notas de trabajo.

## Cierre Parte 2 · 14 de diciembre de 2026
Publicado en nexo-msg-qa (8081) con docker-compose.qa.yml, up -d --build --no-deps api web. Sin cambios de esquema. Sin tocar el entorno público ni modificar la instancia de Evolution.
- [x] Flujo con Playwright y API real: V-321 de Marco, salida con respaldo wa.me, seguimiento público en camino, llegada, tres verificaciones, 180 Mbps, una línea confirmada de 1 m de cable UTP Cat 6 (kit de 10 a 9 m), firma simulada y cobro de prueba de $40. POST de cierre 200, informe privado 200. Reintentar la confirmación de materiales devolvió 409 y se conservaron 9 m. Hernán abrió Todas y el editor de cuatro tipos.
- [x] 7 pruebas aprobadas en FieldVisitsTests y MessagingTests. Incluyen transición inválida, versión obsoleta, permisos, duplicados de configuración, cancelación sin motivo, informe sin firma y PDF. El cierre de una entrega vinculada reutiliza DeliverServiceOrderCommand. No se ejecutó en navegador una entrega vinculada ni un envío real por Evolution. El enlace de QA solo funciona localmente.
- Capturas 1366×768 en Front/.angular/visita-{camino,sitio,firma,finalizada}.png.

**Plan histórico de la Parte 3 (completado)** en VisitDeparture.cs, FieldVisits.Move/Finish, FieldVisitPdf y public-quote.ts. Integrar avisos configurables de reprogramación y finalización, recordatorio previo, PDF firmado temporal o correo y enlace desde seguimiento. Probar el recorrido final y comparar con maqueta en 1920×1000, 1366×768 y 390×844.

## Revisión Parte 2
- [x] Asistente Trabajo → Verificaciones y fotos → Materiales → Cobro y firma. 390×844 a pantalla completa, bloqueo al omitir trabajo o verificaciones, confirmación de descarte y conservación al retroceder comprobados con Playwright. Selector de tipo y cabecera duplicada retirados en materiales integrados.
- [x] Etiquetas con tilde para códigos de tipos, revisión del front y semillas sin alterar identificadores ni archivos. Filtro CDK con borde, icono y chevron, número de visita u orden enlazada, salida y enlace manual dentro de la tarjeta. V-322 en QA.

### Parte 3 · Avisos
- [x] Reprogramación y finalización con preferencias de empresa en Verificaciones y avisos. Reprogramar permite desmarcar el aviso. Plantillas editables, WhatsApp por Evolution y respaldo manual desde la visita, correo si no hay teléfono. El enlace a seguimiento contiene la firma en el fragmento, se valida en servidor y caduca a los siete días. El mismo informe incluye materiales confirmados sin costos internos.

- [x] Recordatorio para el día anterior por empresa o por visita cuando se eligió al agendar el servicio. Hangfire revisa de 09:00 a 18:00 cada hora (Guayaquil), solo pendientes o reprogramadas de empresas activas. WhatsApp conectado, correo como alternativa o alerta al administrador si falta canal. Se registra el evento para la fecha de la cita y se evita la ejecución concurrente. Prueba en PostgreSQL temporal con dos ejecuciones y un solo mensaje capturado.

## Cierre Parte 3 · QA 8081 · 14/12/2026
- [x] Entorno nexo-msg-qa con DevSeeder. Se publicaron api y web sin dependencias. No se modificó el entorno público ni la instancia de Evolution. Las preferencias se guardan en el JSON de configuración existente y el recordatorio usa los eventos de la visita. Sin migraciones nuevas.
- [x] Playwright con Marco: V-322, 390×844. Salida y enlace manual dentro de la tarjeta, llegada, trabajo, 3 verificaciones, 180 Mbps, confirmación de 1 m de cable UTP Cat 6, efectivo $40 y firma simulada. Se probó el bloqueo de pasos incompletos, descarte y regreso conservando cambios. El cierre respondió 200 y generó aviso con enlace al seguimiento. V-323 pasó a reprogramada con hora 11:00 y enlace. Se restauraron las preferencias originales de TecnoSur. No se abrieron enlaces wa.me ni se enviaron mensajes reales.
- [x] Descargar informe desde seguimiento en contexto anónimo devuelve el PDF V-322, una página A4. Token alterado devuelve 404. Firma protegida por Data Protection, vigencia de 7 días. Poppler mostró una firma repetida en la primera versión. Se corrigió usando RGB explícito y FlateDecode. Segunda descarga revisada visualmente con una sola firma. En QA los enlaces apuntan a localhost.
- [x] Comparación con maqueta en 1920×1000, 1366×768 y 390×844. Sin desbordamiento horizontal. Dos columnas en escritorio y una en móvil. Se compactaron controles, se alineó el botón principal cuando cabe y se verificó el menú CDK con Todas deshabilitado para Marco. Se conservan menú agrupado, permisos, acciones del informe y mapa real con atribución frente al ilustrativo de la maqueta.
- Evidencia local sin tokens en Front/.angular: visita-wizard.png, visita-firma.png, Visita-V-322.pdf, visita-informe.png, vis-compare.png y vis-final-{app,maqueta}{1920,1366,390}.png.
- Cierre del alcance solicitado. El modo offline y las conexiones adicionales de la lista histórica quedan como seguimiento separado.

- Compilación de api y web correcta. Angular lint sin errores. 8/8 pruebas aprobadas en FieldVisitsTests y MessagingTests tras la corrección del PDF.

## Cierre de revisión • 14 de diciembre de 2026

- QA 8081, sin cambios de esquema. El informe usa el JSON existente para la identificación opcional. Las visitas anteriores sin ese dato muestran «No registrada».
- Liberty de OpenFreeMap con Leaflet y MapLibre 5 diferido. El worker independiente de la versión 6 falló en Chrome. Nginx y API usan strict-origin-when-cross-origin. La atribución se obtiene del estilo. Los puntos coincidentes comparten marcador.
- Compilación local de Angular antes y después del mapa, 416,84 kB iniciales y 108,28 kB de transferencia estimada en ambos casos. El módulo diferido pesa 1,05 MB y 233,63 kB estimados. El build Docker usa otra plataforma.
- V-322 descargada en QA y revisada con Poppler. TecnoSur usa iniciales TS por falta de imagen. El informe no tiene orden, fotos, garantía ni cédula. El QR respeta el enlace de seguimiento de siete días y en QA apunta a localhost. Una descarga pública conserva el token original.
- Las altas existentes usan SaveSchedule. Servicio en sitio agrega la orden dentro de la transacción y Agendar crea solo la visita. Se reforzaron las pruebas de ambos vínculos y se mantuvo la validación de cruces del técnico.
- Playwright con Marco en Chrome. V-323 se arrastró del 17/12 a las 11:00 al 18/12 a las 11:30 con motivo y sin enviar aviso, respuesta 200 de reprogramar. Se verificó la nueva hora al recargar. V-319 pasó a «Llegué» antes de responder y volvió a «Salir hacia el cliente» al simular HTTP 409 en Playwright. El resto de las llamadas usó la API real.
- Mi día e Inicio comparten agenda y contadores. Recientes conserva fecha e identificador. Flecha derecha cambió del lunes 14 al martes 15. La firma por nombre escrito queda rotulada como tal en el informe.
- 8 de 8 pruebas de FieldVisitsTests y MessagingTests aprobadas. Sin envío real de WhatsApp. Único seguimiento separado en offline-PENDIENTE.md.
- Al cierre de todas las tareas, Angular local da 416,88 kB iniciales (108,23 kB de transferencia estimada) y 233,69 kB de transferencia diferida para MapLibre. En Docker el inicial es 419,06 kB (108,58 kB estimados).
- Playwright a 390 × 844, ancho del documento 390, motivo de 16 px, foco inicial en el campo y devolución a Más acciones al cerrar con Escape. Chrome a 1366 × 768 muestra Liberty y las paradas 3 y 4 en un único marcador. Evidencia local en Front/.angular/map.png, calendar.png y V-322.pdf.
