#!/usr/bin/env bash
# Primera instalación de Nexo en un servidor Ubuntu de Oracle Cloud. Se puede repetir sin perder datos ni claves.
# Uso: bash instalar.sh mi-nexo.duckdns.org
set -euo pipefail

HOST_PUBLICO="${1:-}"
[[ "$HOST_PUBLICO" =~ ^([a-z0-9]([a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$ ]] ||
  { echo "Uso: bash instalar.sh mi-nexo.duckdns.org   (en minúsculas y sin https://)"; exit 1; }

APP=$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)
RAIZ=$(dirname "$APP")
ENV_FILE="$RAIZ/.env"

if ! command -v docker >/dev/null; then
  echo "==> Instalando Docker"
  . /etc/os-release
  [ "$ID" = ubuntu ] || { echo "Este instalador es para Ubuntu y el servidor usa $ID."; exit 1; }
  sudo apt-get update -q
  sudo apt-get install -yq ca-certificates curl
  sudo install -m 0755 -d /etc/apt/keyrings
  sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  sudo chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $VERSION_CODENAME stable" |
    sudo tee /etc/apt/sources.list.d/docker.list >/dev/null
  sudo apt-get update -q
  sudo apt-get install -yq docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
  sudo systemctl enable --now docker
fi

mkdir -p "$RAIZ/backups" "$RAIZ/salida"
chmod 700 "$RAIZ/backups" "$RAIZ/salida"

if [ -f "$ENV_FILE" ]; then
  echo "==> Se conserva la configuración de $ENV_FILE"
else
  echo "==> Creando $ENV_FILE con claves nuevas"
  clave=$(openssl rand -hex 32)
  umask 077
  cat > "$ENV_FILE" <<EOF
# Configuración de Nexo en este servidor. Contiene secretos: no la compartas.
PUBLIC_HOST='$HOST_PUBLICO'

# Base de datos que usa la aplicación. No edites esto a mano para mudarla: usa nexo.sh mudar-bd.
NEXO_DB_HOST='nexo-db'
NEXO_DB_PORT='5432'
NEXO_DB_NAME='nexo'
NEXO_DB_USER='nexo_owner'
NEXO_DB_PASSWORD='$clave'
NEXO_DB_SSL='disable'
NEXO_DB_SSL_API='Disable'
NEXO_DB_SSL_CA=''
NEXO_APP_DB_PASSWORD='$(openssl rand -hex 32)'

# Clave de la base instalada en este servidor.
POSTGRES_PASSWORD='$clave'

JWT_SIGNING_KEY='$(openssl rand -hex 48)'
EVOLUTION_API_KEY='$(openssl rand -hex 32)'
EVOLUTION_DB_PASSWORD='$(openssl rand -hex 32)'

BACKUP_DIR='$RAIZ/backups'
BACKUP_HOUR='2'
BACKUP_TZ='America/Guayaquil'

# Correo real. Sin EMAIL_HOST los correos quedan en la bandeja de prueba y no llegan a nadie.
# Oracle bloquea el puerto 25 de salida: usa 587 con EMAIL_SECURITY=StartTls.
EMAIL_HOST=
EMAIL_PORT=
EMAIL_SECURITY=
EMAIL_USER=
EMAIL_PASSWORD=
EMAIL_FROM=
EOF
fi

bash "$APP/deploy/oracle/nexo.sh" iniciar
echo
echo "Listo. Crea tu cuenta con: bash $APP/deploy/oracle/nexo.sh crear-admin"
