# Clientes · creación y edición

## Parte 1 · Datos
- [x] C1 Modelo, migración de esquema y datos, conservación de vínculos y conteos.
- [x] C2 Validación de documentos en .NET y Angular, comprobación de duplicados por empresa, debounce y pruebas.

## Parte 2 · Formulario
- [x] C3 Vista previa, selector Persona/Empresa, progreso de facturación.
- [x] C4 Índice sticky y secciones, contactos, sucursales, mapa, ventas y más datos.
- [x] C5 Barra de guardado, rutas de alta y edición, confirmación de cambios.
- [x] C6 Versión rápida desde los cuatro flujos y completar faltantes al entregar o facturar.

## Parte 3 · Integración y cierre
- [x] C7 Consentimiento de mensajería, llamadas, contactos por rol, lista y filtros.
  - [x] Si falta consentimiento al pasar un aviso de orden o visita a manual, preguntar en la orden «¿El cliente acepta recibir avisos por WhatsApp?» con «Sí, acepta» / «No». Guardar fecha y usuario y habilitar Evolution desde la aceptación. Persistir la negativa para no repetir la pregunta y permitir cambios en la ficha.
  - [x] Filtro «Sin consentimiento de WhatsApp» en Clientes.
- [x] C8 Recorrido Playwright y comparación visual con maqueta en escritorio y móvil.

## Antes de editar · QA 8081 · be3be08

- Customer usa Name, IdNumber, PersonType (Natural/Legal), Size, Relationship, Segment, City, Address, Phone, Email, ContactName, Notes y DirectoryNotes. Índice único por empresa e identificación para activos. CustomerAddress ya tiene principal, alias, dirección, referencia, coordenadas y contacto de sucursal. No tiene ciudad. Las direcciones de los clientes de QA están solo en customers.
- Clientes usa CustomerDialog desde directorio?nuevo y el formulario de clientes de servicio. Registrar equipo usa el alta rápida de recepción. Servicio en sitio tiene alta rápida propia. Nueva venta y Agendar visita tienen selector de clientes existentes sin alta integrada. También escriben clientes las importaciones y la recepción heredada.
- 12 clientes, 0 eliminados. TecnoSur 9 (5 empresas, 8 direcciones) y Climatec Andina 3 (2 empresas, 3 direcciones). Cuatro identificaciones de 10 dígitos y ocho de 13. Cero duplicados en la empresa. 11 teléfonos (4 móviles y 7 fijos), 11 direcciones en clientes, 0 en customer_addresses. Huella MD5 de los campos originales ordenados por UUID 7b0baccff30d4a2bafab7428741cccc2. 11 órdenes con huella de id y customer_id 46c25d22f403bcba0f9ea9f403c0fb31.
- Playwright/Chrome a 1366×768 con Hernán. Capturas en Front/.angular/clientes-antes.png y clientes-maqueta.png. El formulario actual es modal, sin índice ni progreso. En la maqueta se alternaron Persona y Empresa, cédula 0912345675 y RUC 0992345675001 válidos. Versión rápida abre panel con foco. Evidencia cliente-p.png, cliente-e.png y cliente-quick.png. CSS con radio 16 px, secciones con padding 20×22, índice a 76 px y corte 1100 px, móvil 760 px. El JS renumera secciones, recalcula cinco datos y cambia las píldoras por tipo.
- EF Windows con NEXO_DESIGN_CONNECTION solo en proceso, puente TCP temporal 127.0.0.1:55481 al contenedor nexo-msg-qa-db-1. Última migración previa MessageReceipts sin pendientes.

## C1 · migración 20261215025118_CustomerProfiles

Aplicada a nexo-msg-qa por EF en Windows. Se conserva PersonType (Natural = Persona, Legal = Empresa), Name, IdNumber, Phone y DirectoryNotes. Se agregan OriginalName, campos fiscales, móviles normalizados, consentimiento sin presumir, condiciones comerciales y contactos con RLS forzada. CustomerAddress incorpora ciudad y se amplía a 250 caracteres. Separación aproximada en el primer espacio y, desde cuatro palabras, se toman las dos últimas como apellidos. La comprobación de identificación en el dominio permite calcular Incomplete. No se corrigen documentos históricos de forma automática.

