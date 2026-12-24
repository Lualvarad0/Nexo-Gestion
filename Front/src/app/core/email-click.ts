/** El botón de los correos de Nexo lleva `?correo=<id>` para contar el clic. Se avisa y se quita de la dirección antes de arrancar. */
const url = new URL(location.href);
const id = url.searchParams.get('correo');
if (id && /^[0-9a-f-]{36}$/i.test(id)) {
  navigator.sendBeacon(`/api/v1/correos/${id}/clic`);
  url.searchParams.delete('correo');
  history.replaceState(history.state, '', url);
}
