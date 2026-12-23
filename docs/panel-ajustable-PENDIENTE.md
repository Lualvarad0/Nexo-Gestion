# Panel de plataforma ajustable y selector de fecha · QA 8081

- [x] P1 Endpoint del panel con datos reales
- [x] P2 Bloques y gráficos
- [x] P3 Personalizar
- [x] P4 Guardar la disposición por usuario
- [x] P5 Rejilla y disposición por defecto
- [x] P6 Adaptación de 1600 a 390 px
- [x] P7 Selector de rango del panel
- [x] P8 Selector de fecha en todo el sistema
- [x] P9 Pruebas y capturas

Maquetas: `docs/maquetas/maqueta-plataforma.html` y `docs/maquetas/maqueta-selector-fecha.html`. El modo soporte no va aquí.

## P1 · Endpoint

`GET /api/plataforma/panel?rango=hoy|7d|30d|12m`, solo superadministrador. También acepta `rango=personalizado&desde=aaaa-mm-dd&hasta=aaaa-mm-dd`, entre 2020 y hoy.

- Ningún número cuenta los espacios de prueba.
- **Ingreso**: tarifa del plan × empresas activas. Nexo todavía no registra cobros, así que es un estimado. Las tarifas están en `Platform:PlanPrices` (Básico 19, Profesional 39, Empresarial 89, tomadas de la maqueta). Si falta alguna, el panel no muestra ingresos.
- **Meses anteriores**: el estado y el plan de cada empresa se reconstruyen con la auditoría (alta, activación, suspensiones, cambios de plan), siempre con la tarifa actual.
- **Minigráficos**: diez periodos iguales al elegido; el último es el que se ve. En rangos de más de tres meses son los diez últimos meses.
- **Comparación**: contra el mismo tiempo transcurrido del periodo anterior («hoy a las 10» contra «ayer hasta las 10»).
- **Usuario activo**: inició o renovó sesión, entró a una empresa o cambió algún dato dentro del periodo. El acceso de soporte no cuenta.
- **Cuándo se usa**: acciones de personas por día y hora de Ecuador. Los rangos de menos de 30 días miran los últimos 30.
- **Activación**: todas las empresas sin archivar. Cada paso exige los anteriores.
- **Estado del sistema**: resume la última muestra guardada por «Estado del sistema» (cada cinco minutos), sin volver a consultar los servicios.

## P4 · Guardar por usuario

- Se reutiliza la tabla `user_dashboard_layouts` (`UserDashboardLayout`: usuario, panel, JSON), que Auditoría ya había creado con la migración `20261223203031_UserDashboardLayouts`. **Esta rama no agrega migraciones.**
- `GET/PUT/DELETE /api/perfil/tableros/plataforma` guarda orden, ocultos y anchos, y rechaza bloques o anchos que no existen. «auditoria» usa los mismos endpoints con su propia fila.
- Sin nada guardado, o si la lectura falla, el panel usa la disposición por defecto. Si falla al guardar, avisa y no pierde lo que se ve.

## P3 · Personalizar

- `shared/board` (`nx-board`) reúne arrastrar (CDK DragDrop), anchos S/M/L/XL según el bloque, ocultar, bandeja para volver a añadir, «Restaurar» y «Listo». También se puede ordenar con el teclado, con las flechas de cada bloque.
- El tablero de Auditoría usa ahora este mismo componente en lugar de su copia; su comportamiento y lo que cada usuario tenía guardado no cambian.

## P2 · Bloques y gráficos

SVG propio, sin librerías nuevas: minigráfico, línea de ingresos con cruz y tooltip, barras con tooltip, mapa de calor con tooltip y embudo con % frente al paso anterior. Todos se leen también con teclado o lector de pantalla. Series: azul `#257de0`, naranja `#f47230`, aqua `#00b894`; el texto siempre va en los colores de texto.

## P5 · Rejilla

12 columnas y altura igual por fila. Por defecto: Indicadores (12) · Requiere tu atención (8) + Estado del sistema (4) · Ingresos (8) + Por plan (4) · Más activas (6) + Cuándo se usa (6) · Activación (4) + Soporte (4) + Actividad reciente (4). La página nueva es `features/platform/panel/panel-page.*` y reemplaza a la anterior. Se actualiza sola cada minuto mientras la pestaña está a la vista y no se está personalizando.

## P6 · Adaptación

