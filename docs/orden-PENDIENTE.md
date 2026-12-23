# Detalle de la orden de servicio

## Parte 1 · Datos únicos
- [x] O1 Unificar líneas y descontar inventario una sola vez.
- [x] O2 Totales, versiones y aprobación pública.
- [x] O3 Actividad única y visibilidad de notas.

## Parte 2 · Pantalla
- [x] O4 Cabecera y stepper informativo.
- [x] O5 Acciones por etapa y prueba final.
- [x] O6 Equipo, cliente y documentos.

## Parte 3 · Automatización y cierre
- [x] O7 Avisos y recordatorio único.
- [x] O8 Permisos de técnico, caja y propietario.
- [x] O9 Plurales, fechas y moneda.
- [x] O10 Responsive y recorrido completo con comparación visual.

## Inventario antes de modificar la aplicación

Playwright en Chrome a 1366 × 768 pulsó las seis etapas de docs/maquetas/maqueta-orden-servicio.html. Capturas completas en Front/.angular/orden/{maqueta,hmendoza,mvelez}0…5.png. En orden, 1059, 1039, 1044, 1036, 1033 y 1025 de TecnoSur. La ruta existente es /app/servicio/ordenes/:id.

La maqueta usa stepper de radio 12, padding 6 y separación 4, etapas pasadas verdes, actual con color y pendientes grises. Cambia de recepción gris a diagnóstico azul, aprobación ámbar, reparación violeta, listo verde y entregado turquesa. Cambia acciones, saldo, bloqueo, promesa y actividad al avanzar. Columnas flexible y 360 px con gap 16, lateral abajo a 1200 y una columna a 900. Totales en rejilla auto/110 px, letra 13, total 15. La aplicación usa formulario de trabajo, avance simple, notas y estados separados, dos tarjetas de repuestos en reparación y contraseña separada.

- ServiceOrder.NextStatus recorre Received → Diagnosing → PendingApproval → Repairing → ReadyForDelivery. Deliver valida requisitos y marca Delivered. ServiceBoard admite además diagnóstico → reparación según configuración, diagnóstico → listo con informe, reparación → aprobación, aprobación → listo tras rechazo. Requiere aprobación para reparar desde espera. Esperando repuesto es una marca, no otro estado.
- Marco puede leer el detalle de 1039 y 1033 pero GET materiales devuelve 403 por MaterialsService.OrderOwnerAsync (otro técnico). La tarjeta convierte el rechazo en error genérico. Propietario obtuvo 200 en las seis. No se debe conceder edición por permitir lectura.
- Antes, service_order_parts tiene 2 filas, AddServicePartHandler descuenta al agregar. order_materials tiene 17 (11 directas y 6 de visita), con costo, precio, ubicación, cobro y confirmación. MaterialsService usa StockLedger y reservas. Las compras tienen ExpectedOn por producto y ubicación, sin vínculo directo con orden de servicio.
- ServiceCost, EstimatedCost, MaterialsCharged, AdvancePaid y AdvanceMethod guardan valores de la orden. Payment es modalidad de entrega. order_payments pertenece a pedidos comerciales. QuoteState, QuoteDetail, QuoteSentAt y QuoteAnsweredAt existen en el tablero, sin historial de presupuestos ni decisión pública localizada. Hay 19 pendientes sin importe y dos con $64.
- ServiceOrderNote y ServiceOrderStatusChange se presentan por separado. Existen adjuntos, ServiceIntakeImage y ServiceEquipmentSecret con borrado al entregar. Reutilizar la auditoría de lectura, sin incluir secretos.

## O1 · unificar líneas de presupuesto y salidas de inventario

EF aplicó 20261212051009_UnifiedOrderLines en localhost:5433. Antes 17 + 2, después 27 = 17 originales (6 de visitas) + 2 históricos marcados descontados + 8 importes de mano de obra. Las compras pendientes se consultan por producto y ubicación disponible. Confirmed controla concurrencia. Instalado usa StockLedger y la entrega consume pendientes en ambos flujos. Docker y 24 pruebas de dominio correctas. Playwright con Marco y Hernán comprobó 1039, 1033 y las 2 líneas de 1036 sin error. Marco no puede editar las dos ajenas.

## O2 · versionar presupuestos, calcular IVA y habilitar decisión pública

