# Modo soporte del superadministrador · QA 8081

Maqueta: `docs/maquetas/maqueta-modo-soporte.html`. Se reutiliza el acceso de soporte de empresas E6.

- [x] S1 Diagnóstico
- [x] S2 Dos sesiones separadas
- [x] S3 Franja fija y borde violeta
- [x] S4 Volver a Plataforma y Cerrar sesión
- [x] S5 Vencimiento
- [x] S6 Solo lectura y una sola sesión abierta
- [x] S7 Auditoría y aviso al propietario
- [x] S8 Pruebas y capturas

## S1 · Diagnóstico

### Cómo se guarda hoy

| Dato | Dónde | Plataforma | Soporte |
|---|---|---|---|
| Token de acceso (15 min) | Memoria de la pestaña (`AuthStore`) | Uno | Reemplaza al de Plataforma |
| Token de renovación | Cookie `nexo_refresh` (HttpOnly, ruta `/api/v1/auth`) | 14 días | La misma cookie, reemplazada; vence con el acceso |
| Sesión | Tabla `user_sessions` | Una fila | Otra fila, con `support_grant_id` |
| Motivo, ticket, modo y vencimiento | Tabla `support_access_grants` | No aplica | Una fila |

No se guarda ninguna sesión en `localStorage` ni en `sessionStorage`.

### Por qué se pierde la de superadministrador

1. Al entrar, el servidor revoca la sesión de Plataforma (`StartSupportAccessHandler`, motivo `support_started`).
2. La respuesta reemplaza la cookie `nexo_refresh`: en el navegador ya no queda nada de la sesión anterior.
3. Solo «Salir» de la barra crea una sesión nueva de Plataforma. «Cerrar sesión» y el vencimiento terminan sin ninguna sesión.
4. Mientras dura el soporte, abrir `/plataforma` o `/ingresar` recupera la sesión de soporte y devuelve a `/app/inicio`.

Comprobado con un cliente web con cookies contra la API y una base desechable:

| Paso | Resultado |
|---|---|
| Token de superadministrador después de entrar | 401 |
| Recuperar sesión como lo hace `/plataforma` al recargar | 200, pero con la sesión de soporte en TecnoSur |
| «Salir» y recuperar sesión | 200 |
| «Cerrar sesión» y recuperar sesión | 401 |
| Dejar vencer y recuperar sesión | 401 |

### Por qué no se nota que es el superadministrador

La barra existe, pero es una línea clara que dice «Estás como soporte en …», el tiempo y «Solo lectura». No dice «superadministrador», ni el motivo, ni el ticket. La salida se llama «Salir».

### En qué versión ocurre

En `main` y en `auditoria-tablero`: el código que revoca la sesión y reemplaza la cookie es el mismo. `auditoria-tablero` añadió «Ampliar» y el cierre auditado, pero no cambió esto.

### Otro fallo encontrado

Desde un ticket, la bandeja pide un acceso de 15 minutos y la API solo acepta 30, 60 o 120, así que ese acceso siempre se rechaza. Se corrige en S2 con la duración fija de 60 minutos.

## Lista de lo hecho

- S2: el soporte usa su propia cookie (`nexo_support`) y su propio token, con empresa, motivo, ticket, solo lectura, inicio y vencimiento a 60 minutos. La sesión de Plataforma se conserva.
- S3: franja fija y borde violeta en toda la app de la empresa, también al recargar y en otras pestañas. El tiempo pasa a amarillo en los últimos 5 minutos.
- S4: «Volver a Plataforma» y «Cerrar sesión» muestran duración, consultas y cambios, cierran el acceso en el servidor y llevan al panel sin pedir contraseña.
- S5: al vencer, la app regresa sola a Plataforma con el aviso. Si la sesión de superadministrador también venció, pide entrar una vez.
- S6: el servidor responde 403 a las escrituras hechas con el token de soporte, salvo ampliar y cerrar. Los botones que guardan dicen «Modo solo lectura». Solo puede haber un acceso abierto por superadministrador.
- S7: entrar, ampliar, salir y vencer quedan en Auditoría con motivo y duración. El propietario recibe un correo y un aviso en la app cuando soporte entra y cuando sale.
- S8: `Front/e2e/soporte.spec.ts` cubre los recorridos pedidos y pasa completa en 8081 (24/12/2026). Capturas en `docs/capturas/soporte/`.

## Decisiones

- Soporte es siempre de solo lectura; se quitó la entrada con edición.
- La duración, la ampliación y el máximo se leen de la sección `Support` de la configuración (60, 15 y 240 minutos).
- El código de la página no puede leer ninguna de las dos cookies, pero al ser del mismo sitio el navegador envía ambas a `/api/v1/auth`.
- Si se sale con «Atrás» del navegador, el acceso sigue abierto y Plataforma ofrece volver a él.
- Los botones se reconocen por su texto (Guardar, Registrar, Crear, Enviar…). Un botón con otro nombre puede verse activo, pero el servidor rechaza el cambio.
- Migración: `20261224030014_SeparateSupportSessions` (dos columnas, un índice único, cierre de accesos antiguos abiertos y la plantilla de correo `support-ended`).
- La rama `soporte-combinado` une este trabajo con el tablero de `soporte-tablero`.
- En 8081 está `soporte-combinado`. La copia previa de la base es `.git/respaldos/nexo-8081-antes-modo-soporte.dump` y las imágenes anteriores tienen la etiqueta `antes-soporte-combinado`.
- Cinco pruebas de la API fallan igual antes de este cambio: una de `FieldVisitsTests`, tres de `InventarioTests` y una de `InventoryTests`.
