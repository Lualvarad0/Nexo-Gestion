# Despliegue local con perfil público

Esta guía explica cómo exponer Nexo Gestión desde esta PC a internet con un túnel (Tailscale Funnel o Cloudflare Tunnel), usando el perfil público `docker-compose.public.yml`. Es pensado para demostraciones y pilotos pequeños, no reemplaza un servidor de producción.

## Elegir el entorno

| Uso | URL local | Proyecto Compose | Acceso |
| --- | --- | --- | --- |
| Público · Production | http://localhost:8080 | `nexo-gestion` | Solo cuentas reales. Es el único puerto al que debe apuntar el túnel para mostrar Nexo. |
| Desarrollo/QA · Development | http://localhost:8081 | `nexo-msg-qa` | DevSeeder, cuentas de demostración y pruebas de Playwright. Sin túnel. |

Ejecuta los comandos con PowerShell 7 desde la raíz del repositorio. Conserva los nombres de proyecto para usar volúmenes independientes. Arrancar solo el Compose base sobre la base pública puede habilitar datos de prueba. Usa contextos de navegador separados para las pruebas, ya que las cookies de localhost se comparten entre puertos.

## Qué hace el perfil público

| Tema | Comportamiento |
| --- | --- |
| Entorno | `ASPNETCORE_ENVIRONMENT=Production`, sin Scalar/OpenAPI, sin páginas de error detalladas (los 500 responden un mensaje genérico). |
| Datos de ejemplo | `Seed__Enabled=false` fijo. Si la base ya tiene cuentas del seed (contraseña común conocida), al arrancar se bloquean, pierden su contraseña y se cierran sus sesiones. |
| Superadministrador | El script de alta solicita la contraseña en privado y solo crea el primer administrador real. |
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

PLATFORM_BOOTSTRAP_ENABLED=false
SEED_ENABLED=false
BACKUP_DIR=./backups
```

Para conocer el dominio antes de levantar Nexo:

- Tailscale: `tailscale status --json` muestra `Self.DNSName` (quita el punto final), por ejemplo `mi-pc.mi-tailnet.ts.net`.
- Cloudflare rápido: el dominio `*.trycloudflare.com` cambia cada vez que inicias `cloudflared`. Inicia el túnel primero (paso 3), copia el dominio en `PUBLIC_HOST` y luego levanta o reinicia la API (`... up -d api`). Con un túnel con nombre y dominio propio el valor es fijo.

Genera la contraseña con un gestor de contraseñas; no la reutilices.

## 2. Levantar el perfil público

```powershell
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml up -d --build
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml logs -f api
```

Para crear el primer superadministrador, usa un correo propio que no esté registrado. El script solicita una contraseña oculta de 20 a 128 caracteres con mayúscula, minúscula, número y símbolo. La envía por entrada estándar a un contenedor temporal. No guardes la contraseña en el repositorio ni en `.env`.

```powershell
.\deploy\crear-superadministrador.ps1
```

Comprueba el mensaje de alta y activa la verificación en dos pasos desde Mi perfil. El script no cambia contraseñas ni privilegios existentes. Los administradores de demostración deshabilitados no impiden el alta.

Comprueba el acceso local en http://localhost:8080/ingresar. El dominio público mantiene HTTPS.

## 2.1. Levantar Desarrollo/QA para Playwright

Crea `.env.qa` a partir de `.env.example` para una instalación nueva. Define valores exclusivos de QA para `POSTGRES_PASSWORD`, `NEXO_APP_DB_PASSWORD`, `JWT_SIGNING_KEY`, `SEED_PASSWORD`, `EVOLUTION_API_KEY` y `EVOLUTION_DB_PASSWORD`. Usa una clave JWT aleatoria de al menos 32 caracteres distinta de la pública. No exportes esas variables en la sesión de PowerShell porque tienen prioridad sobre los archivos.

Si ya existe el volumen de QA, conserva sus credenciales originales. En esta PC se usaba `Front/.angular/msg.env`. Si aún no tienes `.env.qa`, copia ese archivo con `Copy-Item Front/.angular/msg.env .env.qa`. No regeneres secretos ni borres el volumen. Tanto `.env` como `.env.qa` están excluidos de Git.

Solo en QA, `QA_LOGIN_PER_MINUTE` en `.env.qa` permite ajustar el límite de login por IP para Playwright (120 por minuto por defecto). Recrea la API para aplicar el cambio. El perfil público conserva 10 por minuto. El bloqueo por credenciales incorrectas sigue vigente.

Inicia los servicios de QA sin arrancar ni recrear Evolution. El correo queda en http://localhost:8026.

```powershell
docker compose --env-file .env.qa -p nexo-msg-qa -f docker-compose.yml -f docker-compose.qa.yml up -d --no-deps --wait db mailpit
docker compose --env-file .env.qa -p nexo-msg-qa -f docker-compose.yml -f docker-compose.qa.yml up -d --build --no-deps api web
docker compose --env-file .env.qa -p nexo-msg-qa -f docker-compose.yml -f docker-compose.qa.yml ps
```

Configura Playwright con `baseURL` igual a `http://localhost:8081`. En `/ingresar` prueba Hernán Mendoza (`hmendoza@tecnosur.ec`, propietario), Marco Vélez (`mvelez@tecnosur.ec`, técnico) y Andrés Villacís (`andres@nexogestion.app`, superadministrador). Usa la contraseña del seed. El mismo intento en 8080 debe devolver HTTP 401 para las tres cuentas. Nunca uses la base pública para pruebas de escritura.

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

