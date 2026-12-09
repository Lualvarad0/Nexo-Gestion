# Inventario · repuestos, insumos y herramientas — PENDIENTE

Documento vivo para continuar el rediseño de Inventario sin el prompt original. Cada tarea terminada se marca `[x]`
con los archivos tocados, compila y tiene su commit `feat(inventario): <tarea>`.

## Lo que ya existía (revisado al empezar, 2026-12-06)

- **Catálogo**: `Domain/Catalog/Product.cs` (Code, Name, Category texto, Supplier, Cost, CashPrice, CardPrice, TracksSerial,
  MinStock int, Photo). Pantalla `/app/inventario/catalogo` (+ ficha `catalogo/:id`) y `/app/inventario/ubicaciones`.
- **Stock**: `Domain/Inventory/Stock.cs` → `StockLevel` (ProductId, LocationId, Quantity int), `SerialUnit`, `StockMovement`
  (kardex: Entry, Exit, Transfer, Sale, Adjustment, ServiceUse), `InventoryCount` (tomas físicas).
  `Application/Inventory/StockLedger.cs` es el ÚNICO punto que cambia existencias (lo usan compras, ventas, servicio, tomas).
  Pantallas `/app/stock/*` (resumen, listado, entrada, movimientos, salidas, tomas). API `/api/inventory/*` (módulo Inventory).
- **Ubicaciones**: `Domain/Platform/Branch.cs` → `Location` (BranchId, Type: Warehouse|Store|Premises|Other, Responsible texto).
- **Reservas**: no existen como entidad; `Availability.ReservedAsync` (pedidos de cliente) calcula reservado desde líneas de pedido.
- **Herramientas**: `Domain/Tools/Tool.cs` (Code, Name, Type, Status: Available|Assigned|InField|Maintenance|Overdue, Location
  texto, ResponsibleUserId, AssignedFrom, DueOn, historial texto). Pantalla `/app/inventario/herramientas` («Herramientas y
  equipos», pestañas Herramientas y «Equipo y repuestos para reparaciones» = `GET /api/tools/repair-stock`). Se podía BORRAR.
- **Orden de servicio**: `Domain/Service/ServiceOrder*.cs`. Estados Received → Diagnosing → PendingApproval → Repairing →
  ReadyForDelivery → Delivered (matriz en `Application/Service/ServiceBoard.cs`). Presupuesto = `QuoteState`
  (Enviado|Aprobado|Rechazado) + monto + detalle de texto (sin líneas). Cobro = `ServiceCost`/`AdvancePaid`/`Balance`.
  Repuestos usados = `ServiceOrderPart` (descuenta stock al agregar, `MovementType.ServiceUse`).
- **Visitas**: `Domain/Visits/Visit*.cs`, `/api/visitas` (otro hilo está trabajando visitas: ver `docs/visitas-PENDIENTE.md`).
- **Roles**: `Domain/Identity/Permissions.cs` (CompanyOwner, CompanyAdmin, GeneralManager, Supervisor, Sales, Inventory
  [= «Bodega»], Technician, FieldStaff, ReadOnly) × módulos (Inventory, Tools, Service, Visits…) × acciones.
- **Tokens de color**: `Front/src/styles.css` → `[data-tone='blue|amber|violet|green|red|teal']` con `--tone-bg`,
  `--tone-border`, `--tone-solid`, `--tone-text`; gris = `.tone-neutral`. Íconos: `@lucide/angular` vía `shared/icons.ts` (ICONS).

## Fase 1 · Backend: modelo de datos

- [x] 1.1 Extender `Product` como «Artículo»: Kind (SaleProduct|SparePart|Supply|Tool), Unit (Unit|Meter|Liter|Milliliter|Gram|
  Syringe|Can|Roll|Box), AllowsDecimals, ChargedPerUnit, IsActive, Icon; MinStock a decimal. Cost = costo promedio ponderado,
  CashPrice = precio de venta (obligatorio para repuestos e insumos cobrables).
- [x] 1.2 Extender `Location`: tipos TechnicianKit, Vehicle, Workshop y ResponsibleUserId (kits).
- [x] 1.3 `StockLevel` y `StockMovement` a decimal(18,3); StockLevel.Reserved + RowVersion (xmin, concurrencia optimista);
  nuevos tipos de movimiento (Reserve, ReleaseReservation, SupplyUse, Return) y enlaces ServiceOrderId / VisitId.
  Regla: disponible = Cantidad − Reservada; no negativos salvo `CompanySettings` lo permita.
