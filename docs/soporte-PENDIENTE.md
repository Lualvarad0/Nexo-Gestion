# Soporte del superadministrador · QA 8081

- [x] SP1 Sesión activa, tiempo del servidor y cierre auditado
- [x] SP2 Indicadores, tendencia, meta y satisfacción
- [x] SP3 Tablero de estados, filtros, búsqueda y arrastre
- [x] SP4 Panel de conversación, empresa y acceso
- [x] SP5 Empresas, tipos y accesos del día
- [x] SP6 SignalR y contador
- [x] SP7 Escritorio, tableta y móvil
- [ ] SP8 Pruebas y capturas

Se reutilizan TicketService, mensajes, adjuntos, valoraciones y SupportLive. La vista agrupa Abierto en Reportado, EsperandoRespuesta en Pendiente de solución, EnRevision en En revisión por el desarrollador y Resuelto/Cerrado en Resuelto. Se conserva el estado de cierre.

## Integración

- Rama soporte-tablero creada desde modo-soporte (7fd505e). Incluye los cambios de sesiones separadas y la integración anterior de Auditoría. No se modificaron los árboles de trabajo de esas ramas.
- Ruta /admin/soporte para la plataforma y /app/soporte para la empresa. El tablero GET /api/admin/soporte/tablero usa la autorización PlatformAdmin. No devuelve conversaciones, notas, datos técnicos ni archivos.
- Se reutilizaron Board, BoardBlockTemplate, BoardState y los estilos de Auditoría. El panel soporte usa UserDashboardLayout para indicadores, tablero, empresas, tipos y accesos. Se usa /plataforma/historial?categoria=soporte.
- Se reutilizaron SupportAccess, las cookies separadas, los permisos de solo lectura y la franja de empresa. El reloj usa serverNow y tiempo monotónico del navegador. Cerrar llama al mismo endpoint auditado de A4. Se muestra el tiempo transcurrido y la duración concedida.
- Se reutilizaron el hilo de mensajes, los eventos, la lectura, la carga y descarga de archivos, las notas internas y la valoración de 1 a 5 después de confirmar la solución. Las respuestas rápidas se editan por usuario en el navegador. Ctrl+Enter envía. Resolver al enviar aplica el cambio de estado tras guardar el mensaje.
- Los movimientos llaman a PATCH del ticket, con notificación SignalR y correo según preferencias y horario del destinatario. Los Cerrados permanecen bloqueados. La insignia toma pendientes del resumen de SupportLive. Se consulta también cada minuto para actualizar tiempos.
- La meta se configura con Support:FirstResponseHours (variable Support__FirstResponseHours, 8 por defecto). Los abiertos y las esperas muestran la cola actual. Primera respuesta, satisfacción, accesos y conteo por tipo usan el periodo seleccionado. La satisfacción se agrupa por resolución. Los gráficos de abiertos y espera reconstruyen la semana con la última interacción y resolución disponibles, sin almacenar instantáneas. Los días se calculan en hora de Ecuador.
- QA 8081 tenía cero tickets y cero accesos abiertos antes de la verificación. Se hizo una copia con pg_dump y se verificó el catálogo con pg_restore. La API aplicó la migración heredada 20261224030014_SeparateSupportSessions. No se agregó otro modelo de tickets ni una migración para el tablero.

## SP8 · Pruebas y punto de continuación

- 11 de 11 pruebas aprobadas en SupportTests, SupportSessionTests y DashboardLayoutTests, con PostgreSQL desechable. Se verifica 403 del tablero para un técnico, estado, hora, meta, nota interna sin primera respuesta, privacidad del mensaje y su adjunto, sesiones, solo lectura y preferencias de tablero. Se corrigió el reloj de la prueba de vencimiento para no desplazar el acceso al día anterior al ejecutarse a medianoche.
- QA con la API real en localhost:8081. Playwright creó seis tickets desde la cuenta de Marco y comprobó la llegada en vivo a Andrés. El arrastre de TK-0005 se guardó como EnRevision. Antes de asignar, los filtros devolvieron dos errores, cero atrasados, seis sin asignar, cero propios y seis en total. La búsqueda por serie devolvió uno. Se comprobó la nota en el hilo del administrador y su ausencia en el del cliente. Se probaron también respuesta, asignación, confirmación y valoración de prueba.
- SP1 verificado con TK-0001. El acceso abrió /app/inicio en otra pestaña y mostró la franja de TecnoSur. Al cerrar desde Plataforma la API devolvió open=null. PostgreSQL confirmó los eventos support.started y support.ended para el acceso de siete segundos. No se desconectó Evolution ni se operó sobre el puerto público.
- Capturas de la primera publicación en Front/.angular/sp-{tablero,ticket,sesion}-{1600,1280,390}.png del directorio principal. El tablero y el ticket midieron 1600, 1280 y 390 px sin desbordamiento. La franja quedó al lado del tablero en esa versión (1610 y 442 px de ancho en dos capturas). Se corrigió el contenedor y la escala de horas, con ngc --noEmit correcto.
- Pendiente de cierre. La segunda publicación de la web quedó bloqueada en Angular, Docker devolvió 500 y WSL agotó el tiempo de conexión. Se canceló el cliente de compilación. Recuperar la disponibilidad de 8081 sin interrumpir otros servicios, publicar solo web desde soporte-tablero, ejecutar Front/e2e/soporte-tablero.spec.ts y repetir las nueve capturas a 1600×1000, 1280×880 y 390×844. No hay migraciones pendientes de este cambio.

