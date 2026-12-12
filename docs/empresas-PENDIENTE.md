# Empresas del superadministrador · Pendientes

## Parte 1 · Lista de empresas

- [x] E1 · Endpoint de lista, métricas, filtros y contadores.
- [x] E2 · Listado responsive, filtros y vistas.
- [x] E3 · Selección múltiple, reenvío y exportación.

## Parte 2 · Ficha de la empresa

- [ ] E4 · Resumen, encabezado y navegación.
- [ ] E5 · Buscador y grupos de acciones.
- [ ] E6 · Acceso auditado a la empresa.

## Parte 3 · Secciones y zona de riesgo

- [ ] E7 · Usuarios y accesos.
- [ ] E8 · Módulos, plan y facturación.
- [ ] E9 · Datos, configuración técnica e historial.
- [ ] E10 · Zona de riesgo y verificación final.

## Inventario previo

- Empresa ya usa `Company.IsTest` y la migración `20261210040839_TestCompanySpaces` con los tres patrones solicitados. El directorio y el panel excluyen pruebas por defecto.
- El acceso de soporte se apoya en `SupportAccessGrant`, sesiones de autenticación y la acción «Entrar como soporte». El listado conserva ese flujo. No hay que crear una segunda entidad de soporte.
- Ya existen `AuditLog`, el historial filtrable por empresa y el servicio `ConfirmDialogService`. Las operaciones existentes se reutilizan.
- El directorio existente incluye búsqueda básica, paginación y conteos. La versión anterior aplica el filtro de rubro después de paginar. También existen los flujos de alta, invitación, suspensión, reactivación y ficha.
- Playwright abrió ambas maquetas a 1366×768. La lista usa tarjetas de 300 px como mínimo, separación de 14 px, radios de 14 px y franja superior de 4 px. Su JavaScript separa atención sin duplicar filas, conmuta tarjetas/lista y controla la barra de selección. La ficha usa secciones con cortes en 1400, 1100 y 900 px, filtrado de acciones sin tildes y navegación por teclado. Referencias en `Front/.angular/empresas/`.

## Punto para retomar

- Parte 1 publicada en http://localhost:8080. Al retomar, empezar por E4 en Front/src/app/features/platform/platform-company-page.ts. Revisar el contrato actual de la ficha y agregar GET /api/plataforma/empresas/{id}/resumen antes de adaptar el encabezado y la navegación.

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