- [x] 1.4 Entidades nuevas: StockReservation (Active|Consumed|Released), ServiceRecipe + líneas, KitTarget, OrderMaterial,
  ToolLoan. Herramienta: estados Prestada (= Assigned) y DadaDeBaja (Retired), NextMaintenanceOn, RetiredReason.
- [x] 1.5 Migración reversible `InventoryRedesign` (int→numeric reversible; tipos nuevos sin pérdida) + seed de desarrollo:
  artículos de la maqueta, 6 herramientas, un kit por técnico, receta «Mantenimiento preventivo de laptop»
  (0.25 jeringa pasta térmica, 0.08 L alcohol, 0.1 lata limpiador).

## Fase 2 · Backend: endpoints (todos con EmpresaId del token)

Permisos: técnico ve stock, usa materiales en SUS órdenes, ve su kit, presta/devuelve herramientas a su nombre. Entradas,
ajustes, traspasos, precios, recetas y kits → Administrador/Owner/Supervisor o rol Inventory («Bodega»).
- [x] 2.1 `GET /api/inventario/resumen` { articulos, bajoMinimo, conReservas, valorStock (null para técnicos), ordenesEsperandoRepuesto[] }
- [x] 2.2 `GET /api/inventario/articulos?q&tipo&categoria&filtro=bajoMinimo|reservados&pagina` (stock, reservado, disponible,
  costo, precio, desglose «Bodega · 30 m en kits»; agotados y bajo mínimo primero). `POST/PUT /api/inventario/articulos`.
- [x] 2.3 `POST /api/inventario/entradas` (proveedor, factura, fecha, líneas con costo; recalcula costo promedio),
  `POST /traspasos`, `POST /ajustes` (cantidad contada → diferencia; motivo obligatorio), `GET /movimientos`.
- [x] 2.4 Kits: `GET /kits/mio`, `GET /kits/{ubicacionId}` (actual, ideal, faltante), `PUT /kits/{id}/ideal`,
  `POST /kits/{id}/solicitar-reposicion` (solicitud de traspaso + notificación).
- [x] 2.5 Herramientas: `GET /api/inventario/herramientas?estado=`, `POST /{id}/prestar|devolver|enviar-mantenimiento|
  recibir-mantenimiento|dar-de-baja`, `GET /{id}/historial`. NUNCA borrar.
- [x] 2.6 Materiales: `GET/PUT /api/servicio/ordenes/{id}/materiales`, `POST …/confirmar` (transacción: valida disponible,
  movimientos desde la ubicación de cada línea, consume reservas, congela costo, cobrables al cobro; responde total, costo,
  margen). Igual para `/api/visitas/{id}/materiales` (ubicación por defecto: kit del técnico).
- [x] 2.7 Reservas automáticas al aprobar presupuesto; sin stock → «Esperando repuesto» (bandera, no estado). Liberar al
  rechazar/cancelar.
- [ ] 2.8 Alertas: bajo mínimo → campana admin/bodega; job diario de herramientas vencidas y mantenimientos próximos.
  PENDIENTE: no hay entidad de notificaciones genérica: la campana del header (`layout/company/header/company-header.html`)
  solo muestra los tickets de soporte (`support.unread()`). Hacer: entidad `Notification` (UserId, Título, Texto, Enlace, LeídaEn) + `GET/POST /api/notificaciones` +
  campana en el header; publicar al bajar del mínimo (en `StockLedger.RemoveAsync`/`AdjustAsync`), al crear una
  `KitReplenishmentRequest` y desde un `BackgroundService` diario (ver `PickupReminders` como patrón de job) para
  herramientas con `DueOn < hoy` y `NextMaintenanceOn` en los próximos 7 días. Mientras tanto: el resumen ya devuelve
  `herramientasVencidas`, `bajoMinimo` y las solicitudes pendientes están en `GET /api/inventario/kits/solicitudes`.
- [x] 2.9 Pruebas unitarias: costo promedio, no negativos, concurrencia última unidad, reservas, confirmación, margen.

## Fase 3 · Frontend: pantalla Inventario (`/app/inventario/{repuestos|herramientas|mi-kit|movimientos}`)

- [x] 3.0 Encabezado (ícono cajas en cuadro turquesa 40px, «Inventario», subtítulo, botones «Registrar entrada» y «Nuevo
  artículo» con permiso) + pestañas subrayadas con contadores («Herramientas · 1 vencida» rojo, «Mi kit · reponer 3» ámbar).
