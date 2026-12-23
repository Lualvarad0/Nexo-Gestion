# Primer ingreso del cliente · QA 8081

Maqueta: `docs/maquetas/maqueta-primer-ingreso.html`. Rama `primer-ingreso`, creada desde `auditoria-tablero`.

- [x] I1 Correo de invitación
- [x] I2 Apertura del enlace y estados
- [ ] I3 Paso 1 · Tu cuenta
- [ ] I4 Paso 2 · Tu empresa
- [ ] I5 Paso 3 · Avisos
- [ ] I6 Primeros pasos, recordatorios y auditoría
- [ ] I7 Pruebas y capturas

## Lo que ya existía y se reutiliza

- La entidad `Invitation` ya guardaba solo el hash del enlace, vencía a los 7 días, era de un solo uso y reenviarla anulaba la anterior. No cambia.
- Había tres correos de invitación distintos: propietario, colaborador invitado por su empresa y colaborador invitado desde la plataforma.

## I1 · Correo

- `InvitationEmail` arma ahora los tres correos y `InvitationTemplate` los dibuja con el diseño de la maqueta: tablas, estilos en línea y texto plano.
- El enlace pasa de `/invitacion/…` a `/activar/…`. Los enlaces ya enviados siguen funcionando.
- El correo del propietario muestra el plan y su cupo. El del colaborador muestra su rol y sus sucursales en lugar del plan.
- Las respuestas van a la dirección de soporte (`App__SupportEmail`, por defecto `soporte@nexogestion.app`).

## I2 · Abrir el enlace

- `/activar/{token}` consulta el estado del enlace: sirve, venció, ya se usó, se reemplazó por otro o no se reconoce. Solo cuando sirve se envían datos de la invitación al navegador.
- «Pedir un enlace nuevo» responde siempre lo mismo y tarda lo mismo, exista o no la invitación: el trabajo se hace después de responder. Con un enlace que no se reconoce se pide el correo.
- La solicitud aparece en «Requiere atención» del superadministrador hasta que se reenvía la invitación, y llega por correo a quien invitó. Se avisa una vez cada 24 horas.
- Abrir, pedir y aceptar comparten un límite de 10 intentos por minuto y por IP (`RateLimiting__ActivationPerMinute`).
- El token ya no viaja en la dirección de la API ni queda en el registro de nginx.
- `InvitationHandlers.cs` recibe la lógica de invitaciones que estaba en `AuthHandlers.cs`. Migración `ActivationLinks`: dos fechas en `invitations`.
