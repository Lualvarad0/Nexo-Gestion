#!/bin/sh
# Respaldo diario de PostgreSQL para el perfil público (docker-compose.public.yml).
# Crea un archivo por día en /backups (nexo-AAAA-MM-DD.dump, formato custom de pg_dump) y conserva los últimos BACKUP_KEEP.
# Si la PC estaba apagada a la hora del respaldo, se hace en cuanto vuelve a encender.
# Uso manual dentro del contenedor: sh /usr/local/bin/pg-backup.sh ahora
set -eu

DIR=/backups
HOUR="${BACKUP_HOUR:-2}"
KEEP="${BACKUP_KEEP:-7}"
mkdir -p "$DIR"

log() { echo "$(date '+%Y-%m-%d %H:%M:%S') $*"; }

# Deja constancia en la auditoría. Si no se puede (por ejemplo, la base aún no se migró), el respaldo sigue siendo válido.
audit() {
  psql -q -v ON_ERROR_STOP=1 -v action="$1" -v text="$2" -v object="$3" -v result="$4" -v sensitive="$5" >/dev/null 2>&1 <<'SQL' || log "Aviso: el respaldo no se pudo anotar en la auditoría."
INSERT INTO audit_logs (id, scope, category, occurred_at, user_name, action, description, object_name, result, sensitive, automatic)
VALUES (gen_random_uuid(), 'Platform', 'System', now(), 'Script de respaldo', :'action', :'text', :'object', :'result', :'sensitive'::boolean, true);
SQL
}

backup() {
  day=$(date +%F)
  target="$DIR/nexo-$day.dump"
  tmp="$DIR/.nexo-$day.dump.partial"
  if pg_dump --format=custom --no-owner --file="$tmp"; then
    mv -f "$tmp" "$target"
    size=$(du -h "$target" | cut -f1)
    log "Respaldo creado: $(basename "$target") ($size)"
    audit backup.created "Creó la copia de seguridad $(basename "$target") ($size)" "copia de seguridad del $day" Correcto false
  else
    rm -f "$tmp"
    log "ERROR: pg_dump falló; se reintentará en 10 minutos." >&2
    audit backup.failed "La copia de seguridad del $day falló" "copia de seguridad del $day" Falló true
    return 1
  fi
  # Rotación: los nombres llevan la fecha, así que el orden alfabético inverso deja primero los más recientes.
  ls -1 "$DIR"/nexo-*.dump 2>/dev/null | sort -r | tail -n +"$((KEEP + 1))" | while read -r old; do
    rm -f "$old"
    log "Respaldo antiguo eliminado: $(basename "$old")"
  done
}

if [ "${1:-}" = "ahora" ]; then
  backup
  exit $?
fi

until pg_isready -q; do sleep 5; done
log "Respaldos diarios a partir de las ${HOUR}:00 (zona ${TZ:-UTC}); se conservan ${KEEP}."
while true; do
  if [ ! -f "$DIR/nexo-$(date +%F).dump" ] && [ "$(date +%-H)" -ge "$HOUR" ]; then
    backup || true
  fi
  sleep 600
done