- [x] 3.1 Repuestos e insumos: 4 indicadores-filtro (azul, rojo, violeta, verde solo admin), franja roja + «Crear pedido al
  proveedor», buscador + segmentado Todos/Repuestos/Insumos + categoría + conteo, tabla completa (ver requisitos en
  el prompt: tipo coloreado, barra contra mínimo, reservado violeta con candado, disponible, costo, precio o «No se cobra»,
  dónde está, «+ Entrada» y menú ⋯). Decimales sin ceros y unidad pluralizada. Responsive <1250 / móvil.
- [x] 3.2 Herramientas: segmentado con contadores, tabla (estado en píldora, quién la tiene con avatar, préstamo, próximo
  mantenimiento), acción principal según estado (Prestar / Recibir devolución / Recibir de mantenimiento) y menú ⋯
  (Historial, Editar, Enviar a mantenimiento, Dar de baja con confirmación propia). Sin botón eliminar.
- [x] 3.3 Mi kit: card del kit con barras actual/ideal y «Reponer N»/«Completo», «Solicitar reposición», card de herramientas
  a mi cargo, nota del descuento desde el kit; admin elige kit y edita ideales.
- [x] 3.4 Movimientos: lista con píldoras de color por tipo, cantidad con signo, referencia; filtros; exportar a Excel.

## Fase 4 · Frontend: `<app-materiales-usados>`

- [x] 4.1 Componente reutilizable (cabecera de la orden, aviso verde de receta, buscador con disponible y «Sin stock» /
  «Marcar como esperando repuesto», tabla con −/+ (paso 1 o 0.05), resumen con mano de obra, total, costo y margen
  (admin), «Confirmar materiales» → toast y solo lectura).
- [x] 4.2 Integrarlo en el detalle/cierre de la orden y en «Finalizar visita» (kit del técnico por defecto).

## Fase 5 · Configuración y conexiones

- [x] 5.1 Configuración de servicio técnico: editor de recetas + «Permitir stock negativo».
- [ ] 5.2 Presupuesto con repuestos (precio y disponible) que se reservan al aprobar.
  PARCIAL: el presupuesto del tablero solo tiene monto y detalle (sin líneas). Hoy los «repuestos del presupuesto» son las
  líneas en borrador de «Materiales usados» (con su precio y disponible); al aprobar desde el tablero se reservan
  (`MaterialsService.ReserveForApprovedQuoteAsync`). Falta: en el modal de presupuesto del tablero (`orders-page`) mostrar
  esas líneas y sumar su total al monto sugerido.
- [x] 5.3 Tablero: etiqueta ámbar «Esperando repuesto».
- [x] 5.4 Inicio (admin): alerta de bajo mínimo.
- [x] 5.5 Venta en mostrador usa el mismo stock (ya usa `StockLedger`, tipo Sale = VentaMostrador).
- [ ] 5.6 Recientes del sidebar: artículos abiertos.
  PENDIENTE: `SidebarData.remember({ route, label })` usa `routerLink` con un string, y los artículos no tienen ruta propia
  (se editan en un diálogo). Hacer una ruta `/app/inventario/repuestos/:id` que abra el editor o una ficha, y llamar
  `remember` al abrirla (patrón en `customer-detail-page.ts`).

## Fase 6 · Móvil, accesibilidad y pruebas

- [x] 6.1 Móvil <768px (encabezado apilado, pestañas deslizables, indicadores 2×2, modales como hoja inferior, −/+ de 44px,
  inputs 16px).
- [x] 6.2 Accesibilidad (tablist, aria-pressed, aria-label de barras y −/+, toasts role=status, foco atrapado + Escape).
- [x] 6.3 E2E Playwright: (1) aprobar presupuesto con SSD reserva; (2) mantenimiento carga receta, ajusta, confirma y baja
  stock; (3) visita descuenta del kit; (4) prestar y recibir herramienta; (5) técnico no ajusta ni ve valor del stock.
  Verificar visual 1920×1000, 1366×768, 390×844.

## Decisiones

- Se EXTIENDE el catálogo existente (`Product`, `StockLevel`, `StockMovement`, `Location`, `StockLedger`): no hay un
  inventario paralelo. Los nombres en código siguen en inglés como el resto del backend; las rutas nuevas van en español
  (`/api/inventario`) como pide el diseño y como ya hace `/api/visitas`. Las rutas antiguas `/api/inventory/*` y
  `/api/tools/*` se conservan para no romper las pantallas de Stock/Compras/Ventas.
