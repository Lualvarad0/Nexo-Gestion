# Primer ingreso y correos · QA 8081

Maquetas: `docs/maquetas/maqueta-primer-ingreso.html` y `docs/maquetas/maqueta-correos-mensajes.html`. Rama `primer-ingreso`, creada desde `auditoria-tablero`.

- [x] I1 Correo de invitación
- [x] I2 Página `/activar/{token}` en 3 pasos
- [x] I3 Preferencias de avisos
- [x] I4 Primeros pasos, también para colaboradores
- [x] I5 Recordatorios y auditoría
- [x] I6 Plantillas con versiones y los 10 textos originales
- [x] I7 Editor
- [x] I8 Render seguro con un solo motor
- [x] I9 Prueba, versiones, métricas y aviso de Mailpit
- [x] I10 Pruebas y capturas

La primera entrega usaba otra numeración (I1–I7). Sus commits conservan el número antiguo: abrir el enlace, cuenta y empresa son ahora I2; avisos es I3; primeros pasos, recordatorios y auditoría son I4 e I5. I1, I5 e I8 comparten un commit de esta entrega porque el motor reemplaza el código de los correos y de los recordatorios a la vez. I9 tiene un commit para el servidor y comparte con I7 el de la pantalla.

## Lo que ya existía y se reutiliza

- La entidad `Invitation` ya guardaba solo el hash del enlace, vencía a los 7 días, era de un solo uso y reenviarla anulaba la anterior. No cambia.
- Había tres correos de invitación distintos: propietario, colaborador invitado por su empresa y colaborador invitado desde la plataforma.

## I1 · Correo de invitación

- `InvitationEmail` arma ahora los tres correos y `TemplateLayout` los dibuja con el diseño de la maqueta: tablas, estilos en línea y texto plano.
- El enlace pasa de `/invitacion/…` a `/activar/…`. Los enlaces ya enviados siguen funcionando.
- El correo del propietario muestra el plan y su cupo. El del colaborador muestra su rol y sus sucursales en lugar del plan.
- Las respuestas van a la dirección de soporte (`App__SupportEmail`, por defecto `soporte@nexogestion.app`).
- El asunto, los textos, el cuadro de datos y los días que dura el enlace (3, 7 o 14; 7 por defecto) salen de la plantilla guardada en Correos y mensajes.

## I2 · Activación

- `/activar/{token}` consulta el estado del enlace: sirve, venció, ya se usó, se reemplazó por otro o no se reconoce. Solo cuando sirve se envían datos de la invitación al navegador.
- «Pedir un enlace nuevo» responde siempre lo mismo y tarda lo mismo, exista o no la invitación: el trabajo se hace después de responder. Con un enlace que no se reconoce se pide el correo.
- La solicitud aparece en «Requiere atención» del superadministrador hasta que se reenvía la invitación, y llega por correo a quien invitó. Se avisa una vez cada 24 horas.
- Abrir, pedir y aceptar comparten un límite de 10 intentos por minuto y por IP (`RateLimiting__ActivationPerMinute`).
- El token ya no viaja en la dirección de la API ni queda en el registro de nginx.
- `InvitationHandlers.cs` recibe la lógica de invitaciones que estaba en `AuthHandlers.cs`. Migración `ActivationLinks`: dos fechas en `invitations`.
- La contraseña de una cuenta nueva exige ahora también un símbolo, igual que al cambiarla en Mi perfil. La regla está en un solo sitio (`PasswordRules`).
- Quien ya tiene cuenta en Nexo ve solo su correo y su contraseña actual, aunque sea anterior a la regla del símbolo.
- El celular se guarda como `+593…` sin verificar. Verificarlo sigue siendo el paso de Mi perfil.
- La sesión se crea con el mismo código que el inicio de sesión: no cambian las cookies ni la duración.
- Una empresa suspendida o archivada rechaza la activación antes de crear la cuenta. Antes la creaba y luego fallaba.
- Migración `UserTermsAccepted`: fecha en que la persona aceptó los términos.
- **Por decidir:** no existían términos ni política de privacidad. `/terminos` y `/privacidad` tienen un texto base breve que debe revisar un abogado antes de publicarse.
- La maqueta dice que el celular sirve para recuperar la cuenta y que el correo se cambia en Mi perfil. Ninguna de las dos cosas existe, así que esos textos no se muestran.
- `/bienvenida/empresa` solo la abre el propietario. El servidor también la niega a cualquier otro rol y al modo soporte.
- Usa la misma escritura, el mismo RUC y el mismo recorte de logo que Configuración → Empresa. Aquí el archivo puede pesar 2 MB (nginx admite 4 MB solo en esa ruta porque viaja en base64); se guarda reducido a 400 px.
- «Completar después» sustituye al «Atrás» de la maqueta: la cuenta ya está creada y el enlace ya se usó, así que no hay paso al que volver.
- El tamaño del recibo es nuevo como ajuste de la empresa: sale elegido en Recepción y se cambia en Configuración → Documentos. El comprobante PDF admite ahora también A4.
- Tipo de negocio usa los tipos que ya existen en la plataforma.