- Más de 1280 px: 12 columnas con los anchos elegidos. De 900 a 1280 px: dos columnas; S y M ocupan una, L y XL la fila entera, con `row dense`. Si queda un bloque solo al final, ocupa la fila para no dejar hueco.
- Menos de 900 px: una columna; al personalizar solo se ordena y se oculta.
- Los indicadores se reparten 5, 3+2 o 2+2+1 según el ancho de su tarjeta, siempre llenando la fila (con `auto-fit` quedaba una casilla vacía a 390 px).
- Los gráficos miden su contenedor con `ResizeObserver`.

## P7 · Selector de rango

Hoy, 7 días, 30 días, 12 meses y «Personalizado», que abre el selector de rango de P8 (2020 → hoy). El periodo queda en la dirección (`?rango=30d`, o `?rango=personalizado&desde=…&hasta=…`): se puede recargar, compartir o volver atrás.

## P8 · Selector de fecha

Componentes en `Front/src/app/shared/date`: `nx-date-field` (una fecha), `nx-date-range` (periodo) y `DatePopover`. Los límites están en `date-rules.ts` y, con los mismos valores, en `Back/src/Nexo.Application/Common/DateRules.cs`. La API responde `date.limit`. «Hoy» es siempre el día de Ecuador y el valor viaja como aaaa-mm-dd, sin hora.

Una fecha que ya estaba guardada no se rechaza aunque hoy quede fuera del límite: se puede editar un registro viejo sin tener que cambiarla.

| Pantalla | Campo | Límite |
|---|---|---|
| Mi perfil | Nacimiento | hace 100 años → hoy, abre en años |
| Ficha del cliente | Nacimiento | hace 100 años → hoy, abre en años |
| Seguimientos de clientes | Fecha del seguimiento | hoy → +3 meses |
| Recepción de equipos | Entrega estimada | hoy → +6 meses |
| Recepción de equipos | Campos propios de tipo fecha | si la etiqueta dice «compra» o «factura», 2000 → hoy; los demás, 2000 → +5 años * |
| Detalle de la orden | Fecha prometida (dos lugares) | hoy → +6 meses |
| Orden en sitio | Otra fecha | hoy → +3 meses |
| Calendario | Mover visita | hoy → +3 meses |
| Calendario | Nuevo evento | hoy → +1 año * |
| Visitas | Nueva visita y reprogramar | hoy → +3 meses |
| Visitas de campo | Reprogramar | hoy → +3 meses |
| Mis visitas | Seguimiento | hoy → +3 meses |
| Inventario · Entradas | Factura de compra | 2000 → hoy |
| Inventario · Movimientos | Periodo | 2020 → hoy |
| Inventario · Herramientas del taller | Devolución | hoy → +6 meses * |
| Inventario · Herramientas del taller | Próximo mantenimiento (dos lugares) | hoy → +5 años * |
| Herramientas | Asignada desde | 2000 → hoy * |
| Herramientas | Devolución | hoy → +6 meses * |
| Tomas físicas | Fecha programada | hoy → +3 meses * |
| Pedidos de clientes | Requerida y programada | hoy → +6 meses * |
| Órdenes de compra | Entrega esperada | hoy → +6 meses * |
| Nueva venta | Fecha de retiro | hoy → +6 meses * |
| Retiros pendientes | Retirará el | hoy → +6 meses * |
| Auditoría | Periodo | 2020 → hoy |
| Panel de plataforma | Personalizado | 2020 → hoy |

\* El pedido no daba un límite para ese campo; este lo elegí yo por parecido.

**Límites escritos pero sin campo donde usarlos.** Los pagos y la caja no piden fecha (se registran con la de hoy) y no hay pantalla de gastos. La garantía se guarda en días y el presupuesto no pide fecha de validez. Las reglas `caja` y `plazo` quedan listas para cuando existan.

## P9 · Pruebas

- **API**: `DateRulesTests` (límites por tipo, fecha ya guardada, medianoche en Ecuador), `DateLimitTests` (la API rechaza lo mismo que el selector), `PlatformPanelTests` (datos del panel) y `DashboardLayoutTests` (guardar y restaurar). Las pruebas con fechas fijas de diciembre pasaron a fechas relativas.
- **Web, unitarias**: `shared/date/date.spec.ts` (fecha inexistente, futura en «pasada», pasada en «futura», zona horaria, feriados, barras automáticas).
- **Navegador**: `e2e/panel-plataforma.spec.ts` (disposición, ordenar, arrastrar, anchos, ocultar, añadir, restaurar, periodos y medición de 1600 a 390 px) y `e2e/selector-fecha.spec.ts`.
- **Fallas que ya existían**: tres de `InventarioTests` y una de `InventoryTests` fallan igual en `auditoria-tablero`.
