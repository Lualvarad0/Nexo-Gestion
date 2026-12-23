# Tablas en móvil · PENDIENTE

Regla pedida por David (2026-12-16): en pantallas de 768 px o menos ninguna tabla se desliza horizontalmente; cada fila se muestra como tarjeta. Trabajo y pruebas en QA 8081 (`nexo-msg-qa`). La instancia pública de 8080 no se toca. Un commit por tarea.

## Checklist

- [x] T1 Inventario de tablas y estado actual en 390×844.
- [x] T2 Componente compartido: directiva `nxResponsiveTable` con papeles por columna, tarjeta en ≤768 px, acción principal + «⋯» en panel inferior (CDK Overlay), tarjeta tocable, selección múltiple.
- [x] T3 Filtros y orden en panel inferior con botón «Filtros (N)», «Cargar más» en lugar de la paginación numérica, búsqueda fija arriba.
- [x] T4 Casos especiales: líneas del presupuesto de la orden y tablas de resumen con muchas columnas numéricas.
- [x] T5 Aplicar el componente a todas las tablas del inventario sin cambiar escritorio.
- [x] T6 Verificación con Playwright en 390×844, 768×1024 y 1366×768, capturas, y regla en docs/arquitectura.md.

## T1 · Inventario (QA 8081, 390×844, Hernán y Andrés)

Medición con Playwright: `document.documentElement.scrollWidth` y ancho de cada `.table-wrap`/`table` frente al ancho de la ventana (390). Capturas en la carpeta temporal de la sesión.

Leyenda del estado actual:
- **Apilada**: `table.data.stack`; cada celda pasa a fila «etiqueta · valor». No desborda, pero cada fila ocupa toda la pantalla (8 a 12 líneas por registro), sin jerarquía ni acción principal.
- **Desliza**: la tabla mantiene sus columnas y el contenedor se desplaza en horizontal (incumple la regla).
- **Oculta columnas**: CSS propio esconde columnas para que quepa.
- **Propia**: la pantalla ya trae una lista móvil hecha a mano.

Recuento corregido con el código de las plantillas de aplicación (sin ejemplos ni pruebas) — 54 elementos `<table>` en 39 archivos. «Reportes» aún no existe (entrada «próximamente» del menú); su papel lo cumplen los resúmenes de Ventas, Stock, Visitas y el panel de la plataforma.

### Clientes
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Directorio de clientes | /app/clientes/directorio | customers/directory-page.ts | Apilada, ~12 líneas por cliente |
| Ficha: órdenes de servicio | /app/clientes/directorio/:id (Resumen) | customers/customer-detail-page.ts | Apilada |
| Ficha: Facturas | idem (Compras y pedidos) | idem | Apilada |
| Ficha: Pedidos | idem | idem | Desliza si hay filas |
| Ficha: Facturas con saldo | idem (Pagos y saldos) | idem | Desliza si hay filas |
| Segmentos: clientes por segmento | /app/clientes/segmentos | customers/segments-page.ts | **Desliza** (569 px) |
| Seguimientos | /app/clientes/seguimientos | customers/follow-ups-page.ts | Apilada |
| Clientes de servicio técnico | /app/clientes-servicio | customers/service-customers-page.html | Propia (lista `.directory-mobile`); la tabla se oculta |
| Historial del cliente de servicio | /app/clientes-servicio/:id | customers/service-customer-page.html | Apilada |
| Importación CSV (diálogo) | Clientes de servicio › Importar | customers/directory-import.html | Desliza dentro del diálogo |