`cloudflared` muestra el enlace `https://<algo>.trycloudflare.com`. Copia el dominio en `PUBLIC_HOST` y reinicia la API (`docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml up -d api`). Deja esa ventana abierta mientras quieras el enlace activo.

## 4. Detener

- Tailscale: `tailscale funnel reset` (quita la configuración de Funnel; `tailscale funnel status` debe quedar vacío).
- Cloudflare: `Ctrl+C` en la ventana de `cloudflared`.
- Nexo completo: `docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml down` (los datos quedan en los volúmenes; no uses `-v` salvo que quieras borrarlos).

Cerrar el túnel basta para que Nexo deje de ser accesible desde internet; los contenedores siguen solo en `127.0.0.1`.

## 5. Antes de compartir el enlace

- [ ] `SEED_ENABLED=false` y en el registro de la API no aparecen datos de ejemplo.
- [ ] `PLATFORM_BOOTSTRAP_ENABLED=false` y sin `PLATFORM_BOOTSTRAP_PASSWORD` en `.env` tras el primer arranque.
- [ ] El superadministrador tiene verificación en dos pasos activa.
- [ ] `PUBLIC_HOST` coincide con el dominio del túnel (si no, la API responde 400 por host no permitido).
- [ ] `docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml ps` muestra puertos solo en `web` (`127.0.0.1:8080->80`).
- [ ] `https://<PUBLIC_HOST>/scalar` y `/openapi/v1.json` no responden la documentación de la API.
- [ ] Correo: con `EMAIL_HOST` vacío los correos van a Mailpit (sin puerto publicado, nadie los recibe). Configura un proveedor SMTP real si las invitaciones o avisos deben llegar.
- [ ] `JWT_SIGNING_KEY`, `POSTGRES_PASSWORD` y el resto de secretos son únicos y no son los de desarrollo.
- [ ] Existe al menos un respaldo en `BACKUP_DIR` y sabes restaurarlo (abajo).
- [ ] Windows no se suspende mientras el enlace esté en uso, y el antivirus/firewall no bloquea Docker.

## Respaldos

El servicio `backup` espera a la base y, cada día a partir de `BACKUP_HOUR` (2:00 en `BACKUP_TZ`), crea `nexo-AAAA-MM-DD.dump`. Si la PC estaba apagada a esa hora, el respaldo se hace al encenderla. Se conservan los 7 más recientes.

Respaldo inmediato:

```powershell
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml exec backup sh /usr/local/bin/pg-backup.sh ahora
```

Restaurar (sobrescribe los datos actuales de la base `nexo`; detén la API antes):

```powershell
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml stop api
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml exec backup pg_restore --clean --if-exists --no-owner -d nexo /backups/nexo-AAAA-MM-DD.dump
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml start api
```

Copia de vez en cuando la carpeta de respaldos a otro disco o a la nube: si falla el disco de esta PC, los respaldos locales se pierden con él.

## Verificación pendiente del perfil público

- [ ] Cuando exista la primera empresa real con su propietario, abrir Configuración en 8080 y comprobar el ancho del contenido, el desplazamiento y el pie del sidebar a 1920×1080, también con escala 1,25, y a 1366×768. La cuenta disponible redirige a Inicio por permisos. El mismo shell ya pasó estas comprobaciones en Configuración en QA 8081. Mantener deshabilitadas las cuentas de demostración en producción.
