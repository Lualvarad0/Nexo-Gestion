<div align="center">
  <img src="Front/public/icons/nexo-mark.svg" width="72" alt="Logo de Nexo Gestión" />
  <h1>Nexo Gestión</h1>
  <p>Una plataforma para organizar la operación, el inventario y el servicio de tu empresa.</p>
  <p>
    <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white" />
    <img alt="Angular 22" src="https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white" />
    <img alt="PostgreSQL 18" src="https://img.shields.io/badge/PostgreSQL-18-4169E1?logo=postgresql&logoColor=white" />
    <img alt="PWA" src="https://img.shields.io/badge/PWA-lista-5A0FC8?logo=pwa&logoColor=white" />
  </p>
</div>

Nexo Gestión es una aplicación web multiempresa. Cada empresa trabaja en un espacio separado y administra sus actividades según los permisos de su equipo.

## Contenido

- [Qué incluye](#qué-incluye)
- [Tecnologías](#tecnologías)
- [Estructura del proyecto](#estructura-del-proyecto)
- [Inicio rápido con Docker](#inicio-rápido-con-docker)
- [Desarrollo local](#desarrollo-local)
- [Pruebas](#pruebas)
- [Producción](#producción)
- [Seguridad](#seguridad)
- [Documentación](#documentación)

## Qué incluye

| Área | Funciones |
| --- | --- |
| Plataforma | Administración de empresas, planes, invitaciones y soporte global |
| Operación | Clientes, ventas, compras, pedidos e inventario |
| Servicio técnico | Recepción de equipos, órdenes, presupuestos, entregas y visitas en sitio |
| Equipo | Usuarios, roles, permisos, sucursales y equipos de trabajo |
| Seguimiento | Calendario, notificaciones, auditoría, soporte e informes |

## Tecnologías

| Aplicación | Tecnologías |
| --- | --- |
| Frontend | Angular 22, TypeScript, signals, Tailwind CSS, Lucide, Angular CDK y PWA |
| Backend | .NET 10, ASP.NET Core Minimal APIs, Entity Framework Core e Identity |
| Datos | PostgreSQL 18, migraciones EF Core y Row Level Security |
| Entorno local | Docker Compose, nginx y Mailpit |

Versiones fijadas del proyecto: .NET SDK `10.0.404`, Node.js `26.14.0` y PostgreSQL `18.7`.

## Estructura del proyecto

```text
Back/
  src/
    Nexo.Api/             API HTTP
    Nexo.Application/     Casos de uso y validaciones
    Nexo.Domain/          Entidades y reglas de negocio
    Nexo.Infrastructure/  PostgreSQL, Identity, migraciones y servicios
  tests/                  Pruebas de dominio, aplicación e integración
Front/
  src/                    Aplicación Angular
  e2e/                    Pruebas de extremo a extremo
docs/                     Arquitectura y notas técnicas
Prototipo/                Maquetas HTML de referencia
docker-compose.yml        Servicios para desarrollo y despliegue
```

## Inicio rápido con Docker

### Requisitos

- Docker Desktop con Docker Compose.
- Git para clonar el repositorio.

### 1. Clonar el repositorio

```powershell
git clone https://github.com/Lualvarad0/Nexo-Gestion.git
cd Nexo-Gestion
```

### 2. Preparar la configuración

En PowerShell, desde la raíz del repositorio:

```powershell
Copy-Item .env.example .env
```

Abre `.env` y define, como mínimo, `POSTGRES_PASSWORD`, `NEXO_APP_DB_PASSWORD` y `JWT_SIGNING_KEY`. Usa valores aleatorios distintos; la clave JWT debe tener al menos 32 caracteres.

Para cargar empresas y usuarios de demostración en una instalación local, activa también:

```dotenv
SEED_ENABLED=true
SEED_PASSWORD=una-clave-local-para-los-usuarios-de-demostracion
```

El archivo `.env` está excluido de Git. No publiques sus valores.

### 3. Iniciar la aplicación

```powershell
docker compose up -d --build
```

Cuando los servicios estén listos:

| Servicio | Dirección |
| --- | --- |
| Nexo Gestión | <http://localhost:8080> |
| Bandeja local de correos (Mailpit) | <http://localhost:8025> |
| PostgreSQL desde el equipo | `localhost:5433` |

Mailpit recibe los correos de prueba y no los entrega a destinatarios reales.

Para ver los registros de la API:

```powershell
docker compose logs -f api
```

Para detener los servicios sin borrar la base de datos:

```powershell
docker compose down
```

## Desarrollo local

El entorno local ejecuta PostgreSQL y Mailpit en Docker, y el backend y frontend desde sus herramientas de desarrollo.

### 1. Iniciar PostgreSQL y Mailpit

Completa primero las variables requeridas en `.env` y ejecuta:

```powershell
docker compose up -d db mailpit
```

### 2. Configurar secretos para la API

Los siguientes comandos guardan secretos en el almacén local de .NET, fuera del repositorio:

```powershell
cd Back/src/Nexo.Api
dotnet user-secrets set "ConnectionStrings:Nexo" "Host=localhost;Port=5433;Database=nexo;Username=nexo_owner;Password=<POSTGRES_PASSWORD>"
dotnet user-secrets set "Database:AppRolePassword" "<NEXO_APP_DB_PASSWORD>"
dotnet user-secrets set "Jwt:SigningKey" "<JWT_SIGNING_KEY>"
dotnet user-secrets set "Seed:Password" "<CLAVE_LOCAL_DE_DEMO>"
```

### 3. Ejecutar el backend

Desde la raíz del repositorio:

```powershell
dotnet run --project Back/src/Nexo.Api --launch-profile http
```

La API queda en <http://localhost:5080>. En Development, aplica migraciones, carga datos de demostración y habilita Scalar en <http://localhost:5080/scalar/v1>.

### 4. Ejecutar el frontend

En otra terminal:

```powershell
cd Front
npm ci
npm start
```

Abre <http://localhost:4200>. El proxy de desarrollo conecta la web con la API local.

## Pruebas

Desde la raíz del repositorio, compila y ejecuta las pruebas de .NET:

```powershell
dotnet build Back/NexoGestion.sln
dotnet test --solution Back/NexoGestion.sln
```

Para el frontend:

```powershell
cd Front
npm ci
npm run build
npm run lint
npm test -- --watch=false
```

Las pruebas e2e usan Playwright y necesitan que la aplicación esté en ejecución. Para ejecutarlas:

```powershell
npx playwright install chromium
npm run e2e
```

## Producción

El stack de Docker publica la web en el puerto `8080`; nginx enruta las solicitudes de API al backend. En producción:

1. Configura TLS en el proxy o balanceador y establece `PUBLIC_URL` con el dominio HTTPS real.
2. Configura un proveedor SMTP con `EMAIL_HOST`, `EMAIL_PORT`, `EMAIL_SECURITY`, `EMAIL_USER`, `EMAIL_PASSWORD` y `EMAIL_FROM`.
3. Conserva los volúmenes `db-data` y `api-keys`; contienen la base de datos y las claves persistentes de ASP.NET Data Protection.
4. Mantén `SEED_ENABLED=false`.

### Crear el primer superadministrador

Para una base nueva, define temporalmente `PLATFORM_BOOTSTRAP_ENABLED=true` y proporciona `PLATFORM_BOOTSTRAP_PASSWORD` mediante el gestor de secretos del entorno. La contraseña debe ser única, tener entre 20 y 128 caracteres e incluir mayúsculas, minúsculas, números y símbolos.

El proceso crea `cornestonedevelopment@gmail.com` solo cuando no existe ya un superadministrador. Después del primer ingreso:

1. Activa la verificación en dos pasos en **Mi perfil → Seguridad**.
2. Retira el secreto de la configuración del servidor.
3. Vuelve a establecer `PLATFORM_BOOTSTRAP_ENABLED=false`.

El alta inicial no convierte cuentas existentes en superadministradoras ni cambia sus contraseñas.

## Seguridad

- Los datos se filtran por empresa y PostgreSQL aplica Row Level Security.
- Los permisos se validan en la API; ocultar una opción en la interfaz no concede ni revoca permisos.
- Los refresh tokens se rotan y se almacenan como hash.
- Configura secretos con `.env` en local o con el gestor de secretos de la plataforma en producción. No los guardes en el repositorio.

## Documentación

- [Arquitectura](docs/arquitectura.md)
- [Tablero de servicio técnico](docs/tablero-servicio-tecnico.md)
- [Script de actualización del estado de órdenes](docs/backfill-service-state.sql)
- [Maquetas de referencia](Prototipo/)
