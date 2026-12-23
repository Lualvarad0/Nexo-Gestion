# Modo soporte del superadministrador · QA 8081

Maqueta: `docs/maquetas/maqueta-modo-soporte.html`. Se reutiliza el acceso de soporte de empresas E6.

- [x] S1 Diagnóstico
- [ ] S2 Dos sesiones separadas
- [ ] S3 Franja fija y borde violeta
- [ ] S4 Volver a Plataforma y Cerrar sesión
- [ ] S5 Vencimiento
- [ ] S6 Solo lectura y una sola sesión abierta
- [ ] S7 Auditoría y aviso al propietario
- [ ] S8 Pruebas y capturas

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