### Inventario y stock
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Catálogo | /app/inventario/catalogo | inventory/catalog-page.html | Apilada, paginación numérica |
| Producto: existencias por ubicación | /app/inventario/catalogo/:id | inventory/product-detail-page.ts | Apilada |
| Ubicaciones (3 tablas) | /app/inventario/ubicaciones | inventory/locations-page.html | Apilada |
| Repuestos (Productos y stock del taller) | /app/inventario/repuestos | inventory/workshop/parts-tab.html | **Desliza** (652 px), paginación numérica |
| Herramientas y kits | /app/inventario/herramientas | inventory/workshop/tools-tab.html | **Desliza** (733 px) |
| Movimientos del taller | /app/inventario/movimientos | inventory/workshop/movements-tab.ts | **Desliza** (701 px) |
| Materiales usados (orden/visita) | Orden y visita | inventory/workshop/materials-used.html | Oculta columnas |
| Herramientas (pantalla antigua sin ruta) | — | inventory/tools-page.html (2 tablas) | Apilada |
| Resumen de stock (2 tablas) | /app/stock/resumen | stock/stock-summary-page.ts | Apilada |
| Existencias | /app/stock/existencias | stock/stock-list-page.ts | Apilada |
| Ingresar mercadería (líneas) | /app/stock/ingreso | stock/stock-entry-page.ts | **Desliza** y desborda la página (438 px) |
| Lo que más sale | /app/stock/salidas | stock/outflows-page.ts | Apilada |
| Movimientos y Traslados | /app/stock/movimientos, /traslados | stock/movements-page.ts | Apilada |
| Toma física (2 tablas) | /app/stock/toma | stock/counts-page.html | Apilada |

### Compras y pedidos
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Proveedores | /app/compras/proveedores | purchasing/suppliers-page.ts | Apilada |
| Órdenes de compra + líneas + recepciones + diálogo (4) | /app/compras/ordenes | purchasing/purchase-orders-page.ts | Lista apilada; tablas internas deslizan |
| Recepciones | /app/compras/recepciones | purchasing/receptions-page.ts | Apilada |
| Pedidos de clientes + líneas + diálogo (3) | /app/compras/pedidos | purchasing/customer-orders-page.ts | Lista apilada; tablas internas deslizan |

### Ventas
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Resumen: últimas ventas | /app/ventas/resumen | sales/sales-summary-page.ts | **Desliza** (507 px) |
| Ventas y facturas | /app/ventas/facturas | sales/sales-list-page.ts | Apilada, ~9 líneas por factura |
| Nueva venta (líneas) | /app/ventas/nueva | sales/new-sale-page.ts | Sin líneas no se ve; con líneas desliza |
| Detalle de factura (diálogo) | Ventas › factura | sales/sale-dialogs.ts | Desliza |
| Pagos: facturas con saldo / pagos recibidos | /app/ventas/pagos | sales/collections-page.ts | **Desliza** (689 y 500 px) |
| Entregas pendientes / entregadas | /app/ventas/entregas | sales/pickups-page.ts | Apilada |

### Servicio técnico y visitas
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Todas las órdenes (vista Lista) | /app/servicio/ordenes?vista=lista | service/orders-page.html | **Desliza** (732 px), paginación numérica |
| Presupuesto de la orden | /app/servicio/ordenes/:id | service/order-detail-page.html | Oculta la columna Precio |
| Resumen de próximas visitas | /app/visitas/resumen | visits/visits-summary-page.ts | **Desliza** (417 px) |
| Listas de visitas | /app/visitas/pendientes, realizadas y seguimientos | visits/visit-table.ts | Apilada |

