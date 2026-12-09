import { ErrorHandler, Injectable, inject } from '@angular/core';
import { SwUpdate } from '@angular/service-worker';

const RELOAD_KEY = 'nexo.reloaded-for-update';

/** Una pestaña abierta antes de publicar una versión nueva pide archivos que ya no existen. */
export function isStaleChunkError(error: unknown): boolean {
  const message = error instanceof Error ? error.message : String(error ?? '');
  return /Failed to fetch dynamically imported module|Importing a module script failed|error loading dynamically imported module|ChunkLoadError/i.test(message);
}

/** Recarga la página una sola vez para tomar la versión publicada (evita ciclos si el problema persiste). */
export function reloadOnceForUpdate(storage: Pick<Storage, 'getItem' | 'setItem'> = sessionStorage, reload: () => void = () => location.reload()): boolean {
  const last = Number(storage.getItem(RELOAD_KEY) ?? 0);
  if (Date.now() - last < 30_000) return false;
  storage.setItem(RELOAD_KEY, String(Date.now()));
  reload();
  return true;
}

@Injectable()
export class AppErrorHandler implements ErrorHandler {
  handleError(error: unknown): void {
    if (isStaleChunkError(error) && reloadOnceForUpdate()) return;
    console.error(error);
  }
}

/** Con el service worker activo: al detectar una versión nueva o un estado irrecuperable, recarga. */
@Injectable({ providedIn: 'root' })
export class AppUpdates {
  private readonly updates = inject(SwUpdate);

  start(): void {
    if (!this.updates.isEnabled) return;
    this.updates.versionUpdates.subscribe((event) => {
      if (event.type === 'VERSION_READY') reloadOnceForUpdate();
    });
    this.updates.unrecoverable.subscribe(() => reloadOnceForUpdate());
    void this.updates.checkForUpdate().catch(() => undefined);
  }
}
