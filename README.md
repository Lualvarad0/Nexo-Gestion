# Nexo Gestión

Plataforma web multiempresa para administrar inventario, ventas, clientes, compras, pedidos, servicio técnico,
herramientas, visitas, reuniones y reportes. Cada empresa trabaja en un espacio aislado.

Esta es la **Fase 0**: la base técnica completa, el área del **superadministrador**, el área del **técnico**
(servicio técnico y herramientas) y el módulo de ejemplo **Catálogo de productos**.

## Tecnología y versiones

| Parte | Versión |
| --- | --- |
| .NET SDK / runtime | 10.0.404 / 10.0.15 (LTS) |
| EF Core + Npgsql | 10.0.15 + 10.0.4 |
| PostgreSQL | 18.7 |
| Angular / CDK | 22.3.2 / 22.3.0 |
| Node.js | 26.14.0 (`.nvmrc`) |
| Tailwind CSS | 4.3.5 |

Todas las versiones están fijadas: NuGet con Central Package Management (`Directory.Packages.props`) y npm con
versiones exactas. La compilación falla si un paquete tiene una vulnerabilidad conocida (`NuGetAudit` +
`TreatWarningsAsErrors`); `npm audit` reporta 0 vulnerabilidades. No se usan paquetes con licencia comercial
(MediatR, AutoMapper, MassTransit): los casos de uso son clases `IHandler` propias y el mapeo es manual.

## Estructura

```
Back/                 Solución .NET (NexoGestion.sln)
  src/Nexo.Domain           Entidades y reglas (sin dependencias)
  src/Nexo.Application      Casos de uso por módulo: Platform, Identity, Catalog, Service, Tools
  src/Nexo.Infrastructure   EF Core, RLS, Identity, tokens, Hangfire, datos de ejemplo
  src/Nexo.Api              Minimal API /api/v1
  tests/                    xUnit: dominio, aplicación e integración (Testcontainers + PostgreSQL 18)
Front/                Angular 22 (standalone, signals, zoneless, OnPush, Tailwind 4, Lucide, CDK, PWA)
docs/                 Decisiones de arquitectura
docker-compose.yml    PostgreSQL + API + web
```

## Desarrollo local

Requisitos: .NET SDK 10.0.404, Node 26.14.0 y Docker.

1. Copia `.env.example` como `.env` y completa los valores (contraseñas largas y aleatorias).
2. Levanta la base de datos (queda en el puerto 5433 de tu equipo):

   ```powershell
   docker compose up -d db
   ```

3. Configura los secretos de la API con user-secrets (nunca en el repositorio):

   ```powershell
   cd Back/src/Nexo.Api
   dotnet user-secrets set "ConnectionStrings:Nexo" "Host=localhost;Port=5433;Database=nexo;Username=nexo_owner;Password=<POSTGRES_PASSWORD>"
   dotnet user-secrets set "Database:AppRolePassword" "<NEXO_APP_DB_PASSWORD>"
   dotnet user-secrets set "Jwt:SigningKey" "<clave de 32+ caracteres>"
   dotnet user-secrets set "Seed:Password" "<contraseña de los usuarios de ejemplo>"
   ```

4. API en http://localhost:5080 (aplica migraciones y carga los datos de ejemplo en Development):

   ```powershell
   dotnet run --project Back/src/Nexo.Api --launch-profile http
   ```

5. Web en http://localhost:4200 (el proxy envía `/api` a la API):

   ```powershell
   cd Front; npm ci; npm start
   ```

La documentación de la API (Scalar) está en http://localhost:5080/scalar/v1 solo en Development.

### Usuarios de ejemplo

Todos usan la contraseña definida en `Seed:Password`.

| Usuario | Rol |
| --- | --- |
| andres@nexogestion.app | Superadministrador |
| carla.mendoza@tecnosur.ec | Gerente general en TecnoSur y Supervisora en Climatec Andina |
| mvelez@tecnosur.ec | Técnico en TecnoSur |
| hmendoza@tecnosur.ec | Propietario de TecnoSur |
| jparedes@climatec.ec | Propietario de Climatec Andina |

El resto del equipo del prototipo también está cargado (ventas, inventario, personal de campo, consulta).

## Comprobaciones

