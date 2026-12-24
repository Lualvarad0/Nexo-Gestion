const LABEL = 'Modo solo lectura';
const WRITES = /^(?:guardar|registrar|crear|enviar|confirmar|agregar|\+ agregar|aprobar|rechazar|eliminar|archivar|anular|marcar|subir|cambiar foto|emitir|avisar)(?:\s|$)/i;

/**
 * En soporte, los botones que guardan dicen «Modo solo lectura» y no hacen nada, también los de diálogos que se abran después.
 * Solo es una ayuda visual: quien impide escribir es la API. Marca el botón con atributos y no toca su texto, que es de Angular.
 * @returns Deja los botones como estaban.
 */
export function markReadOnlyButtons(document: Document, blocked: () => void): () => void {
  const mark = () => {
    for (const button of document.querySelectorAll<HTMLButtonElement>('button')) {
      const saves = WRITES.test(button.textContent?.trim() ?? '');
      if (saves === button.hasAttribute('data-read-only')) continue;
      if (saves) {
        button.setAttribute('data-read-only', LABEL);
        button.setAttribute('aria-label', LABEL);
        button.setAttribute('aria-disabled', 'true');
      } else {
        for (const name of ['data-read-only', 'aria-label', 'aria-disabled']) button.removeAttribute(name);
      }
    }
  };
  const stop = (event: Event) => {
    const submitter = event instanceof SubmitEvent ? event.submitter : event.target;
    if (!(submitter instanceof Element) || !submitter.closest('[data-read-only]')) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    blocked();
  };
  const observer = new MutationObserver(mark);
  observer.observe(document.body, { childList: true, characterData: true, subtree: true });
  document.addEventListener('click', stop, true);
  document.addEventListener('submit', stop, true);
  mark();
  return () => {
    observer.disconnect();
    document.removeEventListener('click', stop, true);
    document.removeEventListener('submit', stop, true);
    for (const button of document.querySelectorAll('[data-read-only]'))
      for (const name of ['data-read-only', 'aria-label', 'aria-disabled']) button.removeAttribute(name);
  };
}
