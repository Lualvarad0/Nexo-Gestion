/** Convierte «a1, b2 ,c3» en ['A1', 'B2', 'C3']. */
export function parseSerials(text: string): string[] {
  return text
    .split(',')
    .map((s) => s.trim().toUpperCase())
    .filter(Boolean);
}