- «Bodega» = rol existente `CompanyRole.Inventory` (no se crea un rol nuevo).
- La herramienta sigue siendo una entidad propia (`Tool`), porque es unitaria y con préstamos; el tipo de artículo
  `Tool` queda disponible para herramientas consumibles con stock.

## Notas para continuar

- Verificar: `dotnet build Back/NexoGestion.sln`, `dotnet test --solution Back/NexoGestion.sln` (integración usa
  Testcontainers), `cd Front && npm.cmd run build && npm.cmd run lint`. Migraciones:
  `dotnet ef migrations add <Nombre> -p Back/src/Nexo.Infrastructure -s Back/src/Nexo.Api`.
- El árbol tiene cambios sin commit de otros hilos (visitas, tablero). Los commits de inventario incluyen solo archivos
  de esta tarea (más el snapshot de EF cuando se agrega una migración).

### Fase 1 · hecho (archivos)

- Dominio: `Catalog/Product.cs` (Kind, Unit, AllowsDecimals, ChargedPerUnit, IsActive, Icon, MinStock decimal,
  `ApplyPurchaseCost` = promedio ponderado, `ValidateQuantity`), `Platform/Branch.cs` (LocationType TechnicianKit|Vehicle|
  Workshop, ResponsibleUserId, Vehicle), `Inventory/Stock.cs` (cantidades decimal, Reserved/Available, nuevos MovementType,
  ServiceOrderId/VisitId en movimientos), `Inventory/ServiceMaterials.cs` (StockReservation, ServiceRecipe(+Line), KitTarget,
  KitReplenishmentRequest, OrderMaterial, MaterialsSummary), `Inventory/InventorySettings.cs` (AllowNegativeStock),
  `Tools/Tool.cs` (Retired, préstamos `ToolLoan`, Lend/Return/SendToMaintenance/ReceiveFromMaintenance/Retire,
  NextMaintenanceOn), `Service/ServiceOrderInventory.cs` (ServiceType, WaitingForParts, MaterialsCharged; `Balance` lo suma).
- Aplicación: `Inventory/StockLedger.cs` (decimal, costo promedio en entradas, stock negativo según empresa,
  Reserve/CloseReservation, enlaces a orden/visita). Ajustes int→decimal en Products, Counts, Locations, CustomerOrders,
  Sales, Tools. `Availability.AvailableAsync` ahora descuenta también lo reservado para servicio.
- Infraestructura: `Persistence/InventoryConfigurations.cs` (numeric(18,3) para cantidades, costos 14,4, tablas nuevas),
  migración `20261207005357_InventoryRedesign` (RLS en las 8 tablas nuevas; productos de categoría Repuestos/Refrigerantes
  → SparePart), `Seeding/DevSeeder.Inventory.cs`.
- API: `Common/TrimmedDecimalConverter.cs` (JSON sin ceros de más: 2 y no 2.000).

**Cómo verificar la migración**: `dotnet ef database update -p Back/src/Nexo.Infrastructure -s Back/src/Nexo.Api` y luego
`SELECT kind, count(*) FROM products GROUP BY kind;` (los repuestos quedan SparePart) y
`SELECT pg_typeof(quantity) FROM stock_levels LIMIT 1;` (numeric). Revertir:
`dotnet ef database update ServiceBoard …` (vuelve a int redondeando y pone en 0 los saldos negativos antes del check).
Las pruebas de integración aplican la migración en un PostgreSQL limpio (Testcontainers): 67/68 pasan; la que falla
(`CustomerDirectoryTests.Directory_filters…`, orden de eventos del directorio de clientes) no toca inventario.

### Fase 2 · hecho (archivos)

- `Application/Inventory/InventoryContracts.cs` (DTO en español), `InventoryAccess.cs` (permisos), `InventoryService.cs`
  (resumen, artículos, entradas, traspasos, ajustes, movimientos, ubicaciones, kits, solicitudes, recetas, configuración),
  `ToolService.cs` (herramientas), `MaterialsService.cs` (materiales de orden/visita, buscador, esperar repuesto, reservas).
- `Application/Service/ServiceBoard.cs`: al aprobar el presupuesto reserva; al rechazarlo libera. `BoardItem` trae
  `esperandoRepuesto` y `notaRepuesto`. `Application/Tools/Tools.cs`: el DELETE antiguo ahora responde 409 (no se borra).