```powershell
dotnet build Back/NexoGestion.sln
dotnet test --solution Back/NexoGestion.sln
cd Front; npm run build; npm test -- --watch=false; npm run lint
```

Pruebas de punta a punta con Playwright contra la versión publicada (por defecto el stack de Docker en
http://localhost:8080; cambia la dirección con `E2E_BASE_URL`). Toman la contraseña de `SEED_PASSWORD` en `.env`.
Para correrlas sube el límite de intentos de inicio de sesión con `LOGIN_RATE_LIMIT=300` en tu `.env` local:

```powershell
cd Front; npx playwright install chromium; npm run e2e
```

Las pruebas de integración levantan PostgreSQL 18 en un contenedor, aplican las migraciones (incluida RLS) y prueban,
entre otros, que la empresa A no puede leer ni escribir datos de la empresa B aun sin los filtros de EF.

## Producción

`docker compose up -d --build` publica la web en http://localhost:8080; nginx sirve Angular y envía `/api` a la API en
el mismo dominio. Define `PUBLIC_URL` con la dirección real (se usa en los enlaces de los correos) y monta un volumen
persistente para las claves de DataProtection (`/keys`).

## Correos

Los correos (invitaciones, suspensiones, accesos de soporte) usan una plantilla HTML con la marca y una versión de texto
plano. En Docker se envían a **Mailpit**, una bandeja de prueba que no entrega a nadie: ábrela en http://localhost:8025.

Para enviarlos de verdad, define en `.env` los datos SMTP del proveedor que elijas (por ejemplo Amazon SES, Resend,
Brevo o el correo de Microsoft 365/Google Workspace): `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_SECURITY` (`StartTls` para el
puerto 587 o `SslOnConnect` para 465), `EMAIL_USER`, `EMAIL_PASSWORD` y `EMAIL_FROM`. Fuera de Docker, configura la
sección `Email` con user-secrets. Si el envío falla, la operación no se pierde: se registra el error y la invitación se
puede reenviar.

## Seguridad en breve

- **Aislamiento por empresa**: filtro global de EF por `company_id` y, debajo, Row Level Security de PostgreSQL
  forzada. La API opera con el rol `nexo_app` (sin privilegios ni BYPASSRLS), que no puede leer cuentas ni sesiones.
- **Sesiones**: access token de 15 minutos y refresh token opaco que rota en cada uso y se guarda solo como hash.
  Reutilizar un refresh token ya rotado cierra la sesión. La web lo recibe en una cookie HttpOnly; la app móvil
  (`X-Client-Type: mobile`) en el cuerpo. Cerrar sesión o suspender una empresa revoca los tokens al instante.
- **Permisos**: módulo × acción (Ver, Crear, Editar, Aprobar, Eliminar, Exportar) según la matriz del prototipo.
  El menú solo muestra módulos con «Ver» y la API valida cada llamada.
- **Superadministrador**: gestiona cuentas y espacios, sin acceso a datos operativos. El acceso de soporte exige motivo,
  dura 30 min, 1 h o 2 h, es de solo lectura, se notifica al propietario y queda en la auditoría.
- Bloqueo de cuenta tras 5 intentos, 2FA TOTP preparado, límite de intentos en el login, CORS restringido y cabeceras
  de seguridad.


## Primer superadministrador en producción

Despliega con una base nueva, HTTPS y `SEED_ENABLED=false`. Activa `PLATFORM_BOOTSTRAP_ENABLED=true` y entrega `PLATFORM_BOOTSTRAP_PASSWORD` mediante el gestor de secretos del despliegue. Genera una contraseña única de al menos 20 caracteres con mayúsculas, minúsculas, números y símbolos. El arranque crea el superadministrador `cornestonedevelopment@gmail.com` si todavía no hay uno. El alta inicial no cambia contraseñas ni convierte cuentas existentes en administradores.

Ingresa a Nexo, activa la verificación en dos pasos en **Mi perfil → Seguridad** y retira `PLATFORM_BOOTSTRAP_PASSWORD` del servicio. Vuelve a desplegar con `PLATFORM_BOOTSTRAP_ENABLED=false`. Si restauras una base que ya tiene superadministradores, conserva sus accesos y resuelve el cambio de titularidad antes de usarla en producción.