### Equipo, perfil y configuración
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Usuarios | /app/equipo/usuarios | team/members-page.ts | Apilada |
| Equipos de trabajo | /app/equipo/equipos | team/team-pages.ts | Apilada |
| Roles y permisos (matriz) | /app/equipo/roles | team/team-pages.ts | **Desliza** (573 px) |
| Invitaciones | /app/equipo/invitaciones | team/team-pages.ts | Apilada |
| Perfil: avisos por canal (matriz) | /app/perfil/notificaciones | profile/profile-page.ts | Desliza según canales |
| Configuración | /app/configuracion/* | settings/* | Sin tablas (formularios y tarjetas) |

### Superadministrador
| Tabla | Ruta | Archivo | Hoy en 390 |
| --- | --- | --- | --- |
| Panel: empresas que requieren atención | /plataforma/panel | platform/dashboard-page.ts | **Desliza** y desborda la página (608 px) |
| Empresas en vista lista | /plataforma/empresas?vista=lista | platform/companies-page.html | Propia (tarjetas `article`), sin tabla |
| Usuarios de la ficha de empresa | /plataforma/empresas/:id?seccion=usuarios | platform/platform-company-page.html | Propia (lista), sin tabla |
| Auditoría / Historial | /plataforma/historial y ficha › Historial | platform/audit-page.ts | Propia (grupos), paginación numérica |
| Invitaciones, Usuarios, Planes, Facturación, Estado | /plataforma/* | platform/* | Propias, sin tabla |

Las pantallas «Propia» ya cumplen la regla. Se mantienen, y se les aplica «Cargar más» donde tienen paginación numérica.

## T4 y T5 · Adaptación

Se anotaron las 54 tablas en las 39 plantillas, incluidas las líneas anidadas en Compras y Pedidos y la alternativa accesible de la gráfica de stock. Las listas propias de Empresas, Usuarios de plataforma e Historial conservan sus tarjetas. La agenda es calendario. Las listas de visitas están en Pendientes, Realizadas y Seguimientos. Configuración sigue usando sus formularios y filas de campos.

En el catálogo se cargan 10 productos por bloque móvil y 20 por página en escritorio. En Movimientos faltaban cuatro claves del dominio (consumo, reserva, liberación y devolución). Se añadieron para que la vista pueda renderizar todas las filas. El directorio técnico se verifica con Marco y comparte las tarjetas hasta 768 px inclusive.

## T6 · Verificación en QA 8081

Playwright en Chrome con Hernán, Marco (directorio técnico) y Andrés (plataforma). 46 rutas y 9 vistas adicionales, 55 casos × 3 tamaños. Se probaron apertura de cliente al tocar la fila, acción secundaria mediante «⋯», Escape, filtros, detalle de factura, líneas anidadas y carga acumulada de 10 a 20 productos. El CSV se validó sin importar. Presupuesto real de ST-1043, diagnóstico de $25,00 y total $28,75.

En 390×844 y 768×1024 no se encontró desplazamiento horizontal en las tablas visibles. En 1366×768 no quedaron tarjetas de la directiva. Se conservó el comportamiento de escritorio, incluido el desplazamiento interno del diálogo de detalle de factura. No se hizo comparación píxel a píxel. El caso de materiales del asistente de visita se cubrió en código, sin captura del paso con líneas reales porque las únicas visitas con materiales (V-321 y V-322) ya estaban finalizadas. La antigua pantalla de herramientas no tiene ruta. No se reabrieron visitas ni se generaron movimientos.

Las capturas y el índice están en [la galería local](../Front/.angular/movil/index.html) dentro de la carpeta de artefactos ignorada por Git. La prueba repetible está en `Front/e2e/tablas-movil.spec.ts` y la norma en [arquitectura.md](arquitectura.md).

Medidas en px, ancho del documento / mayor ancho de desplazamiento de una tabla o contenedor visible. Un guion indica una vista sin tabla visible.

| Caso | 390×844 | 768×1024 | 1366×768 |
|---|---:|---:|---:|
| cliente-pagos | 390 / 360 | 768 / 710 | 1366 / 1068 |
| cliente-servicio-ordenes | 390 / 360 | 768 / 710 | 1366 / 1068 |
| clientes-directorio | 390 / 362 | 768 / 712 | 1366 / 1068 |
| clientes-directorio-detalle | 390 / 360 | 768 / 710 | 1366 / 1068 |
| clientes-segmentos | 390 / 360 | 768 / 710 | 1366 / 1068 |
| clientes-seguimientos | 390 / 360 | 768 / 710 | 1366 / 1068 |
| clientes-servicio | 390 / 360 | 768 / 710 | 1366 / 1068 |
| clientes-servicio-detalle | 390 / 360 | 768 / 710 | 1366 / 1068 |
| compra-lineas | 390 / 362 | 768 / 712 | 1366 / 1068 |
| compras-ordenes | 390 / 362 | 768 / 712 | 1366 / 1068 |
| compras-pedidos | 390 / 362 | 768 / 712 | 1366 / 1068 |
| compras-proveedores | 390 / 362 | 768 / 712 | 1366 / 1068 |
| compras-recepciones | 390 / 362 | 768 / 712 | 1366 / 1068 |
| configuracion-empresa | 390 / — | 768 / — | 1366 / — |
| empresas-detalle | 390 / — | 768 / — | 1366 / — |
| empresas-vista-lista | 390 / — | 768 / — | 1366 / — |
| equipo-equipos | 390 / 362 | 768 / 712 | 1366 / 1068 |
| equipo-invitaciones | 390 / 362 | 768 / 712 | 1366 / 1068 |
| equipo-roles | 390 / 362 | 768 / 712 | 1366 / 1068 |
| equipo-usuarios | 390 / 362 | 768 / 712 | 1366 / 1068 |
| factura | 390 / 362 | 768 / 712 | 1366 / 1186 |
| historial | 390 / — | 768 / — | 1366 / — |
| importacion | 390 / 328 | 768 / 710 | 1366 / 1068 |
| inventario-catalogo | 390 / 362 | 768 / 712 | 1366 / 1094 |
| inventario-catalogo-detalle | 390 / 360 | 768 / 710 | 1366 / 701 |
| inventario-herramientas | 390 / 360 | 768 / 710 | 1366 / 1068 |
| inventario-movimientos | 390 / 360 | 768 / 710 | 1366 / 1068 |
| inventario-repuestos | 390 / 360 | 768 / 710 | 1366 / 1068 |
| inventario-ubicaciones | 390 / 360 | 768 / 710 | 1366 / 1068 |
| invitaciones | 390 / — | 768 / — | 1366 / — |
| orden-compra | 390 / 362 | 768 / 712 | 1366 / 1068 |
| panel | 390 / 320 | 768 / 598 | 1366 / 1020 |
| pedido | 390 / 362 | 768 / 712 | 1366 / 1068 |
| pedido-lineas | 390 / 362 | 768 / 712 | 1366 / 1068 |
| perfil-notificaciones | 390 / 360 | 768 / 710 | 1366 / 1068 |
| recepcion | 390 / 362 | 768 / 712 | 1366 / 1068 |
| servicio-ordenes-detalle | 390 / 360 | 768 / 710 | 1366 / 692 |
| servicio-ordenes-vista-lista | 390 / 360 | 768 / 710 | 1366 / 1068 |
| stock-existencias | 390 / 362 | 768 / 712 | 1366 / 1068 |
| stock-ingreso | 390 / 320 | 768 / 670 | 1366 / 1026 |
| stock-movimientos | 390 / 362 | 768 / 712 | 1366 / 1068 |
| stock-resumen | 390 / 360 | 768 / 710 | 1366 / 701 |
| stock-salidas | 390 / 362 | 768 / 712 | 1366 / 1068 |
| stock-toma | 390 / 362 | 768 / 712 | 1366 / 1068 |
| stock-traslados | 390 / 362 | 768 / 712 | 1366 / 1068 |
| ventas-entregas | 390 / 362 | 768 / 712 | 1366 / 1068 |
| ventas-facturas | 390 / 362 | 768 / 712 | 1366 / 1186 |
| ventas-nueva | 390 / 360 | 768 / 710 | 1366 / 701 |
| ventas-pagos | 390 / 360 | 768 / 710 | 1366 / 689 |
| ventas-resumen | 390 / 360 | 768 / 710 | 1366 / 1068 |
| visitas-agenda | 390 / — | 768 / — | 1366 / — |
| visitas-pendientes | 390 / 362 | 768 / 712 | 1366 / 1068 |
| visitas-realizadas | 390 / 362 | 768 / 712 | 1366 / 1068 |
| visitas-resumen | 390 / 360 | 768 / 710 | 1366 / 525 |
| visitas-seguimientos | 390 / 362 | 768 / 712 | 1366 / 1068 |
