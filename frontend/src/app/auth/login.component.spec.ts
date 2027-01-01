import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  it('asks for a new password when the account still has its first one', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(LoginComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const submit = () => page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    fixture.componentInstance.form.patchValue({ username: 'hradmin', password: 'Admin@123' });

    submit();
    http.expectOne('/api/auth/login').flush(
      { success: false, data: null, code: 'PASSWORD_CHANGE_REQUIRED' }, { status: 403, statusText: 'Forbidden' });
    await vi.waitFor(() => expect(page.textContent).toContain('This account still has its first password.'));
    await fixture.whenStable();

    submit();
    http.expectNone('/api/auth/login');

    fixture.componentInstance.form.patchValue({ newPassword: 'Better@1234' });
    submit();
    expect(http.expectOne('/api/auth/login').request.body).toEqual({
      username: 'hradmin', password: 'Admin@123', newPassword: 'Better@1234'
    });
  });
});
