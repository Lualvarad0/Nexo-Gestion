# Empresas del superadministrador · Pendientes

## Parte 1 · Lista de empresas

- [x] E1 · Endpoint de lista, métricas, filtros y contadores.
- [x] E2 · Listado responsive, filtros y vistas.
- [x] E3 · Selección múltiple, reenvío y exportación.

## Parte 2 · Ficha de la empresa

- [x] E4 · Resumen, encabezado y navegación.
- [x] E5 · Buscador y grupos de acciones.
- [x] E6 · Acceso auditado a la empresa.

## Parte 3 · Secciones y zona de riesgo

- [x] E7 · Usuarios y accesos.
- [x] E8 · Módulos, plan y facturación.
- [x] E9 · Datos, configuración técnica e historial.
- [x] E10 · Zona de riesgo y verificación final.

## Inventario previo

- Empresa ya usa `Company.IsTest` y la migración `20261210040839_TestCompanySpaces` con los tres patrones solicitados. El directorio y el panel excluyen pruebas por defecto.
- El acceso de soporte se apoya en `SupportAccessGrant`, sesiones de autenticación y la acción «Entrar como soporte». El listado conserva ese flujo. No hay que crear una segunda entidad de soporte.
- Ya existen `AuditLog`, el historial filtrable por empresa y el servicio `ConfirmDialogService`. Las operaciones existentes se reutilizan.
- El directorio existente incluye búsqueda básica, paginación y conteos. La versión anterior aplica el filtro de rubro después de paginar. También existen los flujos de alta, invitación, suspensión, reactivación y ficha.
- Playwright abrió ambas maquetas a 1366×768. La lista usa tarjetas de 300 px como mínimo, separación de 14 px, radios de 14 px y franja superior de 4 px. Su JavaScript separa atención sin duplicar filas, conmuta tarjetas/lista y controla la barra de selección. La ficha usa secciones con cortes en 1400, 1100 y 900 px, filtrado de acciones sin tildes y navegación por teclado. Referencias en `Front/.angular/empresas/`.

## Punto para retomar

- Parte 3 disponible en http://localhost:8080. Pendientes de integración: facturación, exportación completa, respaldos, restauración desde respaldo y eliminación definitiva. Los cupos visibles usan la sobrescritura o el valor de maqueta (10 Básico, 12 Profesional, Empresarial sin tope predeterminado). No cambia la política de admisión de invitaciones.

## Verificación de E1

- Docker publicó el endpoint. Playwright con el superadministrador comprobó orden por actividad, 14 valores por empresa, búsqueda, filtros, razón de atención, exclusión de 33 espacios de prueba y rechazo de una solicitud anónima. El directorio incluye 9 espacios reales no archivados en el entorno local.
- La lista nueva reutiliza el directorio, devuelve al propietario activo cuando existe una membresía y calcula los últimos 14 días en la zona de la empresa. La ruta anterior conserva su contrato y su orden predeterminado. No se necesitó una migración.
## Verificación de E2

- Docker reconstruyó y publicó el front y el back. Angular pasó lint. Playwright comprobó búsqueda por identificador, vista lista en la URL, ausencia de empresas duplicadas, apertura del diálogo de soporte sin navegar y acceso a la ficha desde la tarjeta. El listado no presenta desbordamiento horizontal a 1366×768 ni a 390×844.

## Verificación de E3 y cierre de la Parte 1

- El front y el back compilaron y se publicaron con Docker Compose. Angular pasó lint. No se agregaron migraciones en la Parte 1.
- Con la sesión de superadministrador y la API real, Playwright comprobó la selección de empresas con estados distintos, el conteo de invitaciones elegibles, la confirmación antes del reenvío, la descarga CSV y la limpieza de la selección. Se canceló la confirmación de reenvío para conservar el enlace vigente de la empresa real.
- Se envió un aviso a un espacio de prueba mediante Mailpit. Playwright verificó la recepción en la bandeja local, el registro en auditoría, el rechazo de solicitudes anónimas y la validación de campos obligatorios.
- Capturas de la aplicación y la maqueta a 1366×768 y 390×844 en Front/.angular/empresas/comparativa-1366x768.png y Front/.angular/empresas/comparativa-390x844.png. El entorno local muestra 9 espacios reales y 33 pruebas ocultas. La maqueta usa datos de ejemplo y un marco de plataforma de dimensiones distintas. La aplicación conserva el layout de plataforma, incluido su menú inferior en móvil.

## Ajustes de revisión de la lista

