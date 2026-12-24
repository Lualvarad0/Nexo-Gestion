import { markReadOnlyButtons } from './read-only-buttons';

describe('markReadOnlyButtons', () => {
  it('blocks the buttons that save and leaves the rest alone', async () => {
    document.body.innerHTML = '<button id="save">Guardar cliente</button><button id="next">Siguiente</button>';
    let blocked = 0, clicks = 0;
    const undo = markReadOnlyButtons(document, () => blocked++);
    const save = document.getElementById('save')!, next = document.getElementById('next')!;
    for (const button of [save, next]) button.addEventListener('click', () => clicks++);
    save.click();
    next.click();
    expect([blocked, clicks]).toEqual([1, 1]);
    expect(save.getAttribute('aria-label')).toBe('Modo solo lectura');

    document.body.insertAdjacentHTML('beforeend', '<button id="late">Crear seguimiento</button>');
    await new Promise((done) => setTimeout(done));
    expect(document.getElementById('late')!.hasAttribute('data-read-only')).toBe(true);
    undo();
    expect(document.querySelectorAll('[data-read-only]').length).toBe(0);
  });
});
