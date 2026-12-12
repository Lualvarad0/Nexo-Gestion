# Despliegue local con perfil público

Esta guía explica cómo exponer Nexo Gestión desde esta PC a internet con un túnel (Tailscale Funnel o Cloudflare Tunnel), usando el perfil público `docker-compose.public.yml`. Es pensado para demostraciones y pilotos pequeños, no reemplaza un servidor de producción.

## Qué hace el perfil público

| Tema | Comportamiento |
| --- | --- |
| Entorno | `ASPNETCORE_ENVIRONMENT=Production`, sin Scalar/OpenAPI, sin páginas de error detalladas (los 500 responden un mensaje genérico). |
| Datos de ejemplo | `Seed__Enabled=false` fijo. Si la base ya tiene cuentas del seed (contraseña común conocida), al arrancar se bloquean, pierden su contraseña y se cierran sus sesiones. |
| Superadministrador | Se crea una sola vez desde variables de entorno (`PLATFORM_BOOTSTRAP_*`). No hay usuarios con contraseña conocida. |
| Puertos | Solo la web en `127.0.0.1:8080`. `db`, `mailpit`, `evolution` y `api` no publican puertos en el host. |
| HTTPS | El túnel termina TLS; nginx conserva `X-Forwarded-Proto` y la API (ForwardedHeaders, dos saltos) aplica redirección a HTTPS y HSTS. |
| Cookies | Política global `Secure`, `HttpOnly` y `SameSite=Strict` (la cookie de sesión `nexo_refresh` ya lo era). |
| Dominio | `AllowedHosts`, CORS y `App__PublicUrl` salen de `PUBLIC_HOST`. |
| Límites | Inicio de sesión: `LOGIN_RATE_LIMIT` por minuto e IP (10). Enlaces públicos de presupuesto, seguimiento y comprobante: `PUBLIC_LINK_RATE_LIMIT` por minuto e IP (30). Al superarlos responde 429. |
| Respaldos | Servicio `backup`: `pg_dump` diario a `BACKUP_DIR` (por defecto `./backups`), un archivo por día, se conservan 7. |

Requisitos: Docker Desktop con Compose 2.24 o superior (`docker compose version`) y Tailscale o `cloudflared` instalado.

## 1. Preparar `.env`

Parte de `.env.example` y completa, además de los secretos de siempre (`POSTGRES_PASSWORD`, `NEXO_APP_DB_PASSWORD`, `JWT_SIGNING_KEY`, `EVOLUTION_*`):

```env
# Dominio del túnel, sin https://
PUBLIC_HOST=mi-pc.mi-tailnet.ts.net

# Solo para el primer arranque
PLATFORM_BOOTSTRAP_ENABLED=true
PLATFORM_BOOTSTRAP_EMAIL=tu-correo@dominio.com
PLATFORM_BOOTSTRAP_NAME=Tu Nombre
PLATFORM_BOOTSTRAP_PASSWORD=<20 a 128 caracteres, con mayúscula, minúscula, número y símbolo>

SEED_ENABLED=false
BACKUP_DIR=./backups
```

Para conocer el dominio antes de levantar Nexo:

- Tailscale: `tailscale status --json` muestra `Self.DNSName` (quita el punto final), por ejemplo `mi-pc.mi-tailnet.ts.net`.
- Cloudflare rápido: el dominio `*.trycloudflare.com` cambia cada vez que inicias `cloudflared`. Inicia el túnel primero (paso 3), copia el dominio en `PUBLIC_HOST` y luego levanta o reinicia la API (`... up -d api`). Con un túnel con nombre y dominio propio el valor es fijo.

Genera la contraseña con un gestor de contraseñas; no la reutilices.

## 2. Levantar el perfil público

```powershell
docker compose -f docker-compose.yml -f docker-compose.public.yml up -d --build
docker compose -f docker-compose.yml -f docker-compose.public.yml logs -f api
```

En el registro de la API debe aparecer `Superadministrador inicial creado`. Después:

1. Pon `PLATFORM_BOOTSTRAP_ENABLED=false` y borra `PLATFORM_BOOTSTRAP_PASSWORD` del `.env`.
2. Aplica el cambio: `docker compose -f docker-compose.yml -f docker-compose.public.yml up -d api`.
3. Ingresa con esa cuenta y activa la verificación en dos pasos desde Mi perfil.

