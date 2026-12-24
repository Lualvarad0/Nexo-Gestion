# Configuración de la plataforma · QA 8081

Maqueta: `docs/maquetas/maqueta-configuracion-plataforma.html` (versión con portada; no se versiona porque muestra una cuenta real). Guía del servidor: `docs/despliegue-aws.md`. Rama `config-plataforma`, creada desde `primer-ingreso`.

- [ ] CP1 Menú de la cuenta, rutas, migas y buscador
- [ ] CP2 Portada con 13 tarjetas y avisos en vivo
- [ ] CP3 Apartados editables, contraseña al guardar y Auditoría
- [ ] CP4 Correo saliente
- [ ] CP5 Integraciones
- [ ] CP6 Servidor y costos
- [ ] CP7 Dominio y HTTPS, Base de datos y Versiones
- [ ] CP8 Copias y retención
- [ ] CP9 Pruebas y capturas
- [x] CP10 Aviso de descarga del respaldo

## CP10 · Aviso de descarga del respaldo

- `nexo.sh autorizar-aviso <archivo>` genera en el servidor un token de un solo uso que vence en 6 horas. En la base solo queda su hash (tabla `backup_downloads`, migración `BackupDownloads`).
- `descargar-respaldo.ps1` lo pide después de comprobar que el archivo llegó completo y avisa a `POST /api/v1/backups/downloaded`. El token no se muestra ni se guarda en la PC.
- Si el aviso falla, la descarga sigue siendo válida: el script lo dice y termina bien.
- La API responde lo mismo si el token no existe, venció o ya se usó, y limita los intentos por IP. La descarga queda en Auditoría con el nombre del archivo.
- Más de 7 días sin descargar, o ninguna descarga, marca el recordatorio. Se ve en Copias y retención (CP8).