## I3 · Preferencias de avisos

- `/bienvenida/avisos` y Mi perfil → Notificaciones usan el mismo editor y la misma API (`/profile/avisos`). Migración `AlertPreferences`: tabla `user_alert_preferences`, una fila por persona.
- Quien ya usaba Nexo y no guarda nada recibe lo mismo que hoy, incluido el resumen de las 8:00. Al guardar, el resumen pasa a las 18:00.
- Los avisos por correo de órdenes atrasadas, decisiones y stock no existían. Una tarea de Hangfire los agrupa cada hora, de 8:00 a 20:00, en un solo correo y no los repite. El stock se avisa una vez al día.
- El correo de avisos no se usa hasta abrir su enlace (48 horas, un solo uso). El correo de acceso y los avisos de seguridad no cambian.
- «Plan y facturación» avisa cuando el cupo de usuarios llega al 80 %. Nexo todavía no tiene pagos ni vencimientos del plan, así que no hay nada más que avisar.
- WhatsApp repite lo que se marque en Correo y solo a un celular verificado, desde el número que conectó la empresa.
- Un técnico ve solo órdenes atrasadas y resumen: lo demás es de quien dirige la empresa.
- Se quitó «Resumen del día» de la tabla anterior de Mi perfil porque ahora está en la nueva.
- El código de Web Push salió de la campana a `core/push-device.ts` para compartirlo.

## I4 · Primeros pasos

- La lista solo aparece en las empresas que se activen desde ahora (tabla `company_onboarding` con aislamiento por empresa, migración `CompanyOnboarding`). Las que ya usan Nexo no la ven.
- Las tareas se calculan con los datos: equipo invitado, primera orden y WhatsApp conectado. Empresa y documentos se dan por hechos al guardar su pantalla. No se pueden marcar a mano.
- Si la empresa no usa servicio técnico, la última tarea es la primera venta.
- «Ocultar por ahora» la deja en Ayuda y soporte → Primeros pasos, desde donde se puede volver a mostrar. El saludo «¡Listo…!» se ve el primer día.
- Los colaboradores ven una lista de 2 o 3 tareas: cuenta, elegir avisos y la primera tarea de su rol (orden, venta, movimiento de inventario o visita). Si su empresa no usa ese módulo, la tarea no aparece. Migración `MemberFirstSteps`: tres fechas en `company_memberships`.
- Solo la ven quienes activen su cuenta desde ahora.

## I5 · Recordatorios y auditoría

- Los recordatorios salen a los 3 días y un día antes de vencer, de 8:00 a 20:00, para propietarios y colaboradores. Como solo se guarda el hash del enlace, cada recordatorio lleva uno propio de la misma invitación: vencen, se usan y se anulan juntos.
- Al desplegar, las invitaciones pendientes con más de 3 días recibirán su recordatorio en la primera hora.
- **Error corregido:** las invitaciones vencidas desaparecían de «Requiere atención» cuando la tarea de las 6:00 las marcaba como vencidas. Ahora se quedan hasta reenviarlas o archivar la empresa.
- Auditoría: envío y activación ya se registraban. Se suman apertura, solicitud de enlace nuevo y recordatorio.
- Los recordatorios y el aviso al vencer se encienden o apagan en cada plantilla.

## I6 · Plantillas

- Migración `EmailTemplates`: `email_template_versions` (cada guardado añade una versión, nunca se sobrescribe) y `email_deliveries` (envíos para las métricas, sin guardar el destinatario). Solo las usa la plataforma: el usuario de base de datos de las empresas no tiene permiso sobre ellas.
- Los 10 textos de la maqueta quedan como versión 1.
- También salen ahora de su plantilla los correos de soporte, suspensión, confirmación del correo de avisos y resumen del día. Son nuevos el de cuenta reactivada y el de bienvenida, que llega solo al propietario.
- «Restablecer contraseña» se puede editar, pero todavía no se envía: Nexo no tiene recuperación de contraseña por correo.
- El aviso de soporte dice el permiso real con `{{acceso}}` en lugar de «solo lectura», porque el acceso también puede ser con edición. Se envía al entrar; el aviso al salir corresponde al trabajo de modo soporte.

## I7 · Editor

- Sistema → «Correos y mensajes» (`/plataforma/correos`), solo para la plataforma.
- La vista previa la dibuja el servidor con el mismo motor del correo y se muestra en un marco que no puede ejecutar código.
- Pregunta antes de cambiar de plantilla, salir o cerrar la pestaña con cambios sin guardar.
- «Remitente y servidor» es de consulta: el servidor de correo se configura con las variables `EMAIL_*` para que su clave no pase por el navegador ni por la base de datos.

