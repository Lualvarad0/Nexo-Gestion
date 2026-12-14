const labels: Record<string, string> = {
  Instalacion: 'Instalación', Mantenimiento: 'Mantenimiento', RetiroEntrega: 'Retiro / entrega',
  RevisionCotizacion: 'Revisión para cotizar'
};

export function visitLabel(type: string): string {
  return Object.hasOwn(labels, type) ? labels[type] : type;
}