- `Api/Modules/InventarioEndpoints.cs` (registrado en `Program.cs` con `app.MapInventario()`).
- Pruebas: `tests/Nexo.Domain.Tests/InventoryRulesTests.cs` (7) y `tests/Nexo.Api.IntegrationTests/InventarioTests.cs` (5:
  reserva+confirmación, receta, última unidad concurrente → un 409, permisos del técnico/kit/herramientas, costo promedio y
  ajustes). Suite completa: 108/109 (la que falla es `CustomerDirectoryTests`, ajena a inventario).

### Rutas extra (no estaban en el prompt)

- `GET /api/inventario/articulos/buscar?q=&ubicacionId=` (buscador del componente de materiales, con disponible en la
  ubicación), `GET /api/inventario/ubicaciones`, `GET /api/inventario/kits/solicitudes`, `PUT /kits/{id}/ideal`,
  `POST /articulos/{id}/desactivar|activar`, `GET/POST/PUT/DELETE /api/inventario/recetas`, `GET/PUT /api/inventario/configuracion`,
  `POST /api/servicio/ordenes/{id}/materiales/esperar-repuesto`, `POST/PUT /api/inventario/herramientas`.

### Permisos por rol (inventario de taller)

| Rol | Ver stock | Costos y valor | Entradas/ajustes/traspasos/precios/recetas/kits | Materiales | Herramientas |
|---|---|---|---|---|---|
| Propietario, Administrador, Gerente | sí | sí | sí | cualquier orden | todo (préstamo, mantenimiento, baja) |
| Supervisor | sí | sí | sí | cualquier orden | todo |
| Inventario («Bodega») | sí | sí | sí | — (no edita Servicio) | todo |
| Técnico | sí | no | no | solo sus órdenes | prestar/devolver a su nombre |
| Personal de campo | sí (por Visitas) | no | no | solo sus visitas | — |
| Ventas / Solo lectura | no | no | no | no | no |

### Fase 3 · hecho (archivos)

- Rutas: `features/inventory/inventory.routes.ts` → `/app/inventario/{repuestos|herramientas|mi-kit|movimientos}` (hijas de
  `workshop/inventory-shell.ts`); catálogo y ubicaciones siguen igual. La pantalla antigua `tools-page.*` ya no tiene ruta
  (se puede borrar cuando se confirme).
- `api/inventory/workshop-api.ts`, `interfaces/inventory/workshop-contracts.ts`.
- `features/inventory/workshop/`: `inventory-shell.ts` (encabezado, pestañas con subrayado y contadores, diálogos),
  `inventory-state.ts`, `inventory-format.ts` (cantidades sin ceros, unidades pluralizadas, tonos, íconos, CSV),
  `parts-tab.*`, `tools-tab.*`, `kit-tab.ts`, `movements-tab.ts`, `entry-dialog.ts`, `article-editor-dialog.ts`,
  `stock-move-dialog.ts`, `workshop.css`.
- `core/navigation.ts`: la sección «Herramientas y equipos» pasa a «Repuestos y herramientas» (`also` marca activa la
  pestaña del módulo en las 4 rutas internas); `layout/company/section-tabs/*` soporta `also`.
- E2E: `e2e/inventario-taller.spec.ts` (4 pruebas, pasan) y se actualizaron `aceptacion`, `tecnico` e `inventario` a las rutas
  y mensajes nuevos. Capturas: correr con `INV_SHOTS=<carpeta>`.

### Decisiones (fase 3)

- Los números usan la configuración regional es-EC del sistema (coma decimal: «1,4 litros», «$9,00»), igual que el resto de
  la app; sin ceros de más.
- «Crear pedido al proveedor» descarga `pedido-sugerido.csv` (agotados + bajo mínimo, cantidad sugerida = 2×mínimo − stock).
  La pantalla de órdenes de compra solo acepta `?nueva=<proveedor>`; precargar líneas queda pendiente (ver Notas).
- «Mi kit» para administradores/bodega se llama «Kits» y permite elegir cualquier kit y editar ideales.
- El personal de campo (FieldStaff) no tiene permiso Inventario/Herramientas, así que no entra a `/app/inventario`; su kit se usa
  igual desde «Finalizar visita». Si debe ver «Mi kit», agregar `Visits` a los módulos del grupo en `navigation.ts` y al
  guard de `app.routes.ts`.
- El presupuesto inicial del bundle ya supera 650 kB (710 kB) por trabajo previo; las pantallas nuevas son lazy.

