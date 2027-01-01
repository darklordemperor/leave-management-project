import { Location } from '@angular/common';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, provideRouter, Router } from '@angular/router';
import { ForgotPasswordComponent } from './forgot-password.component';
import { ResetPasswordComponent } from './reset-password.component';

describe('Password reset', () => {
  const open = async <T>(component: Type<T>, fragment: string | null = null) => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        ...(component === ResetPasswordComponent ? [{ provide: ActivatedRoute, useValue: { snapshot: { fragment } } }] : [])
      ]
    });
    const fixture = TestBed.createComponent(component);
    await fixture.whenStable();
    return { fixture, http: TestBed.inject(HttpTestingController), page: fixture.nativeElement as HTMLElement };
  };

  const send = async (fixture: ComponentFixture<unknown>, text: string) => {
    const page: HTMLElement = fixture.nativeElement;
    const field = page.querySelector('input')!;
    field.value = text;
    field.dispatchEvent(new Event('input'));
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await fixture.whenStable();
  };

  it('asks for a link and does not tell whether the account exists', async () => {
    const { fixture, http, page } = await open(ForgotPasswordComponent);
    await send(fixture, 'eli');

    const request = http.expectOne('/api/auth/forgot-password');
    expect(request.request.body).toEqual({ username: 'eli' });
    request.flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.textContent).toContain('If this account has an email address'));
  });

  it('sends the token of the link, which leaves the address bar', async () => {
    const { fixture, http } = await open(ResetPasswordComponent, 'token=ABC123');
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    expect(TestBed.inject(Location).path(true)).toBe('/auth/reset-password');

    await send(fixture, 'short');
    http.expectNone('/api/auth/reset-password');

    await send(fixture, 'NewPassword@1');
    const request = http.expectOne('/api/auth/reset-password');
    expect(request.request.body).toEqual({ token: 'ABC123', newPassword: 'NewPassword@1' });
    request.flush({ success: true, data: null });
    await vi.waitFor(() => expect(navigate).toHaveBeenCalledWith('/auth/login'));
  });

  it('offers a new link when this one is used, expired, or cut off', async () => {
    const used = await open(ResetPasswordComponent, 'token=ABC123');
    await send(used.fixture, 'NewPassword@1');
    used.http.expectOne('/api/auth/reset-password').flush(
      { success: false, data: null, message: 'The link is invalid or expired.', code: 'INVALID_RESET_TOKEN' },
      { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(used.page.textContent).toContain('Ask for a new link'));

    TestBed.resetTestingModule();
    const cut = await open(ResetPasswordComponent);
    expect(cut.page.textContent).toContain('Ask for a new link');
  });
});