| Control | Antes | Después |
|---|---:|---:|
| Clientes TecnoSur / Climatec | 9 / 3 | 9 / 3 |
| Personas / empresas | 5 / 7 | 5 / 7 |
| Órdenes vinculadas | 11 | 11 |
| Direcciones en customers / principales en customer_addresses | 11 / 0 | 11 / 11 |
| Nombres originales / respaldos | 12 / 0 | 12 / 12 |
| Teléfonos heredados | 11 | 11 |
| Duplicados de identificación | 0 | 0 |

Después: 4 cédulas, 1 RUC natural, 7 RUC de empresa, 4 móviles E.164 y 7 fijos. Ninguna diferencia en las dos huellas anteriores, ni en empresa, calle o ciudad de las 11 direcciones trasladadas. EF sin cambios pendientes de modelo, compilación correcta y 27 pruebas de dominio aprobadas. EF CLI 10.0.11 advirtió de la diferencia con runtime 10.0.16.

## C2 · identificación y duplicados

GET /api/clientes/verificar?tipo=Cedula&numero=... admite celular y excluir (UUID del cliente en edición). Busca dentro de la empresa actual y cuenta órdenes por cliente. El número de consumidor final se excluye de la búsqueda por documento. Las comprobaciones son locales, sin consulta de identidad al SRI. En sociedades y entidades públicas un fallo de módulo 11 permite continuar con aviso. Los errores de estructura y de módulo 10 bloquean.

QA 8081 con api y web reconstruidos sin dependencias. Playwright con Hernán en el modal existente a 1366×768 comprobó 0912345674 bloqueada, 0992345674001 con advertencia, 0912345675 y 0992345675001 aceptados. Cinco cambios rápidos generaron una sola petición tras 350 ms. Se encontró la misma ficha por cédula y por teléfono local, con el texto «1 orden» y navegación a la ficha. Captura Front/.angular/clientes-duplicado.png. La cédula de prueba 0923456781 ya existía y no pasa el módulo 10. El aviso de duplicado funciona aun así. No se modificaron clientes para probar.

48 pruebas de dominio y 21 de Angular aprobadas, con los mismos 21 vectores de documentos. 22 pruebas de integración seleccionadas aprobadas en serie con PostgreSQL aislado. La primera ejecución en paralelo tuvo un 409 de sesión y una ficha no disponible. Se ajustaron fixtures de importación, vencimiento y recepción con presupuesto, aprobación, prueba final, pago y firma. Tras publicar se comprobaron de nuevo las dos huellas y los conteos de C1.


## Parte 2 · formulario y alta rápida

- C3 y C4. Vista previa, selector accesible, progreso, índice por intersección y formulario reactivo tipado. Se conservan los campos comunes al alternar tipos. Contactos y sucursales se editan en la página. El mapa de Visitas se carga a pedido.
- C5. Rutas /app/clientes/nuevo y /app/clientes/:id/editar. API de perfiles por empresa en /api/v1/customers. La ficha incompleta puede guardarse con al menos un dato para reconocerla. Una identificación inválida indicada sí bloquea. El texto provisional «Sin nombre» no cuenta como nombre de facturación. La opción Consumidor final en una venta conserva la ficha original. Se impide convertir una ficha existente con datos en una ficha anónima por accidente.
- C6. Panel CDK compartido con Registrar equipo, Nueva venta, Servicio en sitio y Agendar visita. El alta sin número conserva el contacto real para completarlo después. El API de faltantes solo devuelve indicadores y permite completar lo que falta. La identidad de quien retira se valida por separado.
- Sin migraciones adicionales. Se reconstruyeron api y web con --no-deps en nexo-msg-qa. No se intervino el perfil público ni Evolution.
- Playwright con Hernán en 8081. Alta y edición de empresa con contacto y sucursal. Confirmación en PostgreSQL de las direcciones Principal y Norte después de editar. Los cuatro flujos devolvieron el alta rápida seleccionada. Se dejaron dos perfiles de ensayo y cuatro altas rápidas con prefijo QA en la base de desarrollo. No se emitió una factura ni se entregó una orden de prueba.
- Evidencia local en Front/.angular/clientes-persona.png, clientes-empresa.png, clientes-rapida.png (1366×768) y clientes-movil.png (390×844). Las pestañas generales de Clientes se omiten en alta y edición. Se conserva el shell agrupado de empresa. Confirmación de salida con cambios y comprobación del ancho en ambos tamaños.
- En ST-1025 se solicitó únicamente celular. En Nueva venta, para la ficha rápida se solicitó identificación, correo y dirección. Se comprobó el paso a confirmación como consumidor final sin emitir la factura. La prueba de integración comprueba la escritura de faltantes sin sobrescribir el nombre ni el celular.
- Última ejecución con 49 pruebas de dominio y 28 de integración seleccionadas en serie aprobadas. Angular compiló y lint pasó. Persisten los avisos CommonJS de Leaflet y MapLibre. PostgreSQL conserva los 12 respaldos originales, los 11 vínculos con órdenes con la misma huella de C1 y seis perfiles QA nuevos, 18 en total.

