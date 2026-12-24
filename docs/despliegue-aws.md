# Desplegar Nexo en AWS

El front, la API, WhatsApp y la base de datos quedan en un servidor EC2. La base va en un proyecto de Compose separado, así que actualizar o reiniciar la aplicación no la toca y se puede mudar a otro proveedor con una orden.

```text
Internet ─ HTTPS ─ caddy ─ web (nginx) ─ api ──(NEXO_DB_*)── PostgreSQL
                                          └─ evolution (WhatsApp)
Proyecto nexo-gestion: caddy, web, api, evolution, evolution-db, mailpit, backup
Proyecto nexo-bd:      nexo-db (volumen nexo-bd-datos)
```

AWS Amplify no sirve para esto: solo aloja el front, y Nexo espera la API en la misma dirección. No hace falta crear nada ahí.

## Cuánto cuesta y cuánto dura

El [plan gratuito](https://aws.amazon.com/free/free-tier-faqs/) da 100 USD al registrarse y hasta 100 USD más por [completar actividades](https://docs.aws.amazon.com/awsaccountbilling/latest/aboutv2/free-tier-plans-activities.html) de 20 USD cada una. Termina a los 6 meses o al agotar el crédito, lo que pase primero. Entonces AWS suspende la cuenta, y Nexo deja de funcionar. Si no pasas a un plan de pago en 90 días, borra todo.

Precios de Virginia (`us-east-1`), a diciembre de 2026, con 730 horas al mes:

| Concepto | `t3.small` (2 GB) | `c7i-flex.large` (4 GB) |
| --- | --- | --- |
| Servidor | 15,18 USD | 61,90 USD |
| IP pública | 3,65 USD | 3,65 USD |
| Disco gp3 de 30 GB | 2,40 USD | 2,40 USD |
| **Total al mes** | **21,23 USD** | **67,95 USD** |
| Con 100 USD de crédito | 4,7 meses | 1,5 meses |
| Con 200 USD de crédito | los 6 meses | 2,9 meses |

Empieza con `t3.small`. Para cubrir los 6 meses hacen falta unos 128 USD: completa al menos dos actividades del panel **Explore AWS**, en la página de inicio de la consola. **Set up a cost budget** es la más sencilla y además te avisa del gasto.

Si Nexo va lento, se puede cambiar el tamaño sin perder datos: detén el servidor, **Actions > Instance settings > Change instance type**, y vuelve a iniciarlo.

## 1. Crear el servidor

1. Arriba a la derecha de la consola, elige la región **US East (N. Virginia)**.
2. En el buscador escribe **EC2**, ábrelo y pulsa **Launch instance**.

| Sección | Valor |
| --- | --- |
| Name | `nexo` |
| Application and OS Images | **Ubuntu**, Ubuntu Server 24.04 LTS, 64-bit (x86) |
| Instance type | `t3.small` |
| Key pair | **Create new key pair**, nombre `nexo-aws`, tipo RSA o ED25519, formato `.pem`. Se descarga una sola vez: guárdalo en `C:\Users\<tu usuario>\.ssh` |
| Network settings | Marca **Allow SSH traffic from** y elige **My IP**. Marca también **Allow HTTPS traffic from the internet** y **Allow HTTP traffic from the internet** |
| Configure storage | 30 GiB, gp3 |

3. Pulsa **Launch instance**.
4. Fija la IP, porque la normal cambia si el servidor se detiene: menú izquierdo **Elastic IPs > Allocate Elastic IP address > Allocate**. Selecciónala, **Actions > Associate Elastic IP address**, elige la instancia `nexo` y **Associate**. Esa es la IP de los pasos siguientes. Cuesta lo mismo que la normal mientras esté en uso.

Si más adelante SSH no conecta, quizá cambió la IP de tu casa: en el *security group* de la instancia, edita la regla de SSH y vuelve a elegir **My IP**.

## 2. Conseguir la dirección

En [DuckDNS](https://www.duckdns.org) crea un subdominio, por ejemplo `mi-nexo`, y pon la IP elástica. Si ya tienes un dominio, crea un registro A hacia esa IP. Antes de seguir, comprueba que `nslookup mi-nexo.duckdns.org` devuelva la IP: el certificado HTTPS depende de ello.

## 3. Instalar

En la PC, con PowerShell 7 y desde la raíz del repositorio:

```powershell
.\deploy\servidor\subir.ps1 -Servidor <IP> -Llave C:\Users\<tu usuario>\.ssh\nexo-aws.pem -Dominio mi-nexo.duckdns.org
```

El script sube el último commit local (no pasa por GitHub ni sube tu `.env`), instala Docker, genera claves nuevas en `~/nexo/.env`, construye y arranca todo. Si Windows rechaza la clave por permisos: `icacls <clave> /inheritance:r /grant:r "$($env:USERNAME):R"`.

Luego entra al servidor y crea tu cuenta:

```powershell
ssh -i <clave .pem> ubuntu@<IP>
```

```bash
bash ~/nexo/app/deploy/servidor/nexo.sh crear-admin
bash ~/nexo/app/deploy/servidor/nexo.sh estado
```

Abre `https://mi-nexo.duckdns.org/ingresar`, entra y activa la verificación en dos pasos en Mi perfil.

## 4. Día a día

Todas las órdenes van en el servidor, con `bash ~/nexo/app/deploy/servidor/nexo.sh <orden>`:

| Orden | Para qué |
| --- | --- |
| `estado` | Ver contenedores, salud y disco |
| `registros api` | Ver los registros de un servicio |
| `iniciar` | Levantar todo o aplicar cambios de `.env` |
| `respaldar` | Respaldo inmediato |
| `restaurar <archivo>` | Volver a un respaldo. Antes guarda una copia de los datos actuales |
| `fotos <bucket>` | Guardar las fotos en Amazon S3 ([guía](fotos-s3.md)). Sin bucket, muestra cuántas faltan por pasar |
| `mudar-bd` | Cambiar la base de sitio |
| `quitar-redes` | Volver a dejar entrar a los superadministradores desde cualquier red, si la lista de redes permitidas te dejó fuera |

Estas mismas órdenes están en **Configuración > Servidor (AWS)**, con un botón para copiarlas. Nexo no ejecuta ninguna desde la web.

Para publicar una versión nueva, haz commit y repite `subir.ps1`. La base y `.env` se conservan. La versión anterior del código queda en `~/nexo/app.anterior`; volver a ella solo es seguro si la nueva no trajo migraciones.

### Cambiar la dirección

Crea en el DNS un registro A del dominio nuevo hacia la IP del servidor (en Cloudflare, con la nube gris: **Solo DNS**) y ejecuta en la PC:

```powershell
.\deploy\servidor\cambiar-dominio.ps1 -Servidor <IP> -Llave <clave .pem> -Dominio nexo.midominio.com
```

Comprueba el DNS, pide el certificado y cambia los enlaces de los correos. Si algo falla, Nexo sigue en la dirección anterior. Al terminar, la anterior redirige a la nueva mientras su dominio siga apuntando al servidor.

### Correo

Sin configurar SMTP, los correos quedan en una bandeja de prueba y **no llegan a nadie**. Para verla: `ssh -L 8025:127.0.0.1:8025 -i <clave> ubuntu@<IP>` y abre http://localhost:8025. Para enviar de verdad, hay dos caminos:

- **Configuración > Correo saliente**, en Nexo: eliges el proveedor, pruebas la conexión y guardas. Se aplica sin reiniciar y manda sobre `.env`.
- `EMAIL_*` en `~/nexo/.env` y luego `iniciar`. Es lo que se usa mientras no se guarde nada en Nexo, y queda como respaldo. **Volver a los valores del servidor** regresa a ellos.

La clave guardada en Nexo va cifrada con las claves del servidor (`keys`): si restauras una base sin ellas, hay que volver a escribirla. AWS bloquea la salida por el puerto 25; usa el 587 con `EMAIL_SECURITY=StartTls`.

### Notificaciones push

No hay que configurar nada: `iniciar` (que `subir.ps1` ejecuta en cada versión) crea la clave `NEXO_PUSH_KEY` en `~/nexo/.env` si todavía no existe, y después la conserva. No la borres ni la cambies: los equipos que ya activaron las notificaciones dejarían de recibirlas.

Cada persona las activa en su navegador, desde la campana. El permiso va ligado a la dirección de Nexo: si vas a cambiarla, hazlo antes, o habrá que activarlas de nuevo en la dirección nueva.

## 5. Respaldos

Cada día, desde las 2:00 de Ecuador, se guarda un respaldo en `~/nexo/backups` y se conservan 7. Están en el mismo servidor, así que se pierden si se borra la instancia o se cierra la cuenta. **Una vez por semana**, descarga una copia a la PC:

```powershell
.\deploy\servidor\descargar-respaldo.ps1 -Servidor <IP> -Llave <clave privada>
```

Al terminar, el script avisa a Nexo con un token de un solo uso que crea el servidor, y Configuración > Copias y retención muestra la fecha. Pasados 7 días sin descargar, lo recuerda.

Queda en `backups/servidor` y trae la base, las claves y `.env`. Guárdalo en un lugar privado. Sin las claves (`keys`) no se pueden leer los datos cifrados, como las contraseñas de equipos recibidos.

Con las fotos en S3, este respaldo **no las incluye**: trae solo su ubicación en el bucket. Las protege el control de versiones de S3 ([detalle](fotos-s3.md#respaldo)).

**Si pierdes el servidor, o te vas a otro proveedor:** crea uno con Ubuntu, apunta el dominio a la IP nueva, repite el paso 3, sube el `.tar.gz` con `scp` y ejecuta `restaurar <archivo>.tar.gz`. La sesión de WhatsApp no va en el respaldo: hay que volver a escanear el código QR.

**Antes de que termine el plan gratuito**, descarga una copia o pasa la cuenta al plan de pago. AWS no permite volver del plan de pago al gratuito.

## 6. Mudar la base a otro sitio

```bash
bash ~/nexo/app/deploy/servidor/nexo.sh mudar-bd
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

En el servidor: `bash ~/nexo/app/deploy/servidor/nexo.sh restaurar ~/desde-pc.tar.gz`. Reemplaza todo lo que haya, incluida la cuenta de administrador: después se entra con las cuentas de la PC.

## Si algo falla

| Síntoma | Qué revisar |
| --- | --- |
| La página no abre, pero `estado` dice `Healthy` dentro del servidor | Que HTTP y HTTPS estén permitidos en el *security group* y que el dominio apunte a la IP |
| Error de certificado | `registros caddy`. Suele ser el dominio sin apuntar o el puerto 80 cerrado |
| Error 400 | `PUBLIC_HOST` en `~/nexo/.env` no coincide con la dirección que usas |
| Error 502 | `registros api` |