EF aplicó 20261212051847_ServiceQuoteVersions. IVA configurable en tarifas de revisión, 15 % inicial. Los 19 ejemplos sin importe recibieron línea de revisión (tarifa o $25) con Seed habilitado en TecnoSur. Cero pendientes sin importe. Docker, 25 pruebas de dominio y Playwright con Marco y Hernán. Se creó ST-1081 en la base local. Rechazo de envío vacío, aprobación pública de #1, modificación que invalida enlace previo y rechazo de #2. $113,00 + $16,95 − $20,00 = $109,95. Enlace /presupuesto#token, API con cabecera X-Quote-Token. Avisos automáticos quedan para O7.

## O3 · reunir actividad y controlar la visibilidad de notas

EF aplicó 20261212053040_ServiceNoteVisibility sin diferencias pendientes. POST /api/v1/service/orders/{id}/notes admite visibility Interna (predeterminada) o VisibleAlCliente. La vista pública solo muestra las visibles. Actividad reúne etapas, notas, versiones, recordatorios enviados por correo, movimientos, cobros y auditoría de claves. No se simulan mensajes de WhatsApp ni lecturas inexistentes. Se amplió el selector a artículos activos que no sean herramientas.

Docker Compose publicó API y web. Playwright con Marco Vélez y Hernán Mendoza comprobó la lectura, el bloqueo de aprobación vacía y una sola cronología. En ST-1081 se verificaron visibilidad, aprobación pública de #3, reparación, consumo de un GEN-CHG-90W (8 → 7) y rechazo de repetición. PostgreSQL confirmó una salida ServiceUse. Subtotal $135,00, IVA $20,25, total $155,25, abono $20,00 y saldo $135,25. La orden de prueba queda en reparación. Capturas en Front/.angular/orden/Presupuesto-mvelez.png y Presupuesto-hmendoza.png a 1366 × 768. Compilación .NET, 25 pruebas de dominio y lint correctos. Pendientes para O5 y O10 las casillas del flujo definitivo y el recorrido hasta entrega. Para EF en Windows definir en la sesión tanto ConnectionStrings__Nexo como NEXO_DESIGN_CONNECTION con la misma conexión a localhost:5433.

## Revisión de órdenes sin importe

Las 19 líneas se agregaron en DevSeeder.CompleteDemoQuotes, no en EF. UnifiedOrderLines solo importó mano de obra para service_cost > 0 y ServiceQuoteVersions solo cambió el esquema. El seed inicial corría con Seed:Enabled incluso cuando Compose declaraba Production. Usó la tarifa de revisión positiva o $25 de ejemplo para las órdenes sin líneas ni importe y generó la primera versión. No se revirtieron las filas ya creadas ni se modificó una migración aplicada.

Desde esta corrección ambas llamadas requieren Seed:Enabled y Development, y la consulta se limita a ws-tecnosur. QuoteSeedTests pasó en PostgreSQL aislado con seed habilitado y development=false. Tras repetir el seed y releer la orden conservó PendingApproval, cero líneas, cero importe y ningún token. SendQuote falló y el endpoint de recordatorio exige una versión enviada y líneas cobrables. Docker Compose reconstruyó API y web.

## O4 · cabecera, programación y etapas informativas

EF aplicó 20261212110644_OrderScheduling. La recepción conserva fecha y prioridad. Las órdenes heredadas usan campos opcionales. Cancelar exige motivo y confirmación, libera reservas y retira la orden del tablero. Playwright comprobó el menú y los seis estados con Marco y Hernán tras publicar con Docker. Received → Recibido, Diagnosing → Diagnóstico, PendingApproval → Aprobación, Repairing → Reparación (incluye Esperando repuesto), ReadyForDelivery → Listo y Delivered → Entregado. El stepper es informativo y centra el paso en móvil.

## O5 · acciones por etapa, prueba final y entrega firmada

EF aplicó 20261212111309_OrderHandover. Docker publicó API y web. Playwright recorrió las seis tarjetas como Marco y Hernán, comprobó el bloqueo sin importe, marcó y desmarcó la prueba final en ST-1081 y trazó y borró una firma sin entregar ST-1033. Se conserva la validación de requisitos y receptor en el diálogo de entrega. El envío genera el enlace público. La automatización y los avisos se conectarán en O7. Se conserva la garantía de cada empresa y se usan 90 días por defecto.

## O6 · equipo, cliente, documentos e historial de presupuestos