## C7 · integración

- Revisión 5cf0e84. «Válida» para cédula y pasaporte, «Válido» para RUC y exterior. +593 sin emoji en alta, panel rápido y perfil.
- Se reutilizan WhatsAppConsentAt y WhatsAppConsentBy para guardar también la negativa. No se reenvía automáticamente lo pendiente. La pregunta se muestra para el aviso manual de la orden o visita, con comprobación de empresa y vínculo. Una visita vinculada deja constancia en la orden. El recordatorio programado mantiene el correo de respaldo cuando existe.
- El presupuesto se distribuye a los contactos de aprobación con un evento por destino distinto. Se conserva el índice de orden, versión y tipo mediante una clave de destinatario derivada del teléfono o correo. No hay migraciones. Si no hay destinatarios por rol se usa el contacto principal.
- ST-1046 de QA. Recibido manual para el cliente y dos presupuestos manuales para dos aprobadores, sin ID de proveedor. Verificados «Llamar», negativa persistente tras recargar y «QA Retira» como receptor seleccionable. Filtros de datos incompletos y consentimiento en los dos directorios, con Hernán y Marco. Capturas c7-consent.png, c7-receiver.png y c7-filters.png en Front/.angular.
- API y web de QA reconstruidas. 32 pruebas de integración seleccionadas en serie pasaron con PostgreSQL temporal. Sin envío real de WhatsApp. Tras una caída por espacio en C: se recuperó Docker Desktop sin borrar datos y se levantaron solo los servicios de QA. No se operó Evolution ni el perfil público.

## C8 · Cierre en QA 8081

- Playwright con API real. Cédulas 0912345675 válida y 0912345674 inválida, duplicado 0923456781, pasaporte X12345 y exterior EC-0123. RUC 0992345675001 válido, 0992345674001 con advertencia y 0992345675000 bloqueado. Alta de Consumidor final sin datos del comprador.
- Alta rápida desde Registrar equipo. Se usó la API para preparar ST-1047 hasta Listo. En pantalla se completaron solo identificación, correo y dirección, conservando nombre y celular. Firma, cobro de 5,75 USD y entrega con saldo cero. Cuatro avisos manuales sin envío externo. Se aceptó con auditoría y se retiró el consentimiento de prueba tras verificar el filtro.
- Edición reversible de Comercial Megaredes con la misma dirección principal. Se conservaron las huellas de los 12 clientes y 11 vínculos originales de C1. Los registros nuevos de prueba permanecen en QA.
- Cuatro pruebas Playwright seleccionadas correctas tras repetir dos accesos limitados por HTTP 429. Comparativa local en Front/.angular/comparar-clientes.html con 18 PNG de Persona, Empresa y versión rápida a 1920×1000, 1366×768 y 390×844. Sin desbordamiento horizontal. Se conserva el shell agrupado. Tras ajustar espacios y barra móvil, Identificación empieza 1 px más abajo en escritorio y 3 px en móvil. Barra alineada en los tres tamaños.

Clientes cerrado. Tras la revisión, retomar Recordatorios R5–R11 y las visitas vencidas del 1 al 3 de diciembre en QA.