- En tarjetas y lista, las etiquetas son Activa, Por activar, Suspendida y Archivada. El subtítulo combina rubro y ciudad cuando están disponibles. El seed de Development asigna Servicio técnico a TecnoSur cuando no tiene rubro. La preferencia se guarda en el JSON existente, sin migración.
- El progreso indica el motivo de una invitación vencida y calcula los días desde el envío cuando está vigente. Plan, Actividad y Orden usan menús CDK operables con teclado y actualizan la URL.
- Las suspendidas tienen fondo atenuado y logo desaturado. En móvil, la última tarjeta queda al menos 16 px por encima de la navegación al final del scroll. La barra de selección queda por encima de la navegación inferior.
- Docker Compose reconstruyó la API y el front para aplicar el seed. Angular pasó lint. Playwright verificó con la API real los menús por teclado, los filtros, las etiquetas, el rubro de TecnoSur, el progreso vencido y el espaciado móvil. Capturas en Front/.angular/empresas/revision-1366x768.png, revision-390x844.png y revision-seleccion-390x844.png.
- El siguiente paso sigue siendo E4. La ficha queda pendiente de la aprobación de esta revisión.

## Verificación de E4

- Front y back compilaron. EF desde Windows por localhost:5433 confirmó que todas las migraciones registradas están aplicadas y que el modelo coincide con la última migración.
- Docker Compose publicó el resumen y Playwright verificó TecnoSur con la API real, rechazo anónimo, seis cifras, pestaña Historial en la URL, diálogo de aviso y ausencia de desbordamiento a 1366×768 y 390×844.
- El próximo cobro aparece como «Sin programar» porque aún no hay una fuente de programación de cobros. Las variaciones usan dos ventanas consecutivas de 30 días en la zona de la empresa.
- La lista muestra el último acceso relativo y «Sin datos de ubicación» cuando faltan ambos campos. E4 no requirió migración.

## Verificación de E5

- Publicado con Docker Compose. Playwright verificó el atajo /, búsqueda sin tildes ni mayúsculas, navegación con flechas y Enter, seis grupos, 14 barras de órdenes reales y salud de la cuenta.
- Quedan como Próximamente los controles de cierre general de sesiones y 2FA, transferencia, descuentos, facturas y pagos, funciones en prueba, WhatsApp, exportación e importación desde plataforma, respaldos y eliminación definitiva. El acceso como propietario se conecta en E6. Las acciones de edición, módulos, cupos, invitaciones y estado reutilizan las pantallas existentes.

## Verificación de E6 y cierre de la Parte 2

- Se amplió SupportAccessGrant con modos Soporte y Propietario y control de escritura. El selector inicia en solo lectura. Las sesiones conservan la identidad del superadministrador, tienen vencimiento, muestran una barra de acceso y registran la entrada y la salida.
- EF aplicó 20261212042602_CompanySupportAccessModes desde Windows por localhost:5433. La lista de migraciones quedó aplicada y no hay diferencias pendientes en el modelo. Front y back compilaron, Docker Compose publicó ambos servicios y Angular pasó lint.
- Playwright verificó con la API real el motivo, ambos modos en solo lectura, el rechazo de escrituras con 403, el aislamiento de la sesión de plataforma, el camino con edición hasta la validación de datos, el aviso en Mailpit y la auditoría de entrada y salida. También verificó el acceso rápido a restablecimiento de contraseña con la empresa preseleccionada.
- Capturas de la ficha de TecnoSur junto a la maqueta en Front/.angular/empresas/ficha-comparativa-1366x768.png y ficha-comparativa-390x844.png. Se conserva el layout de plataforma. Los datos de ejemplo de la maqueta difieren de los del entorno local y el próximo cobro queda sin programar hasta disponer de una fuente de facturación.

## E7 · usuarios y accesos

Filtro de estado, búsqueda y acciones auditadas del equipo. TecnoSur mostró 16 accesos activos y uno retirado. Docker Compose y Playwright en localhost:8080 con API real. Sin cambios de esquema.

## E8 · módulos y plan de la empresa

Módulos y plan separados, con acceso a edición y cupos. Facturación pendiente del proveedor de pagos. Docker Compose y Playwright en localhost:8080 con API real. Sin cambios de esquema.

## E9 · datos, configuración técnica e historial

Descarga JSON verificada con 22 clientes, 45 órdenes y 39 productos. Zona y moneda de la empresa, edición básica e historial filtrado. No incluye respaldo restaurable ni exportación de registros. Docker Compose y Playwright en localhost:8080 con API real. Sin cambios de esquema.

## E10 · zona de riesgo y verificación final

Se comprobó el bloqueo de confirmaciones vacías y se cancelaron archivo y suspensión sin modificar TecnoSur. Lint correcto. Capturas 1366×768 en Front/.angular/empresas/ficha-final.png y lista-final.png. Eliminación definitiva pendiente de respaldo final. Docker Compose y Playwright en localhost:8080 con API real. Sin cambios de esquema.
