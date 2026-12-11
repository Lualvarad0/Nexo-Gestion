# Inicio del propietario · Pendientes

## Checklist

- [x] T1 · Sidebar por grupos, permisos, selector y contadores.
- [x] T2 · Ayuda, cuenta, Mi día y altura compacta.
- [x] T3 · Inicio según el rol.
- [x] T4 · Encabezado, periodo y sucursal.
- [x] T5 · Indicadores y API de resumen.
- [x] T6 · Ingresos, meta mensual y taller.
- [x] T7 · Necesita tu decisión.
- [x] T8 · Equipo y caja.
- [ ] T9 · Responsive, API real y regresión del técnico.

## Línea base · 1366×768

Playwright abrió la maqueta local y la aplicación publicada en localhost:8080 con el propietario de TecnoSur. Capturas en `Front/.angular/propietario/maqueta-antes.png` y `Front/.angular/propietario/app-antes.png`.

- La app agrupaba los enlaces en General y Operación. La maqueta pone Inicio primero y usa Clientes y ventas, Taller, Inventario y Negocio. El selector mostraba el rol y la maqueta muestra ciudad y sucursales.
- La app mostraba Mi día y tres enlaces de soporte. La maqueta concentra el soporte en un menú ascendente y deja visible el rol en la cuenta.
- La portada actual mostraba Agendar visita, Registrar equipo y datos personales de taller. La maqueta muestra filtros de periodo y sucursal, cinco indicadores, ingresos diarios apilados, taller, decisiones, equipo y caja.
- El CSS de la maqueta usa tarjetas con radio de 12 px, títulos de 15 y 22 px, y compacta el menú por debajo de 760 px. Su JavaScript representa días futuros en gris, alterna el periodo y cierra el menú de ayuda con Esc o clic fuera.

## Verificación de T1 y T2

- Docker Compose publicó API y web en localhost:8080. Pasó el lint de Angular. La compilación conservó las advertencias de presupuesto del paquete inicial y de platform.css.
- Playwright verificó los once enlaces completos y sin superposición a 1366×640, el menú ascendente, navegación con flechas, cierre con Esc y devolución del foco. Contraído, el menú abrió a la derecha. La captura está en `Front/.angular/propietario/sidebar-1366x640.png`.
- TecnoSur mostró Guayaquil, tres sucursales activas y 42 órdenes abiertas con sus datos reales. La diferencia de cantidad de sucursales respecto a la maqueta viene de los datos de TecnoSur.
- El propietario y el administrador no mostraron Mi día. El técnico conservó Mi día y Mis órdenes de trabajo.

## Verificación de T3

- Angular en Windows pasó de **840,72 kB** a **841,03 kB** de paquete inicial (+0,31 kB), y de 138,77 kB a 138,83 kB de transferencia estimada. En Docker pasó de 843,12 kB a 843,43 kB. Permanece la advertencia del presupuesto inicial.
- La ruta selecciona el panel por rol antes de cargarlo. Los dos paneles comparten tarjeta y saludo. Los chunks de ruta del service worker pasan a descargarse bajo demanda para evitar la precarga del panel del propietario.
- Playwright contra localhost:8080 confirmó que propietario y administrador ven el panel, que el técnico conserva Mi día y su inicio, y que el navegador del técnico no pidió el chunk del propietario. Capturas en `Front/.angular/propietario/t3-propietario-1366x768.png` y `Front/.angular/propietario/t3-tecnico-1366x768.png`.
- La sesión real de Carla cambió de TecnoSur (Gerente general) a Climatec Andina (Supervisor) conservando la página y la URL. Los datos existentes no tienen una membresía activa multicompañía que cruce entre el panel de propietario y el panel anterior. Ambos destinos se verificaron con sesiones reales separadas.
- Compilaron Front y Back y pasó lint. EF desde localhost:5433 confirmó las 30 migraciones aplicadas hasta `20261210070000_GrantServerErrorAccess` y el modelo coincide con la última migración.

## Verificación de T4

- El inicio del propietario muestra el saludo en la zona horaria de su empresa, la antigüedad del resumen y los filtros Hoy, Semana y Mes (predeterminado), con un selector de sucursal. El filtro de fecha aplica al movimiento del periodo y el recuento de órdenes abiertas representa el estado actual de la sucursal.
- Playwright verificó el estado inicial, el cambio de periodo y sucursal con solicitudes reales, y la persistencia al recargar la URL. La API respondió 400 para una sucursal fuera de la lista activa y 403 para una sesión técnica. Se verificó el botón Nuevo en el header y la ausencia de accesos duplicados en la portada.
- Compilaron API y web con Docker Compose, compiló Back en Windows y pasó lint. Capturas T4 en `Front/.angular/propietario/t4-propietario-1366x768.png` y `Front/.angular/propietario/t4-maqueta-1366x768.png`.

## Verificación de T5

