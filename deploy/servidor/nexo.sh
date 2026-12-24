#!/usr/bin/env bash
# Operación de Nexo en su servidor. Uso: bash nexo.sh <orden>
set -euo pipefail

APP=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
RAIZ=$(dirname "$APP")
ENV_FILE="${NEXO_ENV:-$RAIZ/.env}"
RED=nexo-datos
PG_IMAGE=postgres:18.7
# La imagen de PostgreSQL no trae certificados raíz: para verificar a un proveedor se usan los del servidor.
CERTIFICADOS=/etc/ssl/certs/ca-certificates.crt

ayuda() {
  cat <<'EOF'
Uso: bash nexo.sh <orden>

  iniciar            Construye y levanta la base y la aplicación. También sirve para aplicar una versión nueva.
  estado             Muestra los contenedores y si Nexo responde.
  registros [svc]    Sigue los registros (api, web, caddy, evolution, backup).
  crear-admin        Crea el primer superadministrador.
  respaldar          Hace un respaldo de la base ahora.
  empaquetar         Junta el último respaldo, las claves y .env en un archivo para guardarlo fuera del servidor.
  autorizar-aviso <arch> Crea el token de un solo uso con el que descargar-respaldo.ps1 avisa a Nexo que terminó.
  restaurar <arch>   Reemplaza los datos por los de un respaldo (.dump) o un paquete de empaquetar (.tar.gz).
  cambiar-dominio <d> Cambia la dirección pública. La anterior queda redirigiendo a la nueva.
  quitar-redes       Quita la lista de redes permitidas, si dejó fuera a los superadministradores.
  fotos [bucket] [region]  Guarda las fotos en ese bucket de Amazon S3, incluidas las que ya hay. Sin bucket, muestra cuántas faltan.
  mudar-bd           Pasa la base a otro PostgreSQL y conecta Nexo a ella.
EOF
}

error() { echo "ERROR: $*" >&2; exit 1; }

docker_() { if docker info >/dev/null 2>&1; then docker "$@"; else sudo docker "$@"; fi; }
bd() { docker_ compose --env-file "$ENV_FILE" -f "$APP/deploy/servidor/docker-compose.db.yml" "$@"; }
app() {
  docker_ compose --env-file "$ENV_FILE" --project-directory "$APP" \
    -f "$APP/docker-compose.yml" -f "$APP/docker-compose.public.yml" -f "$APP/deploy/servidor/docker-compose.app.yml" "$@"
}

leer() { sed -n "s/^$1=//p" "$ENV_FILE" | tail -1 | sed "s/^'\(.*\)'\$/\1/"; }

# Conexión activa: variables PG* que entienden psql, pg_dump y pg_restore.
cargar_conexion() {
  PGHOST=$(leer NEXO_DB_HOST) PGPORT=$(leer NEXO_DB_PORT) PGDATABASE=$(leer NEXO_DB_NAME) PGUSER=$(leer NEXO_DB_USER)
  PGPASSWORD=$(leer NEXO_DB_PASSWORD) PGSSLMODE=$(leer NEXO_DB_SSL) PGSSLROOTCERT=$(leer NEXO_DB_SSL_CA)
  export PGHOST PGPORT PGDATABASE PGUSER PGPASSWORD PGSSLMODE PGSSLROOTCERT
}

# Ejecuta una herramienta de PostgreSQL contra la conexión cargada. $TRABAJO se ve como /trabajo.
# Las claves viajan por un archivo temporal y no por la línea de comandos, que otros procesos pueden leer.
pg() {
  local vars="$TRABAJO/.pgenv"
  (umask 077; env | grep -E '^PG(HOST|PORT|DATABASE|USER|PASSWORD|SSLMODE|SSLROOTCERT)=' > "$vars")
  docker_ run --rm -i --network "$RED" --env-file "$vars" -v "$TRABAJO:/trabajo" -v "$CERTIFICADOS:$CERTIFICADOS:ro" "$PG_IMAGE" "$@"
}
sql() { pg psql -XqAt -v ON_ERROR_STOP=1 "$@"; }

