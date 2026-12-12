# Empresas del superadministrador · Pendientes

## Parte 1 · Lista de empresas

- [x] E1 · Endpoint de lista, métricas, filtros y contadores.
- [ ] E2 · Listado responsive, filtros y vistas.
- [ ] E3 · Selección múltiple, reenvío y exportación.

## Parte 2 · Ficha de la empresa

- [ ] E4 · Resumen, encabezado y navegación.
- [ ] E5 · Buscador y grupos de acciones.
- [ ] E6 · Acceso auditado a la empresa.

## Parte 3 · Secciones y zona de riesgo

- [ ] E7 · Usuarios y accesos.
- [ ] E8 · Módulos, plan y facturación.
- [ ] E9 · Datos, configuración técnica e historial.
- [x] E10 · Zona de riesgo y verificación final.

## Inventario previo

- Empresa ya usa `Company.IsTest` y la migración `20261210040839_TestCompanySpaces` con los tres patrones solicitados. El directorio y el panel excluyen pruebas por defecto.
- El acceso de soporte se apoya en `SupportAccessGrant`, sesiones de autenticación y la acción «Entrar como soporte». El listado conserva ese flujo. No hay que crear una segunda entidad de soporte.
- Ya existen `AuditLog`, el historial filtrable por empresa y el servicio `ConfirmDialogService`. Las operaciones existentes se reutilizan.
- El directorio existente incluye búsqueda básica, paginación y conteos. La versión anterior aplica el filtro de rubro después de paginar. También existen los flujos de alta, invitación, suspensión, reactivación y ficha.
- Playwright abrió ambas maquetas a 1366×768. La lista usa tarjetas de 300 px como mínimo, separación de 14 px, radios de 14 px y franja superior de 4 px. Su JavaScript separa atención sin duplicar filas, conmuta tarjetas/lista y controla la barra de selección. La ficha usa secciones con cortes en 1400, 1100 y 900 px, filtrado de acciones sin tildes y navegación por teclado. Referencias en `Front/.angular/empresas/`.

## Punto para retomar

- E2 · Conectar el endpoint nuevo a la pantalla de Empresas. Mantener la ficha y las operaciones existentes en su lugar hasta la Parte 2.

## Verificación de E1

- Docker publicó el endpoint. Playwright con el superadministrador comprobó orden por actividad, 14 valores por empresa, búsqueda, filtros, razón de atención, exclusión de 33 espacios de prueba y rechazo de una solicitud anónima. El directorio incluye 9 espacios reales no archivados en el entorno local.
- La lista nueva reutiliza el directorio, devuelve al propietario activo cuando existe una membresía y calcula los últimos 14 días en la zona de la empresa. La ruta anterior conserva su contrato y su orden predeterminado. No se necesitó una migración.