Si ya existía otro superadministrador en la base, el alta se omite (se registra un aviso). Si ves `se deshabilitaron N cuentas de ejemplo`, la base venía de una demostración: esas cuentas ya no pueden ingresar.

Comprobación rápida en esta PC: `curl http://localhost:8080/health` debe responder `Healthy`. Con el perfil público la API redirige las llamadas HTTP a HTTPS, así que usa siempre el enlace del túnel en el navegador.

## 3. Iniciar el túnel

### Opción A: Tailscale Funnel

Requiere haber iniciado sesión (`tailscale up`) y tener habilitados HTTPS y Funnel en la consola de administración del tailnet.

```powershell
tailscale funnel --bg 8080
tailscale funnel status
```

El enlace público es `https://<PUBLIC_HOST>/`.

### Opción B: Cloudflare Tunnel (rápido, sin cuenta)

```powershell
cloudflared tunnel --url http://localhost:8080
```

`cloudflared` muestra el enlace `https://<algo>.trycloudflare.com`. Copia el dominio en `PUBLIC_HOST` y reinicia la API (`docker compose -f docker-compose.yml -f docker-compose.public.yml up -d api`). Deja esa ventana abierta mientras quieras el enlace activo.

## 4. Detener

- Tailscale: `tailscale funnel reset` (quita la configuración de Funnel; `tailscale funnel status` debe quedar vacío).
- Cloudflare: `Ctrl+C` en la ventana de `cloudflared`.
- Nexo completo: `docker compose -f docker-compose.yml -f docker-compose.public.yml down` (los datos quedan en los volúmenes; no uses `-v` salvo que quieras borrarlos).

Cerrar el túnel basta para que Nexo deje de ser accesible desde internet; los contenedores siguen solo en `127.0.0.1`.

## 5. Antes de compartir el enlace

- [ ] `SEED_ENABLED=false` y en el registro de la API no aparecen datos de ejemplo.
- [ ] `PLATFORM_BOOTSTRAP_ENABLED=false` y sin `PLATFORM_BOOTSTRAP_PASSWORD` en `.env` tras el primer arranque.
- [ ] El superadministrador tiene verificación en dos pasos activa.
- [ ] `PUBLIC_HOST` coincide con el dominio del túnel (si no, la API responde 400 por host no permitido).
- [ ] `docker compose -f docker-compose.yml -f docker-compose.public.yml ps` muestra puertos solo en `web` (`127.0.0.1:8080->80`).
- [ ] `https://<PUBLIC_HOST>/scalar` y `/openapi/v1.json` no responden la documentación de la API.
- [ ] Correo: con `EMAIL_HOST` vacío los correos van a Mailpit (sin puerto publicado, nadie los recibe). Configura un proveedor SMTP real si las invitaciones o avisos deben llegar.
- [ ] `JWT_SIGNING_KEY`, `POSTGRES_PASSWORD` y el resto de secretos son únicos y no son los de desarrollo.
- [ ] Existe al menos un respaldo en `BACKUP_DIR` y sabes restaurarlo (abajo).
- [ ] Windows no se suspende mientras el enlace esté en uso, y el antivirus/firewall no bloquea Docker.

## Respaldos

El servicio `backup` espera a la base y, cada día a partir de `BACKUP_HOUR` (2:00 en `BACKUP_TZ`), crea `nexo-AAAA-MM-DD.dump`. Si la PC estaba apagada a esa hora, el respaldo se hace al encenderla. Se conservan los 7 más recientes.

Respaldo inmediato:

```powershell
docker compose -f docker-compose.yml -f docker-compose.public.yml exec backup sh /usr/local/bin/pg-backup.sh ahora
```

Restaurar (sobrescribe los datos actuales de la base `nexo`; detén la API antes):

```powershell
docker compose -f docker-compose.yml -f docker-compose.public.yml stop api
docker compose -f docker-compose.yml -f docker-compose.public.yml exec backup pg_restore --clean --if-exists --no-owner -d nexo /backups/nexo-AAAA-MM-DD.dump
docker compose -f docker-compose.yml -f docker-compose.public.yml start api
```

Copia de vez en cuando la carpeta de respaldos a otro disco o a la nube: si falla el disco de esta PC, los respaldos locales se pierden con él.
