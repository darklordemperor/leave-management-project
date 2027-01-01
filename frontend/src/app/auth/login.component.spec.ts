import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { OPEN_EXTERNAL_PAGE } from '../core/external-page';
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

  it('asks for the code of the app after the password', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(LoginComponent);
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const submit = () => page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const refuse = (code: string) =>
      http.expectOne('/api/auth/login').flush({ success: false, data: null, code }, { status: 401, statusText: 'Unauthorized' });
    fixture.componentInstance.form.patchValue({ username: 'mina', password: 'Manager@123' });

    submit();
    refuse('TWO_FACTOR_REQUIRED');
    await vi.waitFor(() => expect(page.querySelector('input[autocomplete=one-time-code]')).not.toBeNull());
    expect(page.querySelector('[role=alert]')).toBeNull();
    await fixture.whenStable();

    fixture.componentInstance.form.patchValue({ code: ' 123456 ' });
    submit();
    const request = http.expectOne('/api/auth/login');
    expect(request.request.body).toEqual({ username: 'mina', password: 'Manager@123', code: '123456' });
    request.flush({ success: false, data: null, code: 'TWO_FACTOR_INVALID' }, { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(page.querySelector('[role=alert]')?.textContent).toContain('The code is wrong'));
  });

  it('goes to the company sign-in, and says what went wrong there', async () => {
    const openPage = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([]),
        { provide: OPEN_EXTERNAL_PAGE, useValue: openPage },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ company: 'COMPANY_ACCOUNT_NOT_LINKED' }) } } }
      ]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(LoginComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    expect(page.querySelector('[role=alert]')?.textContent).toContain('This company account is not connected yet.');
    const button = () => [...page.querySelectorAll('button')].find((found) => found.textContent?.trim() === 'Sign in with Microsoft');
    expect(button()).toBeUndefined();

    http.expectOne('/api/auth/company').flush({ success: true, data: { isEnabled: true, name: 'Microsoft' } });
    await vi.waitFor(() => expect(button()).toBeDefined());
    button()!.click();
    http.expectOne({ method: 'POST', url: '/api/auth/company/start' }).flush({ success: true, data: { url: 'https://login.example/authorize' } });
    await vi.waitFor(() => expect(openPage).toHaveBeenCalledWith('https://login.example/authorize'));
  });
});
