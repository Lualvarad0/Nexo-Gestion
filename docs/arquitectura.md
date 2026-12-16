# Arquitectura · Fase 0

## Capas

- **Domain**: entidades con sus reglas (`Company`, `CompanyMembership`, `Invitation`, `UserSession`,
  `SupportAccessGrant`, `Product`, `ServiceOrder`, `Tool`, `AuditLog`) y la matriz de permisos `RolePermissions`.
  Las operaciones devuelven `Result` con errores en español; no lanzan excepciones por reglas de negocio.
- **Application**: un caso de uso = una clase `IHandler<TRequest, TResponse>`. Todos pasan por un decorador que valida
  con FluentValidation. Los módulos de plataforma usan `ISystemDbContext`; los de empresa, `IAppDbContext`.
- **Infrastructure**: `NexoDbContext` (EF Core 10, snake_case), interceptores, Identity, tokens, Hangfire y datos de
  ejemplo.
- **Api**: Minimal API agrupada por módulo bajo `/api/v1`. Los resultados se convierten en respuestas o ProblemDetails
  en español.

## Aislamiento multiempresa

1. **EF Core**: filtros globales con nombre (`Tenant`, `SoftDelete`). `Tenant` compara `company_id` con la empresa del
   claim `company_id` del access token.
2. **PostgreSQL**: RLS habilitada y forzada en todas las tablas de empresa. Cada conexión del rol `nexo_app` ejecuta
   `set_config('app.company_id', …)` al abrirse (`TenantConnectionInterceptor`). Sin empresa, no se ve ninguna fila.
3. Al guardar, el interceptor de auditoría asigna la empresa a lo nuevo e impide modificar filas de otra empresa.

El contexto de sistema usa la conexión propietaria (sin filtro de empresa ni RLS) y se reserva para la plataforma, la
autenticación, Hangfire y los datos de ejemplo.

## Sesiones y tokens

- Access token JWT de 15 minutos con `sub`, `sid`, `company_id`, `role` (o `support_grant`). En cada petición se valida
  que la sesión `sid` siga activa, que la membresía y la empresa estén activas o que el acceso de soporte siga vigente.
- Refresh token opaco de 32 bytes, guardado como SHA-256, que rota en cada uso. Un token ya rotado que reaparece después
  de 30 segundos revoca la sesión (dentro de ese margen se tolera el reintento de varias pestañas).
- `POST /api/v1/auth/switch-company` cambia la empresa de la sesión y devuelve un access token nuevo; el anterior deja de
  servir.

## Catálogo dentro de Inventario

En el prototipo el catálogo de productos es la sección «Catálogo de productos» del módulo **Inventario**, y las
herramientas son «Herramientas y equipos» dentro del mismo menú con su propio permiso. Por eso el criterio «el técnico
no ve Catálogo» se cumple así: el técnico ve el menú Inventario solo con Herramientas (lectura), no ve la sección del
catálogo y la API responde 403 en `/api/v1/catalog/products`.

## Pendiente para próximas fases

- Envío real de correos (hoy el correo se escribe en el log).
- Almacenamiento de archivos en Google Drive (hoy se registra el nombre del archivo).
- Stock por ubicación y salida de inventario al usar repuestos en servicio técnico.
- Pantallas de Calendario, Compras, Ventas, Clientes, Visitas, Reportes, Equipo y Configuración (la navegación, los
  permisos y el aislamiento ya están listos).
- Invitaciones de colaboradores desde «Equipo y permisos» (el dominio ya las soporta).

## Norma de diseño para tablas y listas

En ventanas de **768 px o menos** cada fila es una tarjeta. Ninguna tabla, matriz, tabla anidada ni diálogo de líneas puede requerir desplazamiento horizontal. A partir de 769 px se mantiene la tabla de escritorio. Ocultar el desborde no resuelve el problema.

- Importar `ResponsiveTable` de `shared/responsive`, usar `nxResponsiveTable="Nombre de la lista"` y declarar `data-rt` en cada encabezado. Sin encabezados, declararlo en las celdas. En columnas dinámicas usar `[attr.data-rt]`.
- Combinar `titulo` con avatar o `data-rt-icon`, `estado` a la derecha y `secundario` debajo. Mostrar hasta tres columnas `dato` con ícono y valor. Reservar `oculta` para información accesible en el detalle. En comparativas, totales arriba y desglose con «Ver detalle».
- Usar `importe` para subtotales y `bloque` para edición. En presupuestos incluir tipo, descripción, cantidad × precio y subtotal. Mantener los totales fuera de la tabla.
- El título enlaza al detalle. Si la fila ya lo abre, usar `data-rt-open`. En `accion` identificar la principal con `data-rt-primary`. Las demás se abren en el panel inferior del CDK. Preservar foco, nombres accesibles, objetivos de 44 px y selección mediante `seleccion`.
- Usar `nxMobileFilters`, `nxListSearch` y, cuando corresponda, `nxFiltersExtra` para la búsqueda fija y el panel de filtros y orden. Sustituir páginas por `nx-load-more` y acumular resultados con `accumulatePages`. Reiniciar la lista al cambiar los filtros.
- Verificar con Playwright en QA a 390×844 y 768×1024 el ancho del documento y de cada contenedor, también después de abrir detalles. A 1366×768 comprobar que se restauran encabezados, columnas y acciones. Ver `Front/e2e/tablas-movil.spec.ts` y [el inventario](tablas-movil-PENDIENTE.md).
