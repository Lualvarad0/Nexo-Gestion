# Auditoría del superadministrador · QA 8081

- [x] A1 Causa de los 0 registros y corrección
- [x] A2 Modelo y migración
- [x] A3 Registro inalterable y verificación
- [x] A4 Eventos registrados
- [x] A5 API
- [x] A6 Tablero
- [x] A7 Personalizar
- [x] A8 Estados vacíos
- [x] A9 Móvil
- [x] A10 Pruebas y capturas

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

## A4 · Qué se registra

- Sesiones: inicio correcto, fallido (los seguidos de una misma IP, con menos de 15 minutos entre ellos, comparten grupo), cuenta bloqueada, IP frenada por el límite de intentos y dispositivo nuevo.
- Soporte: entrar, ampliar y salir, con motivo y duración. Ampliar es nuevo: suma 30 min, 1 h o 2 h, con un máximo de 4 horas por acceso. Reutiliza el modo de solo lectura que ya existía. Cerrar sesión dentro de una empresa también cierra el acceso.
- Empresas: crear, editar (solo si algo cambió), cambiar de plan con antes y después, suspender y reactivar con motivo obligatorio (la API ya no acepta reactivar sin motivo), archivar, módulos y cupos.
- Personas: invitar, reenviar, cambio de rol, permisos, acceso y restablecer contraseña (nunca el valor).
- Sistema: despliegues, copias de seguridad (correctas y fallidas), tareas pedidas a mano y verificaciones.

## A5 · API (`/api/plataforma/auditoria`, solo superadministrador)

| Ruta | Qué hace |
|---|---|
| `GET /` | Lista de 50 con `texto`, `desde`, `hasta`, `persona`, `empresa`, `categoria`, `sensibles`, `ocultarAutomaticas` y `cursor`. La primera página trae los conteos por categoría. |
| `GET /{id}` | Detalle con antes y después, y huella comprobada en el momento. |
| `GET /resumen?dias=1\|7\|30\|90` | Indicadores con serie de 7 días, actividad (por horas si es «Hoy»), categorías, personas, seguridad y sesiones de soporte. |
| `GET /opciones` | Personas y empresas para los filtros. |
| `GET /exportar` | CSV con los mismos filtros (hasta 50.000 filas). La exportación queda registrada. |
| `POST /verificar` | Verifica la cadena en el momento. |
| `POST /soporte/{id}/cerrar` | Cierra un acceso de soporte abierto y su sesión. |

- El tablero muestra acciones de la plataforma y de seguridad. Los cambios operativos de cada empresa (órdenes, ventas) siguen en `audit_logs`, pero no salen aquí.

## A6 · Tablero

- `features/platform/audit/`: `audit-page` (tablero), `audit-history` (historial con filtros, también dentro de la ficha de cada empresa) y `audit-detail` (panel lateral). Reemplazan a la página anterior.
- Los indicadores y «Por tipo de acción» filtran el historial y bajan hasta él. El periodo (hoy, 7, 30 o 90 días) manda sobre todo el tablero.
- El tablero se refresca cada minuto. El contador de soporte usa la hora del servidor.
- «Cerrar sesión» del aviso pide confirmación y corta el acceso en el momento.

## A7 · Personalizar

- Tabla nueva `user_dashboard_layouts` (usuario + panel, disposición en `jsonb`), con su migración `UserDashboardLayouts`. No existía antes.
- `GET`, `PUT` y `DELETE /api/perfil/tableros/auditoria`: cada persona solo ve y cambia la suya. La API rechaza bloques o anchos que no existen.
- Se arrastra con el asa de cada bloque. También hay botones «mover antes» y «mover después» para quien usa teclado.
- Cada cambio se guarda al momento; «Restaurar» vuelve al diseño original y «Listo» cierra el modo.

## A8 · Estados vacíos

- «Nada coincide con los filtros», con «quita los filtros», cuando hay registros pero ninguno cumple.
- «Todavía no hay ningún registro», como aviso, solo cuando el registro está realmente vacío.
- La ventanita «Sin registros» salía del atributo `title` de `nx-empty`, que el navegador muestra al pasar el mouse. Se quitó en el componente, así que desaparece en toda la aplicación.
- El historial también filtra por fechas (desde y hasta), para llegar más atrás de 90 días.

## A9 · Teléfono (390×844)

- Un bloque por fila, indicadores de dos en dos y sin desplazamiento horizontal (medido en el tablero, al personalizar y en el detalle).
- Las categorías se deslizan en su propia fila.
- La línea de tiempo de soporte pasa a una tarjeta por sesión, con hora de inicio y fin.
- Al personalizar no se ofrecen anchos, porque en el teléfono todo ocupa el ancho completo.

## A10 · Pruebas y lista de lo hecho

- No se puede editar, borrar ni vaciar el registro, ni siquiera con el usuario dueño de la base: 6 casos.
- La verificación detecta 4 tipos de alteración: motivo cambiado, registro borrado, borrado con su huella y recorte del final.
- Secretos: 15 casos de enmascarado, y el inicio de sesión no guarda la contraseña.
- API: páginas de 50, filtros, conteos, detalle, CSV, resumen, permisos y cierre de soporte. Disposición: guardar, validar, restaurar y que cada usuario tenga la suya.
- Navegador (`e2e/auditoria.spec.ts`): filtros desde los indicadores, detalle, estados vacíos, arrastrar y restaurar, y teléfono sin desplazamiento horizontal. La prueba de soporte ahora cubre también «Ampliar».
- Migraciones: aplicadas, revertidas y vueltas a aplicar sobre una copia de la base de 8081. Los 154 registros se conservaron y la cadena quedó íntegra.
- Capturas en `docs/capturas/auditoria/`.

### Fallos que ya estaban y no se tocaron

- Servidor: 4 pruebas de inventario (`InventarioTests` × 3 e `InventoryTests.Service_parts_are_taken_from_stock`) fallan igual en `main`. Otras fallan según el orden al compartir base de datos; solas pasan.
- Navegador: se corrieron las 94 pruebas de `main` contra `main` y contra esta rama, cada una en un entorno desechable recién sembrado, y otra vez con los datos ya usados.
  - 32 fallan en las dos versiones, en limpio y con datos usados: `platform-team` (5), `ventas` (4), `inventario-materiales`, `profile-settings-search`, `superadmin` y `tecnico` (3 cada una), `inventario-taller`, `visitas` y `responsive` (2 cada una), `actualizacion`, `confirm-dialog`, `field-visits`, `inventario` e `invitacion` (1 cada una). Con las pruebas de esta rama ya pasan dos: la de `actualizacion` y la de soporte de `superadmin`.
  - Solo en esta rama falla la versión vieja de «invitaciones usa tarjetas e historial…», porque busca la pantalla de historial anterior. La versión actualizada pasa.
  - `service-board` («tablero, lista e historial») es inestable en las dos versiones: recién sembradas pasó 4 de 8 en `main` y 3 de 8 en esta rama. `on-site-wizard` («elegir otra hora a 1920px») falló una vez en `main` y pasó al repetirla.