## I8 · Render seguro

- `EmailTemplateEngine` compone la vista previa, la prueba y el correo real. Todo dato y todo texto se escapa; el HTML escrito en una plantilla se ve como texto.
- Cada plantilla acepta solo sus variables. El servidor rechaza al guardar un dato desconocido, un correo sin botón o un remitente inválido, aunque la petición no venga del editor.

## I9 · Prueba, versiones y métricas

- La prueba lleva «[Prueba]» en el asunto y enlaces a `/activar/enlace-de-prueba`, que no activa nada. No cuenta en las métricas.
- Guardar, restaurar y enviar una prueba quedan en Auditoría. Si dos personas editan a la vez, la segunda recibe un aviso en lugar de pisar a la primera.
- Métricas de 30 días, desde este despliegue. «Entregados» son los que aceptó el servidor de correo, no los que llegaron a la bandeja. «Abiertos» usa una imagen invisible y es aproximado. «Clic» cuenta el botón cuando abre Nexo. La política de privacidad lo menciona.
- Con Mailpit en Producción aparece el aviso ámbar «Los correos no están saliendo». En los demás entornos el aviso es azul.

## I10 · Pruebas

- API (`ActivationTests`, `OnboardingTests`, `AlertPreferencesTests`, `FirstStepsTests`): enlace vencido, usado, falso y reemplazado, reglas de contraseña, RUC, preferencias guardadas, colaborador sin paso 2, tareas que se marcan solas, recordatorios y auditoría.
- Navegador (`e2e/primer-ingreso.spec.ts`): recorrido completo del propietario, colaborador, enlace reemplazado, falso y vencido. Cada pantalla se comprueba a 1440 px y 390 × 844 sin desplazamiento horizontal. Con `E2E_SHOTS=carpeta` guarda las capturas.
- `invitacion.spec.ts` y `equipo.spec.ts` usan el formulario nuevo.
- Siguen fallando 4 pruebas de inventario que ya fallaban antes (`InventarioTests` × 3 e `InventoryTests.Service_parts_are_taken_from_stock`).
- `ng build` y `ng serve` se cuelgan en este Windows: la web se compila en Docker.
- Correos: `EmailTemplateEngineTests` (sin inyección de HTML, variables permitidas, avisos y errores), `EmailTemplatesTests` (guardar, conflicto, restaurar, prueba, métricas, permisos) y `e2e/correos.spec.ts` (editor completo a los dos anchos).
- La suite de API completa falla por orden de ejecución: las clases comparten la base y dejan cambiado el estado de TecnoSur. En serie fallan 18 de 194 con esta entrega y 19 de 174 con la anterior. Las clases afectadas pasan por separado, salvo las 4 pruebas de inventario ya conocidas.
- `platform-team.spec.ts` tiene 5 pruebas que buscan textos de pantallas anteriores. No se tocaron aquí.

## Unión con el panel

La rama `panel-ajustable` está incorporada aquí para que Auditoría y Panel sigan disponibles en 8081. Solo hubo un choque, en `profile-page.ts`, y se conservó lo de los dos.

## Migraciones nuevas

Primera entrega: `ActivationLinks`, `UserTermsAccepted`, `AlertPreferences` y `CompanyOnboarding`. Esta entrega: `EmailTemplates` y `MemberFirstSteps`. Todas añaden; ninguna borra ni cambia datos. Las dos últimas se ensayaron en una copia de la base de 8081.

## Archivos compartidos con otros trabajos

- Servidor: `PlatformAttentionEndpoints.cs`, `PlatformSummary.cs`, `AuthHandlers.cs`, `AuthEndpoints.cs`, `Program.cs`, `HealthHistory.cs`, `AuditPhrases.cs`, `DependencyInjection.cs`, `CompanyConfiguration.cs`, `PendingPush.cs`, `PendingDigest.cs` y `NexoDbContextModelSnapshot.cs`.
- Web: `app.routes.ts`, `guards.ts`, `icons.ts`, `company-header`, `company-sidebar`, `profile-page`, `support-page` y `owner-home-page`.
- Despliegue: `nginx.conf` y `docker-compose.yml`.
- Correos y mensajes: `navigation.ts`, `platform.routes.ts`, `main.ts`, `home-page`, `legal-page.ts`, `Email.cs`, `ModuleEndpoints.cs`, `PlatformPanelEndpoints.cs`, `PlatformTeamEndpoints.cs`, `Team.cs`, `Platform.cs` y `Configurations.cs`. `modo-soporte` toca también el correo de acceso de soporte en `AuthHandlers.cs`: al unir las ramas hay que conservar la plantilla.
