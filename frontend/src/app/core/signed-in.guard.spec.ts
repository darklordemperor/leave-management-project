import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { AuthStore } from './auth.store';
import { AuthSession, UserRole } from './models';
import { NotificationStore } from './notification.store';
import { signedIn } from './signed-in.guard';

@Component({ template: '' })
class Page {}

describe('signedIn', () => {
  const start = vi.fn(() => Promise.resolve());
  let router: Router;
  let http: HttpTestingController;

  beforeEach(() => {
    start.mockClear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: NotificationStore, useValue: { start } },
        provideRouter([
          { path: 'auth/login', component: Page },
          { path: 'dashboard', component: Page, canActivate: [signedIn()] },
          { path: 'admin/users', component: Page, canActivate: [signedIn('HRAdmin')] }
        ])
      ]
    });
    router = TestBed.inject(Router);
    http = TestBed.inject(HttpTestingController);
  });

  const signInAs = (role: UserRole) => TestBed.inject(AuthStore).session.set({ role } as AuthSession);

  it.each<[UserRole, string]>([
    ['HRAdmin', '/admin/users'],
    ['Employee', '/dashboard']
  ])('takes %s to %s', async (role, expected) => {
    signInAs(role);
    await router.navigateByUrl('/admin/users');
    expect(router.url).toBe(expected);
  });

  it('signs in again after a reload', async () => {
    const opened = router.navigateByUrl('/dashboard');
    await vi.waitFor(() => {
      const accessToken = `header.${btoa(JSON.stringify({ sub: 'u1', username: 'ada', role: 'Employee' }))}.signature`;
      http.expectOne('/api/auth/refresh').flush({ success: true, data: { accessToken, refreshToken: 'next' } });
    });
    await opened;

    expect(router.url).toBe('/dashboard');
    expect(start).toHaveBeenCalledOnce();
  });

  it('opens the sign-in page without a valid cookie', async () => {
    const opened = router.navigateByUrl('/dashboard');
    await vi.waitFor(() =>
      http.expectOne('/api/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' }));
    await opened;

    await vi.waitFor(() => expect(router.url).toBe('/auth/login'));
    expect(start).not.toHaveBeenCalled();
  });
});
