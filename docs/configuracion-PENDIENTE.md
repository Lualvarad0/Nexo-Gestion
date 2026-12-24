# Configuración de la empresa

## Inventario del 16/12/2026 antes de editar
QA 8081, revisión e1c77dd. La pantalla general ofrece fuentes de importación, inventario, módulos, tarifas, comprobante, pagos, recordatorio de retiro y WhatsApp. Dos entradas del menú de cuenta llevan a la pantalla general y a la técnica. Esta usa pestañas de órdenes, comprobante, recordatorios y pagos con guardados independientes. Existen policy CompanyAdministrator, guard de activación, impresión para miembros, Company, Branch, preferencias técnicas JSON, imagen binaria y configuración de tablero. Faltan navegación unificada, edición concurrente y los campos indicados abajo. Referencia visual en maqueta-configuracion.html (tarjetas, pestañas subrayadas y barra de cambios). Evidencia local Front/.angular/k-ref.png y k-before.png.

Se conserva lo ya implementado en perfil-PENDIENTE, mensajeria-PENDIENTE, recordatorios-PENDIENTE y clientes-PENDIENTE. No existe documentos-PENDIENTE. Búsqueda se sigue en busqueda-PENDIENTE.md.

## Parte 1
- [x] K1 Navegación por URL y permisos, caché por empresa, cambios y conflicto, identidad, logo y sucursales.
- [x] K2 Numeración, plazos, reglas, tipos y campos de equipo.
- [x] K3 IVA, precios, redondeo, pagos y listas en presupuesto, ventas y caja. Verificar ST-1049 y logo en PDF.
## Parte 2
- [ ] K4 Comprobantes adaptables, 12 opciones, variables, vista previa y PDF de prueba, entrega e informe.
- [ ] K5 Integrar conexión existente, modalidades, plantillas, recordatorios y prueba de correo.
- [ ] K6 Horario y días del resumen y umbrales del motor existente.
## Parte 3
- [x] K7 Plan, uso, solicitud por ticket y cortesía configurable por plataforma. Hecho en `docs/planes-PENDIENTE.md` (PL1–PL7).
- [ ] K8 Comprobar permisos y auditoría por sección sin secretos.
- [ ] K9 Revisar consumidores y constantes restantes.
- [ ] K10 Accesibilidad y responsive a tres tamaños.
- [ ] K11 Pruebas de integración y Playwright de permisos, concurrencia, validaciones y formatos.
- [ ] K12 Capturas, inventario de cambios y cuatro PDF de ST-1043.

K1 · GET y PUT settings/configuration, POST y DELETE logo, xmin en transacción y bloqueo por empresa. Logo QA de prueba diseñado para TecnoSur (no había archivo), recorte validado en 400 px en menú y en /ingresar?empresa=ws-tecnosur. Seguimiento usa el slug del token. V-322 muestra el logo en el PDF. Versión obsoleta devolvió 409. Matriz Guayaquil protegida y bajas lógicas. El RUC de demostración genera advertencia de módulo 11. Entradas anteriores disponibles para importaciones y ajustes aún sin trasladar. 

K2 · EF Windows sobre QA (puente ef a 127.0.0.1:55481). Aplicadas 20261216063614_OrderPrefixSnapshot y 20261216064743_TenantEquipmentDelete. Se conserva ST- en órdenes antiguas, se fija el prefijo al crear cada orden. Se mantienen las políticas de filas del catálogo. Se probó alta de tipo temporal con campo secreto, desactivación y baja, quedan los 7 tipos anteriores. TecnoSur tenía garantía guardada de 90 días, se ajustó a 30 por petición expresa. Último número 1047 antes de la prueba, configurado 1049, creada ST-1049 y verificado siguiente 1050. Se rechazaron umbrales inválidos, numeración repetida y técnico (403). Pasaron 11 pruebas de ajustes y recepción.

K3 · Aplicada 20261216065113_SaleTaxSnapshot. EF Windows sin pendientes. Las ventas anteriores conservan su importe y las nuevas guardan tasa, impuesto y total. Los presupuestos guardan la política en cada versión. Caja refleja los cobros sobre los importes calculados, sin volver a sumar IVA. Por compatibilidad, hasta el primer guardado de Ventas cada empresa conserva el tratamiento anterior (ventas con IVA incluido y servicios con IVA adicional). Las listas son las opciones disponibles en la ficha de cliente.

QA 8081 · 17 pruebas correctas. Playwright con Hernán en 1366×768 cambió a 12 % incluido y volvió a 15 % adicional, redondeo a centavos. Nueva venta mostró $63,25 sobre $55 sin emitir factura. Se verificaron listas, tasa en ST-1049 y siguiente ST-1050. Evidencias en Front/.angular/ con nombres k-empresa.png, k-dirty.png, k-ordenes.png, k-1049.png, k-1050.png, k-tipos.png, k-ventas.png y k-322.pdf.

Revisión Parte 1 · Catálogo con etiquetas, Fecha en recepción, arrastre y edición por copia. Barra de cambios y aviso de RUC propios de empresa. QA 8081, 12 pruebas correctas. Playwright verificó arrastre, persistencia, descarte y posición al navegar en 1366×768 y 1920×1000. Copia de prueba eliminada. Capturas Front/.angular/k-global-rev.png y k-campos-rev.png.

**Retomar en K4** con la plantilla real de recepción adaptable a cuatro formatos y las opciones de entrega e informe. Parte 1 publicada en QA.
