# Auditoría del superadministrador · QA 8081

- [x] A1 Causa de los 0 registros y corrección
- [x] A2 Modelo y migración
- [x] A3 Registro inalterable y verificación
- [ ] A4 Eventos registrados
- [ ] A5 API
- [ ] A6 Tablero
- [ ] A7 Personalizar
- [ ] A8 Estados vacíos
- [ ] A9 Móvil
- [ ] A10 Pruebas y capturas

## A1 · Causa

- El guardado funcionaba. El inicio de sesión (correcto o fallido) y el alta del superadministrador con `--bootstrap-only` no escribían en la auditoría. La configuración que cambia el propietario tampoco, porque `Company` no es una entidad de inquilino y el interceptor solo registraba esas.
- Los cambios de empresa hechos desde la plataforma sí se registraban. En una instalación nueva, con solo el alta y el inicio de sesión, el resultado era 0.
- Ahora los tres casos dejan registro. Lo ocurrido antes no se puede reconstruir.
- Del correo escrito en un intento fallido solo se guarda lo que tiene forma de correo, por si alguien escribe ahí su contraseña.

## A2 · Modelo

- `audit_logs` guarda además objeto, motivo, resultado, IP, dispositivo, sensible, automática y el grupo de intentos fallidos. La IP y el dispositivo se completan al guardar, así que ningún módulo puede olvidarlos.
- `AuditSecrets` enmascara campos secretos, «contraseña: …», tokens y claves antes de guardar, venga de donde venga el registro.
- La migración completa los registros anteriores: motivo (tomado de la descripción), empresa, sensible y automática.

## A3 · Registro inalterable

- La base rechaza `UPDATE`, `DELETE` y `TRUNCATE` en `audit_logs`, `audit_seals` y `audit_checks`, incluso con el rol propietario. Solo se puede quitar lo que tiene más de dos años.
- Cada registro se sella al confirmar la transacción con una huella sha256 que incluye la del anterior (`audit_seals`).
- `audit_verify()` detecta registros modificados, borrados, insertados sin sello, faltantes al final y una cadena recalculada. Corre a las 03:00 (hora de Ecuador) y con «Verificar ahora»; cada resultado queda en `audit_checks`.
- La limpieza de dos años corre solo si la cadena está intacta y guarda la última huella borrada para que la cadena siga siendo verificable.
- El borrado de empresas de prueba ya no modifica sus registros de auditoría.
- Límite: quien administre el servidor de PostgreSQL puede apagar los triggers. La verificación delata el cambio, pero no lo impide.