### Fase 4 · hecho (archivos)

- `features/inventory/workshop/materials-used.{ts,html,css}`: componente `<nx-materiales-usados kind="orden|visita" [id]>`
  (el prefijo del proyecto es `nx-`, por eso no es `app-materiales-usados`). Receta por tipo de servicio (al elegirla se
  guarda y carga la sugerencia), buscador con disponible y «Sin stock», «Marcar como esperando repuesto», −/+ (paso 1 o
  0.05), resumen (cobrado, mano de obra, total; costo y margen solo si `verCostos`), «Guardar borrador» y «Confirmar
  materiales» (toast y solo lectura).
- Integrado en `features/service/order-detail-page.html` (debajo de «Repuestos utilizados») y en el formulario «Finalizar
  visita» de `features/visits/field-visits-page.html` (`embedded`, usa el kit del técnico por defecto).
- E2E `e2e/inventario-materiales.spec.ts`: (1) presupuesto aprobado con SSD reserva, (2) receta de mantenimiento ajustada y
  confirmada baja el stock con movimientos SupplyUse, (3) visita descuenta del kit. Pasan contra Docker.
- Nota: «Repuestos utilizados» (ServiceOrderPart, descuenta al agregar) sigue existiendo en el detalle; cuando se confirme el
  nuevo flujo conviene ocultarlo para no tener dos formas de sacar repuestos.

### Fase 5 · hecho (archivos)

- `workshop/inventory-settings.ts` (recetas + «Permitir stock negativo») como pestaña «Inventario» de
  `/app/configuracion/tecnica` (`features/settings/settings-page.*`; visible con permiso Inventario·Editar).
- Tablero/órdenes: etiqueta ámbar «Esperando repuesto» en tarjetas y tabla (`features/service/orders-page.html`,
  `api/service/service-board-api.ts`).
- Inicio: `workshop/inventory-alert.ts` en `features/home/home-page.*` para quien gestiona inventario.
- Venta en mostrador: ya usaba `StockLedger` (MovementType.Sale = «Vendido»); además ahora no puede vender lo reservado para
  órdenes (`Availability.AvailableAsync`).
- E2E: `tecnico.spec.ts` «ve sus órdenes en el inicio…» y «la entrega exige los requisitos…» fallan por textos de las
  pantallas de Inicio y Servicio rediseñadas en otros hilos («Panel general», «Marcar como entregado»); no tocan inventario.

### Fase 6 · hecho

- Móvil (<768px): encabezado apilado, pestañas y segmentados deslizables, indicadores 2×2, buscador a todo el ancho, tablas con
  desplazamiento horizontal (sin desborde de la página: prueba en `inventario-taller.spec.ts`), modales como hoja inferior
  (`nx-modal` ya lo hace con `max-sm:items-end`), −/+ de 44 px e inputs de 16 px en materiales.
- Accesibilidad: pestañas con `role="tablist"`/`role="tab"`/`aria-selected`, indicadores con `aria-pressed`, barras con
  `aria-label="2 de mínimo 2"`, −/+ con «Menos»/«Más» y el input con su etiqueta, toasts con `role="status"` (ya existía),
  modales con foco atrapado y Escape (`nx-modal`), menús ⋯ que se cierran con Escape o clic fuera.
- E2E: los 5 escenarios pedidos pasan contra Docker (`inventario-materiales.spec.ts` 1-3, `inventario-taller.spec.ts` 4-5).
  Revisión visual con capturas a 1920×1000, 1366×768 y 390×844 (`INV_SHOTS=<carpeta> npx playwright test e2e/inventario-taller.spec.ts`).
- Unitarias de front (vitest): 14/14. Backend: 108/109 (la que falla no es de inventario).

## Lo que falta (en orden)

1. 2.8 Notificaciones genéricas (campana) y job diario de herramientas vencidas / mantenimientos próximos.
2. 5.2 Mostrar en el modal de presupuesto del tablero los repuestos del borrador de materiales y sumar su total.
3. 5.6 Ruta propia del artículo y registro en «Recientes».
4. Precargar una orden de compra en borrador desde «Crear pedido al proveedor» (hoy descarga CSV).
5. Decidir si se oculta «Repuestos utilizados» (flujo antiguo `ServiceOrderPart`) en el detalle de la orden y si se borra
   `features/inventory/tools-page.*` (sin ruta).
6. Selector de artículos de los diálogos de entrada y recetas: hoy carga los primeros 50; cambiar a buscador si crece.
