import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RedirectCommand, RouterStateSnapshot, provideRouter } from '@angular/router';
import { AuthStore } from './auth-store';
import { permissionGuard } from './guards';

describe('permissionGuard', () => {
  const run = (can: boolean) => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: AuthStore, useValue: { can: () => can } }],
    });
    return TestBed.runInInjectionContext(() => permissionGuard('Inventory')({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));
  };

  it('lets the user in with the View permission', () => {
    expect(run(true)).toBe(true);
  });

  it('shows «No tienes acceso» without changing the URL', () => {
    const result = run(false) as RedirectCommand;
    expect(result).toBeInstanceOf(RedirectCommand);
    expect(result.redirectTo.toString()).toBe('/app/sin-acceso');
    expect(result.navigationBehaviorOptions?.skipLocationChange).toBe(true);
  });
});
