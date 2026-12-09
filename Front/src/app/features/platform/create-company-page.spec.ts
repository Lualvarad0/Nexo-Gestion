import { suggestSlug } from './create-company-page';

describe('suggestSlug', () => {
  it('builds a ws- identifier without accents or symbols', () => {
    expect(suggestSlug('Óptica Visión Clara')).toBe('ws-optica-vision-clara');
    expect(suggestSlug('  AgroSur & Milagro S.A. ')).toBe('ws-agrosur-milagro-s-a');
  });
});
