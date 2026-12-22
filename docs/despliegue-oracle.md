# Desplegar Nexo gratis en Oracle Cloud

El front, la API, WhatsApp y la base de datos quedan en un servidor ARM del plan Always Free. La base va en un proyecto de Compose separado, así que actualizar o reiniciar la aplicación no la toca y se puede mudar a otro proveedor con una orden.

```text
Internet ─ HTTPS ─ caddy ─ web (nginx) ─ api ──(NEXO_DB_*)── PostgreSQL
                                          └─ evolution (WhatsApp)
Proyecto nexo-gestion: caddy, web, api, evolution, evolution-db, mailpit, backup
Proyecto nexo-bd:      nexo-db (volumen nexo-bd-datos)
```

Nexo consulta la base cada 5 a 15 segundos para enviar avisos. Por eso no conviene un PostgreSQL gratuito que cobre por horas activas o se suspenda: nunca llegaría a descansar.

## 1. Crear el servidor

1. Crea la cuenta en [Oracle Cloud Free Tier](https://www.oracle.com/cloud/free/). Elige bien la región principal: los recursos gratuitos solo se crean ahí.
2. En la consola, abre **Create a VM instance** y configura:

| Opción | Valor |
| --- | --- |
| Image | Canonical Ubuntu 24.04 |
| Shape | Ampere, `VM.Standard.A1.Flex`, con 2 OCPU y 12 GB |
| Networking | Red nueva, subred pública y **Assign a public IPv4 address** |
| SSH keys | **Generate a key pair for me**. Guarda la clave privada: no se puede volver a descargar |
| Boot volume | 100 GB (el plan incluye 200 GB en total) |

Si aparece `out of host capacity`, Oracle no tiene cupo en ese momento. Prueba con otro *availability domain* o más tarde.

3. Abre los puertos: **Networking > Virtual Cloud Networks**, tu red, tu subred, **Default Security List**, **Add Ingress Rules**. Origen `0.0.0.0/0`, protocolo TCP, puerto de destino `80`. Repite con `443`. No abras el 5432.

## 2. Conseguir la dirección

En [DuckDNS](https://www.duckdns.org) crea un subdominio, por ejemplo `mi-nexo`, y pon la IP pública del servidor. Si ya tienes un dominio, crea un registro A hacia esa IP. Comprueba con `nslookup mi-nexo.duckdns.org` que devuelve la IP antes de seguir, porque el certificado HTTPS depende de ello.

## 3. Instalar

En la PC, con PowerShell 7 y desde la raíz del repositorio:

```powershell
.\deploy\oracle\subir.ps1 -Servidor <IP> -Llave <ruta de la clave privada> -Dominio mi-nexo.duckdns.org
```

El script sube el último commit local (no pasa por GitHub ni sube tu `.env`), instala Docker, genera claves nuevas en `~/nexo/.env`, construye y arranca todo. Si Windows rechaza la clave por permisos: `icacls <clave> /inheritance:r /grant:r "$($env:USERNAME):R"`.

Luego entra al servidor y crea tu cuenta:

```powershell
ssh -i <clave privada> ubuntu@<IP>
```

```bash
bash ~/nexo/app/deploy/oracle/nexo.sh crear-admin
bash ~/nexo/app/deploy/oracle/nexo.sh estado
```

Abre `https://mi-nexo.duckdns.org/ingresar`, entra y activa la verificación en dos pasos en Mi perfil.

## 4. Día a día

Todas las órdenes van en el servidor, con `bash ~/nexo/app/deploy/oracle/nexo.sh <orden>`:

| Orden | Para qué |
| --- | --- |
| `estado` | Ver contenedores, salud y disco |
| `registros api` | Ver los registros de un servicio |
| `iniciar` | Levantar todo o aplicar cambios de `.env` |
| `respaldar` | Respaldo inmediato |
| `restaurar <archivo>` | Volver a un respaldo. Antes guarda una copia de los datos actuales |
| `mudar-bd` | Cambiar la base de sitio |

Para publicar una versión nueva, haz commit y repite `subir.ps1`. La base y `.env` se conservan. La versión anterior del código queda en `~/nexo/app.anterior`; volver a ella solo es seguro si la nueva no trajo migraciones.

### Correo

Sin configurar SMTP, los correos quedan en una bandeja de prueba y **no llegan a nadie**. Para verla: `ssh -L 8025:127.0.0.1:8025 -i <clave> ubuntu@<IP>` y abre http://localhost:8025. Para enviar de verdad, completa `EMAIL_*` en `~/nexo/.env` y ejecuta `iniciar`. Oracle bloquea la salida por el puerto 25; usa el 587 con `EMAIL_SECURITY=StartTls`.

## 5. Respaldos

Cada día, desde las 2:00 de Ecuador, se guarda un respaldo en `~/nexo/backups` y se conservan 7. Están en el mismo servidor, así que no sirven si Oracle lo retira. **Una vez por semana**, descarga una copia a la PC:

```powershell
.\deploy\oracle\descargar-respaldo.ps1 -Servidor <IP> -Llave <clave privada>
```

Queda en `backups/oracle` y trae la base, las claves y `.env`. Guárdalo en un lugar privado. Sin las claves (`keys`) no se pueden leer los datos cifrados, como las contraseñas de equipos recibidos.

**Si pierdes el servidor:** crea otro, apunta el dominio a la IP nueva, repite el paso 3, sube el `.tar.gz` con `scp` y ejecuta `restaurar <archivo>.tar.gz`. La sesión de WhatsApp no va en el respaldo: hay que volver a escanear el código QR.

**Riesgo de inactividad.** Oracle puede recuperar un servidor gratuito si durante 7 días el uso de CPU, red y memoria queda por debajo del 20 % ([condiciones](https://docs.oracle.com/en-us/iaas/Content/FreeTier/resourceref.htm)). En la prueba, todos los contenedores en reposo usaron unos 600 MB, cerca del 5 % de 12 GB, así que Nexo con poco uso puede entrar en ese caso. Atiende los avisos de Oracle y mantén copias fuera.

## 6. Mudar la base a otro sitio

```bash
bash ~/nexo/app/deploy/oracle/nexo.sh mudar-bd
```

Pide los datos del PostgreSQL nuevo y luego:

1. Comprueba que esté vacío, sea versión 18 y el usuario tenga los permisos necesarios. Si algo falta, no cambia nada.
2. Detiene Nexo, copia los datos y compara el número de filas de cada tabla.
3. Conecta Nexo a la base nueva. Si no arranca, vuelve solo a la anterior.

Nexo queda fuera de servicio mientras copia. La base anterior no se borra. Los respaldos diarios pasan a hacerse sobre la nueva.

El proveedor debe ofrecer:

- PostgreSQL 18 y conexión directa, no solo por *pooler*.
- Un usuario con `CREATEROLE` y `BYPASSRLS`. El aislamiento entre empresas usa RLS forzada y, sin ese permiso, la API no podría hacer sus tareas de sistema.
- Que no se suspenda por inactividad ni limite las horas activas.

Para volver a la base anterior justo después de la mudanza, copia `~/nexo/.env.antes-de-mudar-…` sobre `~/nexo/.env` y ejecuta `iniciar`. Lo registrado desde la mudanza no estará allí.

## 7. Llevar los datos que ya tienes en la PC

Opcional. Con Nexo encendido en la PC, junta el respaldo y las claves, y súbelos:

```powershell
docker compose -p nexo-gestion -f docker-compose.yml -f docker-compose.public.yml exec backup sh /usr/local/bin/pg-backup.sh ahora
docker cp nexo-gestion-api-1:/keys backups/keys
tar -czf backups/desde-pc.tar.gz -C backups nexo-AAAA-MM-DD.dump keys
scp -i <clave privada> backups/desde-pc.tar.gz ubuntu@<IP>:
```

En el servidor: `bash ~/nexo/app/deploy/oracle/nexo.sh restaurar ~/desde-pc.tar.gz`. Reemplaza todo lo que haya, incluida la cuenta de administrador: después se entra con las cuentas de la PC.

## Si algo falla

| Síntoma | Qué revisar |
| --- | --- |
| La página no abre, pero `estado` dice `Healthy` dentro del servidor | Las reglas 80 y 443 del paso 1 y que el dominio apunte a la IP |
| Error de certificado | `registros caddy`. Suele ser el dominio sin apuntar o el puerto 80 cerrado |
| Error 400 | `PUBLIC_HOST` en `~/nexo/.env` no coincide con la dirección que usas |
| Error 502 | `registros api` |