La columna derecha queda sin importes. Presupuesto incorpora etiquetas de tipo, disponibilidad y versiones desplegables. Docker Compose publicó API y web en localhost:8080. Playwright recorrió las seis etapas con Marco Vélez y Hernán Mendoza, abrió versiones y probó el visor CDK con flechas y Esc en ST-1065. Sin claves activas para comprobar la revelación en TecnoSur. Capturas de diagnóstico, aprobación y reparación en Front/.angular/orden/O6-hmendoza-{1,2,3}.png a 1366 × 768. Lint y 25 pruebas de dominio correctas, EF sin cambios pendientes.

## ajustes de revisión de la Parte 2

Título limitado a dos líneas, enlace Definir fecha, antigüedad del envío y motivos en botones. Compose arranca en Production. Con una anulación temporal Development y Seed habilitado se creó ST-1082 con PIN aleatorio cifrado. Se reutiliza el usuario demo de inicio en arranques repetidos. Playwright verificó con Marco Vélez y Hernán Mendoza Definir fecha, Mostrar/Ocultar y el aumento de eventos «vio la clave», sin el PIN en pantalla al ocultarlo. La auditoría solo registra actor y orden.

## avisos de servicio y recordatorio único por presupuesto

EF aplicó 20261212113715_ServiceOrderNotices en localhost:5433. Cola transaccional con aislamiento por empresa, clave única por orden, versión y tipo, vencimiento a 24 h, validación de estado y reintentos. Solo se programan nuevos envíos con enlace. WhatsApp:ServiceOrders utiliza el transporte de perfiles con SenderId, GraphVersion, AccessToken, Language y Template de cuatro campos (empresa, orden, mensaje, enlace). Sin configuración se usa correo. Tras reconstruir Docker, Playwright verificó en Mailpit los dos enlaces de ST-1083 y su actividad. Se adelantó únicamente el vencimiento de prueba tras comprobar las 24 h. Un solo recordatorio incluso tras reiniciar. Como en cualquier envío externo, un corte después de la aceptación y antes de guardar la respuesta puede provocar un reintento.

## permisos de taller, ventas y entrega

Docker y Playwright con Marco Vélez, Kevin Jaramillo (Ventas) y Hernán Mendoza. Caja y propietario ven la firma. Técnico ve el motivo del bloqueo. API devolvió 403 para entrega, edición de líneas enviadas y cancelación por el técnico y para cambios de diagnóstico por Ventas. Se distingue el permiso Deliver de Edit y se valida también en el tablero.

## fechas relativas, plurales y moneda en presupuesto y caja

Tras publicar, Playwright comprobó que caja admite 1234,56 y 1.234,56 y muestra $1.234,56. El enlace público de ST-1083 muestra $28,75. Actividad muestra tiempos relativos recientes con fecha completa disponible.

## verificación de entrega, avisos y diseño adaptable

Docker Compose publicó API y web en localhost:8080. Playwright recibió ST-1085 por API como propietario, Marco inició el diagnóstico y cargó las líneas por API, envió desde la ficha, el cliente aprobó el enlace real de Mailpit y Marco completó los pasos y la prueba final. Kevin (Ventas) cobró y entregó con firma. Subtotal $100,00, IVA $15,00, abono $20,00, pago $95,00, saldo $0,00. Garantía configurada de TecnoSur de 30 días hasta el 11 ene 2027.

PostgreSQL confirmó GEN-CHG-90W de 6 a 5, reserva liberada y una sola salida ServiceUse. La repetición devolvió 409. La prueba preliminar ST-1084 también consumió una unidad (7 a 6). Se conservan ambas órdenes de prueba. Actividad y Mailpit muestran presupuesto, listo y entrega una vez cada uno. Tras adelantar el vencimiento del recordatorio de ST-1085 se omitió por aprobación previa. Si el cliente responde antes del primer envío se manda copia. WhatsApp real sin probar por falta de configuración.

Comparación tras pulsar las seis etapas de la maqueta en Chromium. Archivos locales en Front/.angular/orden/Comparativa1920.png (1920 × 1000), Comparativa1366.png (1366 × 768) y Comparativa390.png (390 × 844). Se ajustaron iconos, garantía, pago, alineación de equipo y tabla móvil. Sin desbordamiento horizontal de página. Se conserva la navegación de empresa, el paso es informativo y no aparece el aviso de demostración. El historial propio y los datos reales cambian la altura. Lint, 25 pruebas de dominio y 6 de integración (CatalogAndServiceTests, QuoteSeedTests, ServiceBoardTests) correctas. EF sin cambios pendientes.

## Retomar
Parte 3 publicada.
