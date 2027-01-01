import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TwoFactorSettingsComponent } from './two-factor-settings.component';

describe('TwoFactorSettingsComponent', () => {
  const url = '/api/auth/two-factor';

  async function create(enabled: boolean) {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(TwoFactorSettingsComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    http.expectOne(url).flush({ success: true, data: { enabled, recoveryCodesLeft: enabled ? 8 : 0 } });
    await vi.waitFor(() => expect(page.querySelector('form')).not.toBeNull());
    await vi.waitFor(() => expect(fixture.componentInstance.busy()).toBe(false));
    await fixture.whenStable();
    const submit = async (values: { currentPassword?: string; code?: string }) => {
      fixture.componentInstance.form.patchValue(values);
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      await fixture.whenStable();
    };
    return { http, fixture, page, submit };
  }

  it('shows a QR code, and the recovery codes once the app shows the right code', async () => {
    const { http, fixture, page, submit } = await create(false);

    await submit({ currentPassword: 'Manager@123' });
    const setup = http.expectOne(`${url}/setup`);
    expect(setup.request.body).toEqual({ currentPassword: 'Manager@123' });
    setup.flush({ success: true, data: { secret: 'MZXW6YTBOI', uri: 'otpauth://totp/x?secret=MZXW6YTBOI' } });
    await vi.waitFor(() => expect(page.querySelector('.qr path')?.getAttribute('d')).toMatch(/^M2 2h1v1h-1z/));
    expect(page.textContent).toContain('MZXW6YTBOI');
    await fixture.whenStable();

    await submit({ code: '123456' });
    http.expectOne(`${url}/enable`).flush({ success: true, data: { recoveryCodes: ['AAAAA-BBBBB'] } });
    (await vi.waitFor(() => http.expectOne(url))).flush({ success: true, data: { enabled: true, recoveryCodesLeft: 1 } });
    await vi.waitFor(() => expect(page.textContent).toContain('AAAAA-BBBBB'));
    expect(page.textContent).not.toContain('MZXW6YTBOI');
  });

  it('says why it cannot be turned off', async () => {
    const { http, page, submit } = await create(true);

    await submit({ currentPassword: 'Manager@123', code: '000000' });
    http.expectOne(`${url}/disable`).flush(
      { success: false, message: 'The code is wrong or expired.' }, { status: 400, statusText: 'Bad Request' });

    await vi.waitFor(() => expect(page.querySelector('[role=alert]')?.textContent).toContain('The code is wrong or expired.'));
  });
});
