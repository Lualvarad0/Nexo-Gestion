# Tablero de servicio técnico

- Pantalla principal `/app/servicio-tecnico` e historial `/app/servicio-tecnico/historial-serie`. Las rutas antiguas continúan sirviendo los enlaces guardados.
- Configuración por empresa en `GET/PUT /api/servicio/configuracion`. Usa umbrales 3/7, garantía de 30 días y requiere aprobación por defecto. La empresa puede activar `notificarPorCorreo` si dispone de correo saliente. Se usó el servicio de correo existente. WhatsApp y SignalR no se integraron. El tablero refresca cada 60 s mientras la pestaña es visible.
- PostgreSQL aporta `xmin` como RowVersion. La migración `20261206222400_ServiceBoard` agrega el índice por empresa, estado y fecha de entrada. Reutiliza el índice por empresa y serie de la recepción, y ejecuta el [relleno de EstadoDesde](./backfill-service-state.sql).
- El presupuesto actual, el informe y la entrega se almacenan en la orden existente. Los eventos conservan el estado previo del tablero para auditar la transición y revertirla. El borrado de claves al entregar es irreversible aunque se deshaga el cambio de estado.
- La ruta de deshacer valida que sea el último evento del usuario y que no hayan pasado cinco minutos. La reversión por supervisor está disponible en `POST /api/servicio/ordenes/{id}/revertir` para el último evento con datos de reversión.
- El flujo detallado anterior sigue usando sus endpoints legados. Los movimientos nuevos usan la matriz ampliada del tablero. Las órdenes que ya esperaban aprobación sin presupuesto registrado requieren regularizar el presupuesto para usar las transiciones nuevas.

## Archivos

- Frontend: `src/app/app.routes.ts`, `src/app/core/navigation.ts`, `features/service/{service.routes.ts,orders-page.ts,orders-page.html,orders-page.css,serial-history-page.ts,reception-page.html}`, `api/service/service-board-api.ts` y `e2e/service-board.spec.ts`.
- Backend: `Nexo.Api/Program.cs`, `Nexo.Api/Modules/ServiceBoardEndpoints.cs`, `Nexo.Application/Service/ServiceBoard.cs`, `Nexo.Domain/{Service/ServiceOrder.cs,Service/ServiceBoardState.cs,Platform/CompanySettings.cs}`, `Nexo.Infrastructure/Persistence/Configurations.cs`, migración con Designer y snapshot, y `Nexo.Api.IntegrationTests/ServiceBoardTests.cs`.
