const ROLE_LABELS: readonly [RegExp, string][] = [
  [/CompanyOwner|Owner|Propietario/gi, 'Propietario'],
  [/CompanyAdmin|Administrator|Admin/gi, 'Administrador'],
  [/GeneralManager|GerenteGeneral/gi, 'Gerente general'],
  [/Supervisor/gi, 'Supervisor'],
  [/FieldStaff|Field Technician/gi, 'Técnico en sitio'],
  [/Technician|Técnico/gi, 'Técnico'],
  [/Sales|Vendedor/gi, 'Vendedor'],
  [/Inventory|Inventario/gi, 'Inventario'],
  [/ReadOnly|Read-only|Solo lectura/gi, 'Solo lectura'],
];

export function translatePlatformRoles(value: string): string {
  return ROLE_LABELS.reduce((text, [pattern, label]) => text.replace(pattern, label), value);
}
