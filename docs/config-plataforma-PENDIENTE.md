# Configuración de la plataforma · QA 8081

Maqueta: `docs/maquetas/maqueta-configuracion-plataforma.html` (versión con portada; no se versiona porque muestra una cuenta real). Guía del servidor: `docs/despliegue-aws.md`. Rama `config-plataforma`, creada desde `planes-combinado`.

- [x] CP1 Menú de la cuenta, rutas, migas y buscador
- [x] CP2 Portada con 13 tarjetas y avisos en vivo
- [x] CP3 Apartados editables, contraseña al guardar y Auditoría
- [x] CP4 Correo saliente
- [x] CP5 Integraciones
- [x] CP6 Servidor y costos
- [x] CP7 Dominio y HTTPS, Base de datos y Versiones
- [x] CP8 Copias y retención
- [x] CP9 Pruebas y capturas
- [x] CP10 Aviso de descarga del respaldo

## CP1 · Menú, rutas y migas

- El menú de la cuenta tiene Mi perfil, Configuración (Ctrl+,), Ayuda y Cerrar sesión. Configuración no está en el menú lateral.
- Portada y apartados son una sola página: buscar desde un apartado vuelve a la portada sin perder lo escrito. Una dirección que no existe lleva a la portada.

## CP2 · Portada

- 13 tarjetas en 4 grupos, con la leyenda y la etiqueta de dónde se cambia cada cosa.
- Los avisos se calculan en el servidor al abrirla: Mailpit en Producción, puerto 25, Evolution sin respuesta, reglas de seguridad sin activar, crédito o plan gratuito por terminar y copias sin descargar.

## CP3 · Apartados editables

- Todo se guarda en `platform_sections` (una fila por apartado, con versión) y `platform_user_settings` (por persona). Migración `PlatformSections`.
- Es una tabla aparte de `platform_settings` (cobros y gracia, de Planes) a propósito: las empresas tienen permiso de lectura sobre aquella, y aquí se guardan las claves cifradas del correo y de WhatsApp.
- Suspender, asignar o editar planes, activar los cobros, entrar como soporte y exportar piden la contraseña otra vez cuando pasa el tiempo elegido en Acceso y seguridad.
- Guardar pide la contraseña. Auditoría registra cada valor anterior y nuevo; de una clave solo dice que cambió.
- **Las reglas de Acceso y seguridad empiezan a regir la primera vez que se guarda el apartado.** Así, al actualizar, nadie queda fuera.
- La lista de redes no se guarda si deja fuera la IP actual. Si el proveedor cambia la IP, se quita con `nexo.sh quitar-redes`.
- La duración, el máximo, el aviso al propietario y los motivos del modo soporte salen de aquí. Sin guardar nada, siguen los de la sección `Support`.
- La zona horaria y la moneda se aplican a las empresas nuevas. Las que existen no cambian.
- El tema oscuro no existe todavía: se muestra como «próximamente».

## CP4 · Correo saliente

- Lo guardado manda sobre `EMAIL_*` y se aplica sin reiniciar. «Volver a los valores del servidor» lo borra.
- La clave se cifra con las claves del servidor. La pantalla recibe solo sus últimos caracteres.
- Probar y comprobar usan lo que está escrito, sin guardarlo.

## CP5 · Integraciones

- WhatsApp muestra el estado en vivo. Al cambiar la clave de Evolution se actualizan los avisos de los números ya vinculados.
- Las claves VAPID no se regeneran desde la web: hacerlo desconectaría todos los equipos.

## CP6 y CP7 · Servidor

- El proveedor, la región y el tamaño los lee `nexo.sh` de la instancia al iniciar. Lo que no se puede leer se muestra como no disponible.
- El commit viaja en el paquete de `subir.ps1`. Las versiones anteriores salen de los despliegues registrados.
- Ninguna orden se ejecuta desde la web.

## CP8 · Copias y retención

- Se editan el recordatorio de descarga, el historial de estado, los espacios de prueba y las empresas archivadas. Auditoría queda fija en 2 años.
- Nexo no borra empresas archivadas: pasado el plazo, dice cuántas se pueden revisar.

## CP10 · Aviso de descarga del respaldo

- `nexo.sh autorizar-aviso <archivo>` genera en el servidor un token de un solo uso que vence en 6 horas. En la base solo queda su hash (tabla `backup_downloads`, migración `BackupDownloads`).
- `descargar-respaldo.ps1` lo pide después de comprobar que el archivo llegó completo y avisa a `POST /api/v1/backups/downloaded`. El token no se muestra ni se guarda en la PC.
- Si el aviso falla, la descarga sigue siendo válida: el script lo dice y termina bien.
- La API responde lo mismo si el token no existe, venció o ya se usó, y limita los intentos por IP. La descarga queda en Auditoría con el nombre del archivo.
- Más de 7 días sin descargar, o ninguna descarga, marca el recordatorio. Se ve en Copias y retención (CP8).

## CP9 · Pruebas

- `PlatformSettingsTests` (10), `PlatformSettingsRulesTests` (13) y `BackupNoticeTests` en el servidor; `settings-data.spec.ts` y `configuracion.spec.ts` (8) en la web.
- Cubren: solo entra el superadministrador, guardar pide contraseña, los secretos nunca salen enteros, aviso del puerto 25, redes permitidas, avisos de la portada, rutas, migas, buscador, menú con teclado y Esc, y que nada se desborde a 1440 ni a 390.
- Capturas en `docs/capturas/config-plataforma`.
- `platform-team.spec.ts` sigue con 5 pruebas que buscan textos de pantallas anteriores. No se tocaron aquí.

## Resultado en 8081

- Desplegado el 24/12/2026 desde `config-plataforma`, encima de `planes-combinado`. Migraciones nuevas: `20261224064350_BackupDownloads` y `20261224064458_PlatformSections`. Antes se copió la base y se conservaron las imágenes anteriores.
- En 8081 se repitieron las pruebas de navegador que no cambian ajustes. Las que guardan se corrieron en un entorno desechable, para no dejar valores de prueba. De allí salen las capturas 15 y 16.
- Fallan igual que antes de este cambio cinco pruebas de la API: una de `FieldVisitsTests`, tres de `InventarioTests` y una de `InventoryTests`.
- Lo que depende de AWS (tamaño, región, certificado, lectura de la instancia) solo se puede comprobar en el servidor. En 8081 se muestra como no disponible.
