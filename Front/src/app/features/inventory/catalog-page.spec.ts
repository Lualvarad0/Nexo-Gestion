import { cardPrice } from './catalog-page';

describe('cardPrice', () => {
  it('adds the company surcharge and rounds to cents like the API', () => {
    expect(cardPrice(100, 6)).toBe(106);
    expect(cardPrice(849, 6)).toBe(899.94);
    expect(cardPrice(215, 6)).toBe(227.9);
    expect(cardPrice(0.25, 6)).toBe(0.27);
  });
});
