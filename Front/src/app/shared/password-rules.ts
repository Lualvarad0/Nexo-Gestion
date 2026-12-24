export interface PasswordRule {
  label: string;
  test: (password: string) => boolean;
}

/** Reglas de una contraseña nueva, iguales a las que valida la API. */
export const PASSWORD_RULES: readonly PasswordRule[] = [
  { label: '10 caracteres o más', test: (p) => p.length >= 10 },
  { label: 'Una mayúscula y una minúscula', test: (p) => /[A-Z]/.test(p) && /[a-z]/.test(p) },
  { label: 'Un número', test: (p) => /[0-9]/.test(p) },
  { label: 'Un símbolo', test: (p) => /[\p{P}\p{S}]/u.test(p) },
];