- El resumen protegido por `PropietarioOAdministrador` calcula ingresos, saldo, órdenes, margen y clientes nuevos. Compilaron API y web, pasó lint y Playwright comprobó las cinco tarjetas, la lista de saldos, los filtros persistentes y el rechazo de un técnico. Captura en `Front/.angular/propietario/t5-propietario-1366x768.png`.
- Ingresos reconoce ventas facturadas y el valor de servicios entregados, excluyendo garantías. El saldo representa cuentas pendientes de la sucursal al momento de la consulta. El margen usa el costo promedio ponderado vigente del producto disponible en el catálogo. Los clientes son de empresa y se atribuyen a una sucursal por actividad registrada cuando se filtra por sede.
- Ingresos y margen enlazan a Reportes, cuyo módulo sigue siendo la página existente de próxima disponibilidad. No se agrega un módulo de reportes en este cambio.
- Antes de T5, EF comprobó desde localhost:5433 las 30 migraciones aplicadas y el modelo al día. El paquete inicial de Docker con T5 mide 850,72 kB. El análisis del presupuesto se hará después de T9.

## Verificación de T6

- Los ingresos muestran ventas y servicio por día en la zona horaria de la empresa. El selector permite ver el mes, la semana o el día. Taller ahora muestra los cinco estados abiertos y separa las órdenes esperando repuesto mediante la marca de inventario existente.
- El enlace de cada estado aplica el filtro de taller y conserva la sucursal. El aviso de atraso usa la fecha prometida de recepción. La meta se guarda en la empresa; la cifra de avance con sucursal seleccionada representa la contribución de esa sucursal a la meta de empresa.
- EF creó y aplicó desde Windows por localhost:5433 la migración `20261211130129_CompanyMonthlyGoal`. Se comprobó la columna nullable `companies.meta_mensual` y el modelo quedó sin pendientes. Compilaron Front y Back y pasó lint.
- Playwright verificó los datos de ingresos, los seis filtros y el filtro de atrasadas, el guardado y la lectura de la meta, y restauró el valor original. Se publicó con Docker Compose. Capturas de 1366×768 en `Front/.angular/propietario/t6-propietario-1366x768.png` y `Front/.angular/propietario/t6-maqueta-1366x768.png`.
- Angular en Windows mide 848,38 kB iniciales después de T6. Las advertencias de presupuesto permanecen para el análisis posterior a T9.

## Ajustes de revisión de T5–T6

- Playwright contra localhost:8080 confirmó los 11 enlaces completos sin scroll a 1366×768 y 1366×640. A menor altura, aparece un degradado mientras quedan enlaces por debajo y se retira al llegar al final.
- Se usa una llave para Servicio técnico. Los importes principales se muestran redondeados y la antigüedad empieza en «actualizado hace un momento». El minigráfico se oculta cuando hay menos de dos intervalos con movimiento. Playwright comprobó el tooltip sobre la parte vacía de una columna sin datos y de otra con una barra pequeña.
- Compiló la web en Docker y pasó lint. Capturas en `Front/.angular/propietario/revision-768.png` y `Front/.angular/propietario/revision-640.png`.

## Verificación de T7

- Solo el propietario puede consultar `GET /api/inicio/propietario/decisiones`. Se implementaron las cuatro reglas con datos reales. La aprobación de descuentos queda fuera de alcance.
- Para reposición, se guarda un borrador por el flujo de Compras. Si proveedor y bodega son inequívocos, se guarda al pulsar Pedir. Si falta algún dato, se abre el formulario con producto y cantidad precargados para que el propietario elija. Ampliar prepara una consulta de soporte con el cupo de usuarios configurado por empresa.
- Compilaron Front y Back y pasó lint. Playwright comprobó el caso de stock de TecnoSur, guardó y canceló el borrador de prueba, y verificó 403 con el administrador. Los datos de TecnoSur de esta prueba no ejercitaron las otras tres acciones. Captura en `Front/.angular/propietario/t7-propietario-1366x768.png`.


## Verificación de T8

- Equipo agrega entregas, ventas, visitas y órdenes por miembro activo, con capacidad inicial de 12. Las visitas sin sucursal propia se atribuyen por membresía del colaborador cuando se filtra por sucursal.
- Caja de hoy usa cobros registrados en Ventas de las sucursales con caja abierta. El flujo de Arqueo registra apertura, gastos, efectivo esperado y efectivo contado al cerrar. Los registros de servicio sin un cobro de ventas asociado quedan fuera de ese total.
- Compilaron Front y Back, pasó lint y EF aplicó desde localhost:5433 la migración `20261211172933_OwnerCashRegister`. El modelo quedó sin cambios pendientes. Playwright verificó equipo, filtro de sucursal y el recorrido de apertura con $100,25, gasto de $7,19 y cierre con $93,06.
- Capturas en `Front/.angular/propietario/t8-equipo-1366x768.png` y `Front/.angular/propietario/t8-caja-1366x768.png`.

## Estado para retomar

- T9 · Faltan el responsive y la comparación con la maqueta a las cuatro resoluciones. Agregar un usuario al seed exclusivo de Development, Propietario en una empresa y Técnico en otra. Verificar con Playwright, en una sola sesión, el cambio de panel al alternar entre ambas empresas y volver, sin recargar. El Compose base declara Production. Para esa prueba, habilitar Development mediante un override local, sin modificar el entorno base. Tras cerrar T9, agregar el checklist T10 con el análisis de los 10 módulos más pesados y el objetivo de bajar de 840 kB y resolver las advertencias, con medición antes y después.
