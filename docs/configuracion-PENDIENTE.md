# Configuración de la empresa

## Inventario del 16/12/2026 antes de editar
QA 8081, revisión e1c77dd. La pantalla general ofrece fuentes de importación, inventario, módulos, tarifas, comprobante, pagos, recordatorio de retiro y WhatsApp. Dos entradas del menú de cuenta llevan a la pantalla general y a la técnica. Esta usa pestañas de órdenes, comprobante, recordatorios y pagos con guardados independientes. Existen policy CompanyAdministrator, guard de activación, impresión para miembros, Company, Branch, preferencias técnicas JSON, imagen binaria y configuración de tablero. Faltan navegación unificada, edición concurrente y los campos indicados abajo. Referencia visual en maqueta-configuracion.html (tarjetas, pestañas subrayadas y barra de cambios). Evidencia local Front/.angular/k-ref.png y k-before.png.

Se conserva lo ya implementado en perfil-PENDIENTE, mensajeria-PENDIENTE, recordatorios-PENDIENTE y clientes-PENDIENTE. No existe documentos-PENDIENTE. Búsqueda se sigue en busqueda-PENDIENTE.md.

## Parte 1
- [x] K1 Navegación por URL y permisos, caché por empresa, cambios y conflicto, identidad, logo y sucursales.
- [ ] K2 Numeración, plazos, reglas, tipos y campos de equipo.
- [ ] K3 IVA, precios, redondeo, pagos y listas en presupuesto, ventas y caja. Verificar ST-1049 y logo en PDF.
## Parte 2
- [ ] K4 Comprobantes adaptables, 12 opciones, variables, vista previa y PDF de prueba, entrega e informe.
- [ ] K5 Integrar conexión existente, modalidades, plantillas, recordatorios y prueba de correo.
- [ ] K6 Horario y días del resumen y umbrales del motor existente.
## Parte 3
- [ ] K7 Plan, uso, solicitud por ticket y cortesía configurable por plataforma.
- [ ] K8 Comprobar permisos y auditoría por sección sin secretos.
- [ ] K9 Revisar consumidores y constantes restantes.
- [ ] K10 Accesibilidad y responsive a tres tamaños.
- [ ] K11 Pruebas de integración y Playwright de permisos, concurrencia, validaciones y formatos.
- [ ] K12 Capturas, inventario de cambios y cuatro PDF de ST-1043.

K1 · GET y PUT settings/configuration, POST y DELETE logo, xmin en transacción y bloqueo por empresa. Logo QA de prueba diseñado para TecnoSur (no había archivo), recorte validado en 400 px en menú y en /ingresar?empresa=ws-tecnosur. Seguimiento usa el slug del token. V-322 muestra el logo en el PDF. Versión obsoleta devolvió 409. Matriz Guayaquil protegida y bajas lógicas. El RUC de demostración genera advertencia de módulo 11. Entradas anteriores disponibles para importaciones y ajustes aún sin trasladar. Retomar en K2.
