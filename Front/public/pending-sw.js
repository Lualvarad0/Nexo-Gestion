self.addEventListener('push', event => {
  event.waitUntil(self.registration.showNotification('Nexo Gestión', {
    body: 'Tienes pendientes nuevos. Abre la campana para revisarlos.', tag: 'nexo-pending'
  }));
});
self.addEventListener('notificationclick', event => {
  event.notification.close();
  event.waitUntil(self.clients.openWindow(self.registration.scope.includes('nexo.push.platform.') ? '/plataforma/panel' : '/app/inicio'));
});