crear_trabajo() {
  TRABAJO=$(mktemp -d "$RAIZ/.trabajo.XXXXXX")
  trap 'rm -rf "$TRABAJO" 2>/dev/null || sudo rm -rf "$TRABAJO"' EXIT
}

base_local() { [ "$(leer NEXO_DB_HOST)" = nexo-db ]; }

levantar_base() {
  docker_ network inspect "$RED" >/dev/null 2>&1 || docker_ network create "$RED" >/dev/null
  if base_local; then bd up -d --wait; fi
}

# La API solo acepta su dominio público o localhost como Host; con 127.0.0.1 responde 400.
salud() { curl -s -m 5 -H 'Host: localhost' http://127.0.0.1:8080/health || true; }

esperar_api() {
  echo "Esperando a que Nexo responda..."
  for _ in $(seq 1 60); do
    if [ "$(salud)" = Healthy ]; then echo "Nexo responde y la base está conectada."; return 0; fi
    sleep 3
  done
  return 1
}

arrancar_app() {
  # nginx guarda la dirección de la API al arrancar; si la API se recreó, hay que reiniciarlo.
  app up -d && app restart web && esperar_api
}

# Datos que Nexo muestra en Configuración: la máquina, según AWS, y el commit que trae el código subido.
identificar() {
  local pase tipo region
  if pase=$(curl -fsS -m 2 -X PUT http://169.254.169.254/latest/api/token -H 'X-aws-ec2-metadata-token-ttl-seconds: 60' 2>/dev/null); then
    tipo=$(curl -fsS -m 2 -H "X-aws-ec2-metadata-token: $pase" http://169.254.169.254/latest/meta-data/instance-type 2>/dev/null) || tipo=''
    region=$(curl -fsS -m 2 -H "X-aws-ec2-metadata-token: $pase" http://169.254.169.254/latest/meta-data/placement/region 2>/dev/null) || region=''
    if [[ "$tipo" =~ ^[a-z0-9.-]+$ && "$region" =~ ^[a-z0-9-]+$ ]]; then
      fijar NEXO_SERVER_PROVIDER "AWS EC2"; fijar NEXO_SERVER_INSTANCE "$tipo"; fijar NEXO_SERVER_REGION "$region"
    fi
  fi
  if [[ "$(cat "$RAIZ/app/COMMIT" 2>/dev/null)" =~ ^[0-9a-f]{40}$ ]]; then fijar NEXO_COMMIT "${BASH_REMATCH[0]:0:12}"; fi
}

# Clave con la que Nexo firma las notificaciones push (P-256 en PKCS#8). Se crea una sola vez:
# si cambiara, los equipos que ya activaron las notificaciones dejarían de recibirlas.
asegurar_clave_push() {
  local clave
  [ -z "$(leer NEXO_PUSH_KEY)" ] || return 0
  clave=$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -pkeyopt ec_param_enc:named_curve |
    openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0)
  fijar NEXO_PUSH_KEY "$clave"
  echo "==> Notificaciones push: clave creada en $ENV_FILE"
}

# Salida de emergencia si una lista de redes permitidas deja fuera a todos los superadministradores.
quitar_redes() {
  crear_trabajo
  cargar_conexion
  sql -c "UPDATE platform_sections SET data = jsonb_set(data, '{networks}', '[]'), version = version + 1, updated_at = now(), updated_by = 'nexo.sh' WHERE section = 'security'" >/dev/null
  echo "Listo. En menos de un minuto se podrá entrar desde cualquier red."
}

iniciar() {
  levantar_base
  identificar
  asegurar_clave_push
  # De a uno: construir la web y la API a la vez agota la memoria de un servidor pequeño.
  app build api
  app build web
  arrancar_app || { app logs --tail 40 api; error "La API no respondió. Arriba están sus últimos registros."; }
  # Montan archivos del código: tras subir una versión nueva hay que recrearlos para que lean los actuales.
  app up -d --no-deps --force-recreate caddy backup
  # Cada versión deja imágenes viejas que llenarían un disco pequeño.
  docker_ image prune -f >/dev/null
  docker_ builder prune -f --filter until=240h >/dev/null
  echo "Dirección pública: https://$(leer PUBLIC_HOST)"
}

estado() {
  if base_local; then bd ps; else echo "Base de datos externa: $(leer NEXO_DB_HOST)"; fi
  app ps
  echo
  local dentro; dentro=$(salud)
  echo "Dentro del servidor: ${dentro:-sin respuesta}"
  echo "Desde internet:      $(curl -s -m 10 "https://$(leer PUBLIC_HOST)/health" || echo 'sin respuesta (revisa el dominio y los puertos 80 y 443)')"
  df -h "$RAIZ" | awk 'NR==2 {print "Disco: " $3 " usados de " $2 " (" $5 ")"}'
}

crear_admin() {
  local correo clave
  read -rp "Correo del superadministrador: " correo
  read -rsp "Contraseña (20 a 128 caracteres, con mayúscula, minúscula, número y símbolo): " clave; echo
  printf '%s\n%s\n' "$correo" "$clave" | app run --rm --no-deps -T api --bootstrap-only
}

respaldar() { app exec -T backup sh /usr/local/bin/pg-backup.sh ahora; }

empaquetar() {
  respaldar
  crear_trabajo
  local ultimo destino
  ultimo=$(sudo ls -1 "$(leer BACKUP_DIR)" | grep -E '^nexo-.*\.dump$' | sort | tail -1)
  destino="$RAIZ/salida/nexo-completo-$(date +%F).tar.gz"
  # Sin las claves de la API no se pueden leer los datos cifrados, aunque se tenga el respaldo.
  app cp api:/keys "$TRABAJO/keys"
  sudo cp "$(leer BACKUP_DIR)/$ultimo" "$ENV_FILE" "$TRABAJO/"
  sudo tar -C "$TRABAJO" -czf "$destino" "$ultimo" .env keys
  sudo chown "$(id -un)" "$destino"
  chmod 600 "$destino"
  echo "$destino"
}

# Imprime «<dirección> <token>». En la base solo queda el hash del token, que vence en 6 horas y sirve una vez.
autorizar_aviso() {
  local archivo="${1:-}" token hash
  [[ "$archivo" =~ ^nexo-[A-Za-z0-9._-]{1,110}$ ]] || error "Uso: nexo.sh autorizar-aviso nexo-completo-AAAA-MM-DD.tar.gz"
  crear_trabajo
  cargar_conexion
  token=$(openssl rand -hex 32)
  hash=$(printf %s "$token" | sha256sum | cut -d' ' -f1)
  sql -v hash="$hash" -v archivo="$archivo" >/dev/null <<'SQL' || error "La base no aceptó el aviso."
DELETE FROM backup_downloads WHERE completed_at IS NULL AND expires_at < now();
INSERT INTO backup_downloads (id, token_hash, file_name, created_at, expires_at)
VALUES (gen_random_uuid(), :'hash', :'archivo', now(), now() + interval '6 hours');
SQL
  echo "https://$(leer PUBLIC_HOST) $token"
}

# Convierte /trabajo/nexo.dump en SQL y lo aplica en una sola transacción: o entra todo o no cambia nada.
# Los pasos van unidos con && porque se llama dentro de una condición, donde "set -e" no actúa.
cargar_dump() {
  pg pg_restore --no-owner --no-comments -f /trabajo/nexo.sql /trabajo/nexo.dump &&
    # Las políticas y permisos nombran a nexo_app. La API le pone su contraseña al arrancar.
    sql -c "DO \$\$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'nexo_app') THEN
              CREATE ROLE nexo_app NOLOGIN NOCREATEDB NOCREATEROLE; END IF; END \$\$;" &&
    sql --single-transaction "$@" -f /trabajo/nexo.sql >/dev/null
}

contar_filas() {
  sql -c "SELECT format('SELECT %L || '' '' || count(*) FROM %I.%I;', schemaname || '.' || tablename, schemaname, tablename)
          FROM pg_tables WHERE schemaname IN ('public', 'hangfire') ORDER BY schemaname, tablename;" > "$TRABAJO/contar.sql" &&
    sql -f /trabajo/contar.sql
}

restaurar() {
  local archivo="${1:-}" respuesta
  [ -n "$archivo" ] || error "Indica el archivo: nexo.sh restaurar /ruta/nexo-AAAA-MM-DD.dump (o el .tar.gz de empaquetar)"
  sudo test -f "$archivo" || error "No existe $archivo"
  read -rp "Se reemplazarán TODOS los datos de $(leer PUBLIC_HOST) por los de $(basename "$archivo"). Escribe SI para seguir: " respuesta
  [ "$respuesta" = SI ] || error "Cancelado. No cambió nada."
  crear_trabajo
  cargar_conexion
  local claves=''
  if [[ "$archivo" == *.tar.gz ]]; then
    claves="$TRABAJO/paquete/keys"
    mkdir "$TRABAJO/paquete"
    sudo tar -C "$TRABAJO/paquete" -xzf "$archivo"
    sudo test -d "$claves" || error "El paquete no trae la carpeta keys."
    [ "$(sudo find "$TRABAJO/paquete" -maxdepth 1 -name '*.dump' | wc -l)" = 1 ] || error "El paquete debe traer un solo respaldo .dump."
    sudo find "$TRABAJO/paquete" -maxdepth 1 -name '*.dump' -exec cp {} "$TRABAJO/nexo.dump" \;
  else
    sudo cp "$archivo" "$TRABAJO/nexo.dump"
  fi
  sudo chmod 644 "$TRABAJO/nexo.dump"
  app stop api backup
  local previo
  previo="antes-de-restaurar-$(date +%F-%H%M%S).dump"
  pg pg_dump --format=custom --no-owner --file=/trabajo/previo.dump || { app start api backup; error "No se pudo guardar una copia de los datos actuales. No cambió nada."; }
  sudo cp "$TRABAJO/previo.dump" "$(leer BACKUP_DIR)/$previo"
  if ! cargar_dump -c "DROP SCHEMA IF EXISTS hangfire CASCADE" -c "DROP SCHEMA public CASCADE" -c "CREATE SCHEMA public" -c "GRANT USAGE ON SCHEMA public TO PUBLIC"; then
    app start api backup
    error "El respaldo no se pudo cargar. Los datos quedaron como estaban."
  fi
  if [ -n "$claves" ]; then
    # Se suman a las claves actuales; el usuario de la API debe poder leerlas.
    # shellcheck disable=SC2016
    app run --rm --no-deps -T --user root -v "$claves:/origen:ro" --entrypoint sh api \
      -c 'cp /origen/*.xml /keys/ && chown -R "$APP_UID" /keys' || { app start api backup; error "Los datos se cargaron, pero no las claves. Repite la orden."; }
    # Los equipos suscritos que trae la base solo aceptan avisos firmados con la clave de su servidor.
    local push
    push=$(sudo sed -n "s/^NEXO_PUSH_KEY='\([A-Za-z0-9+/=]*\)'\$/\1/p" "$TRABAJO/paquete/.env" 2>/dev/null | tail -1) || push=''
    if [ -n "$push" ]; then fijar NEXO_PUSH_KEY "$push"; fi
  fi
  arrancar_app || error "Los datos se cargaron, pero la API no responde. Revisa: nexo.sh registros api"
  echo "Listo. Los datos anteriores quedaron en $(leer BACKUP_DIR)/$previo"
}

# Activa S3 solo si una prueba real de guardar, leer y borrar funciona. Las credenciales las da el rol de IAM del servidor.
fotos() {
  local bucket="${1:-}" region="${2:-}" actual salida
  actual=$(leer NEXO_S3_BUCKET)
  if [ -z "$bucket" ]; then
    [ -n "$actual" ] || { echo "Las fotos se guardan en la base. Para pasarlas a S3: nexo.sh fotos <bucket>"; return; }
    estado_fotos "$actual"
    return
  fi
  [[ "$bucket" =~ ^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$ ]] || error "El nombre del bucket no es válido: $bucket"
  region=${region:-$(leer NEXO_SERVER_REGION)}; region=${region:-us-east-1}
  [[ "$region" =~ ^[a-z0-9-]+$ ]] || error "La región no es válida: $region"
  # Las fotos ya guardadas solo se buscan en el bucket configurado.
  if [ -n "$actual" ] && [ "$actual" != "$bucket" ]; then error "Nexo ya guarda fotos en $actual. Cópialas primero al bucket nuevo y cambia NEXO_S3_BUCKET en .env."; fi
  local pase rol=''
  if pase=$(curl -fsS -m 2 -X PUT http://169.254.169.254/latest/api/token -H 'X-aws-ec2-metadata-token-ttl-seconds: 60' 2>/dev/null); then
    rol=$(curl -fsS -m 2 -H "X-aws-ec2-metadata-token: $pase" http://169.254.169.254/latest/meta-data/iam/security-credentials/ 2>/dev/null) || rol=''
    [ -n "$rol" ] || error "El servidor todavía no tiene un rol de IAM (paso 4 de docs/fotos-s3.md). No cambió nada."
    echo "Rol del servidor: $rol"
  fi
  echo "==> Probando el bucket $bucket ($region)"
  salida=$(app run --rm --no-deps -T -e "Files__Bucket=$bucket" -e "Files__Region=$region" api --probar-fotos 2>&1) || true
  if ! grep -q '^FOTOS-OK' <<<"$salida"; then
    grep '^FOTOS-ERROR' <<<"$salida" || tail -5 <<<"$salida"
    error "Nexo no pudo usar el bucket. Revisa «Si la prueba falla» en docs/fotos-s3.md. No cambió nada."
  fi
  fijar NEXO_S3_BUCKET "$bucket"; fijar NEXO_S3_REGION "$region"
  arrancar_app || error "La API no respondió. Revisa: nexo.sh registros api"
  echo "Listo. Las fotos nuevas van a S3 y las anteriores se están pasando. Para ver cuántas faltan: nexo.sh fotos"
}

estado_fotos() {
  crear_trabajo
  cargar_conexion
  echo "Bucket: $1"
  sql <<'SQL'
SELECT 'En S3: ' || sum(s3) || E'\nPor pasar: ' || sum(base) FROM (
  SELECT count(storage_key) s3, count(content) base FROM service_intake_images
  UNION ALL SELECT count(storage_key), count(content) FROM visit_attachments
  UNION ALL SELECT count(storage_key), count(contenido) FROM support_attachments
  UNION ALL SELECT count(photo_key), count(photo) FROM products
  UNION ALL SELECT count(profile_photo_key), count(profile_photo) FROM users) t;
SQL
}

# Cambia una variable de .env conservando las demás.
fijar() {
  local tmp
  tmp=$(mktemp "$RAIZ/.env.XXXXXX")
  CLAVE="$1" VALOR="$2" awk 'BEGIN {c = ENVIRON["CLAVE"]; q = "\047"} index($0, c "=") == 1 {print c "=" q ENVIRON["VALOR"] q; ok = 1; next} {print} END {if (!ok) print c "=" q ENVIRON["VALOR"] q}' "$ENV_FILE" > "$tmp"
  chmod 600 "$tmp"
  mv "$tmp" "$ENV_FILE"
}

cambiar_dominio() {
  local nuevo="${1:-}" anterior anteriores ip ip_dominio
  [[ "$nuevo" =~ ^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$ ]] || error "Uso: nexo.sh cambiar-dominio nexo.midominio.com   (en minúsculas y sin https://)"
  anterior=$(leer PUBLIC_HOST)
  [ "$nuevo" != "$anterior" ] || error "Nexo ya usa $nuevo."

  echo "==> Comprobando que $nuevo apunte a este servidor"
  ip=$(curl -fsS -m 10 https://checkip.amazonaws.com) || error "No se pudo averiguar la IP pública del servidor. No cambió nada."
  resolvectl flush-caches 2>/dev/null || true
  ip_dominio=$(getent ahostsv4 "$nuevo" | awk '{print $1}' | sort -u | paste -sd ' ') || true
  [ -n "$ip_dominio" ] || error "$nuevo todavía no existe en el DNS. Crea el registro A hacia $ip, espera unos minutos y repite. No cambió nada."
  [ "$ip_dominio" = "$ip" ] || error "$nuevo apunta a $ip_dominio y debe apuntar a $ip. En Cloudflare, la nube debe estar gris (Solo DNS). No cambió nada."

  crear_trabajo
  cp "$ENV_FILE" "$TRABAJO/env.anterior"
  # Lista separada por comas, sin el dominio nuevo por si se vuelve a uno que ya se usó.
  anteriores=$(printf '%s\n' "$anterior" "$(leer PUBLIC_HOST_ANTERIOR)" | tr -d ' ' | tr ',' '\n' | grep -vxF "$nuevo" | sed '/^$/d' | sort -u | paste -sd ',' | sed 's/,/, /g')
  echo "==> Cambiando de $anterior a $nuevo"
  fijar PUBLIC_HOST "$nuevo"
  fijar PUBLIC_HOST_ANTERIOR "$anteriores"
  if ! arrancar_app || ! esperar_https "$nuevo"; then
    app logs --tail 20 caddy
    cp "$TRABAJO/env.anterior" "$ENV_FILE"
    arrancar_app || true
    error "No se pudo activar $nuevo. Nexo sigue en https://$anterior"
  fi
  echo "Listo. Nexo está en https://$nuevo"
  echo "$anterior redirige a la dirección nueva. Hay que volver a iniciar sesión."
}

# Comprueba el certificado desde el propio servidor, sin depender del DNS.
esperar_https() {
  echo "Esperando el certificado HTTPS de $1..."
  for _ in $(seq 1 40); do
    if [ "$(curl -s -m 5 --resolve "$1:443:127.0.0.1" "https://$1/health" || true)" = Healthy ]; then return 0; fi
    sleep 3
  done
  return 1
}

mudar_bd() {
  local host puerto base usuario clave ssl ssl_api ca origen destino copia
  echo "Datos del PostgreSQL nuevo. Usa la conexión directa del proveedor, no la que pasa por un pooler."
  read -rp "Servidor: " host
  read -rp "Puerto [5432]: " puerto; puerto=${puerto:-5432}
  read -rp "Base de datos: " base
  read -rp "Usuario: " usuario
  read -rsp "Contraseña: " clave; echo
  read -rp "Cifrado (verify-full, require o disable) [verify-full]: " ssl; ssl=${ssl:-verify-full}
  ca=''
  case "$ssl" in
    verify-full) ssl_api=VerifyFull; ca=$CERTIFICADOS ;;
    require) ssl_api=Require ;;
    disable) ssl_api=Disable ;;
    *) error "Cifrado no válido: $ssl" ;;
  esac
  [[ "$host$puerto$base$usuario" != *[\'\"\;\ ]* && "$clave" != *[\'\"]* ]] || error "Los datos de conexión no pueden llevar comillas, y solo la contraseña admite espacios o punto y coma."

  crear_trabajo
  cargar_conexion
  [ "$host:$puerto/$base" != "$PGHOST:$PGPORT/$PGDATABASE" ] || error "Nexo ya usa esa base."
  origen=$(sql -c "SELECT current_setting('server_version_num')::int / 10000")

  usar_destino() { export PGHOST="$host" PGPORT="$puerto" PGDATABASE="$base" PGUSER="$usuario" PGPASSWORD="$clave" PGSSLMODE="$ssl" PGSSLROOTCERT="$ca"; }
  usar_destino
  echo "==> Revisando la base nueva"
  destino=$(sql -c "SELECT current_setting('server_version_num')::int / 10000") || error "No se pudo conectar a la base nueva. No cambió nada."
  [ "$destino" -ge "$origen" ] || error "La base nueva es PostgreSQL $destino y Nexo usa $origen. Pide la versión $origen o superior."
  [ "$destino" -le 18 ] || error "La base nueva es PostgreSQL $destino y las herramientas de respaldo son de la 18. Actualiza PG_IMAGE en nexo.sh y la imagen de backup antes de mudarla."
  [ "$(sql -c "SELECT count(*) FROM pg_tables WHERE schemaname IN ('public', 'hangfire')")" = 0 ] || error "La base nueva ya tiene tablas. Usa una vacía."
  # Las tablas de empresa fuerzan RLS también a su propietario; la API y pg_dump necesitan un rol que pueda saltarla.
  [ "$(sql -c "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user")" = t ] || error "El usuario $usuario necesita el permiso BYPASSRLS. Actívalo en el proveedor o elige otro."
  [ "$(sql -c "SELECT rolsuper OR rolcreaterole FROM pg_roles WHERE rolname = current_user")" = t ] || error "El usuario $usuario necesita el permiso CREATEROLE."

  echo "==> Deteniendo Nexo y copiando los datos"
  app stop api backup
  volver() { cp "$TRABAJO/env.anterior" "$ENV_FILE"; arrancar_app || true; error "$1 Nexo sigue con la base anterior, sin pérdida de datos."; }
  cp "$ENV_FILE" "$TRABAJO/env.anterior"
  cargar_conexion
  pg pg_dump --format=custom --no-owner --file=/trabajo/nexo.dump || volver "No se pudo copiar la base actual."
  contar_filas > "$TRABAJO/origen.txt" || volver "No se pudieron contar los datos actuales."
  usar_destino
  cargar_dump || volver "No se pudieron cargar los datos en la base nueva."
  contar_filas > "$TRABAJO/destino.txt" || volver "No se pudieron contar los datos copiados."
  if [ ! -s "$TRABAJO/origen.txt" ] || ! cmp -s "$TRABAJO/origen.txt" "$TRABAJO/destino.txt"; then volver "La copia no coincide con el original."; fi
  echo "    $(wc -l < "$TRABAJO/origen.txt") tablas copiadas, con el mismo número de filas."

  echo "==> Conectando Nexo a la base nueva"
  fijar NEXO_DB_HOST "$host"; fijar NEXO_DB_PORT "$puerto"; fijar NEXO_DB_NAME "$base"; fijar NEXO_DB_USER "$usuario"
  fijar NEXO_DB_PASSWORD "$clave"; fijar NEXO_DB_SSL "$ssl"; fijar NEXO_DB_SSL_API "$ssl_api"; fijar NEXO_DB_SSL_CA "$ca"
  arrancar_app || volver "Nexo no arrancó con la base nueva."
  copia="$RAIZ/.env.antes-de-mudar-$(date +%F-%H%M%S)"
  cp "$TRABAJO/env.anterior" "$copia"
  chmod 600 "$copia"
  echo "Mudanza terminada. La base anterior quedó intacta y su configuración está en $copia."
}

[ -f "$ENV_FILE" ] || [ $# -eq 0 ] || error "Falta $ENV_FILE. Ejecuta primero instalar.sh."
case "${1:-}" in
  iniciar) iniciar ;;
  estado) estado ;;
  registros) app logs -f --tail 100 "${@:2}" ;;
  crear-admin) crear_admin ;;
  respaldar) respaldar ;;
  empaquetar) empaquetar ;;
  autorizar-aviso) autorizar_aviso "${2:-}" ;;
  quitar-redes) quitar_redes ;;
  restaurar) restaurar "${2:-}" ;;
  cambiar-dominio) cambiar_dominio "${2:-}" ;;
  fotos) fotos "${2:-}" "${3:-}" ;;
  mudar-bd) mudar_bd ;;
  *) ayuda ;;
esac
