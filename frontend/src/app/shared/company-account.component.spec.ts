import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { OPEN_EXTERNAL_PAGE } from '../core/external-page';
import { CompanyAccountComponent } from './company-account.component';

describe('CompanyAccountComponent', () => {
  const url = '/api/auth/company';
  const open = () => {
    const openPage = vi.fn();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: OPEN_EXTERNAL_PAGE, useValue: openPage }]
    });
    const fixture = TestBed.createComponent(CompanyAccountComponent);
    fixture.detectChanges();
    return { openPage, fixture, http: TestBed.inject(HttpTestingController), page: fixture.nativeElement as HTMLElement };
  };

  it('is empty without a company sign-in', async () => {
    const { http, fixture, page } = open();
    http.expectOne(url).flush({ success: true, data: { isEnabled: false, name: '' } });
    await fixture.whenStable();
    expect(page.textContent?.trim()).toBe('');
    http.verify();
  });

  it('disconnects an account, and connects one with the password', async () => {
    const { http, fixture, page, openPage } = open();
    http.expectOne(url).flush({ success: true, data: { isEnabled: true, name: 'Google' } });
    await vi.waitFor(() => http.expectOne(`${url}/link`).flush({ success: true, data: { email: 'eli@example.com', linkedAt: '2027-01-01T00:00:00Z' } }));
    await vi.waitFor(() => expect(page.textContent).toContain('You can sign in with Google: eli@example.com'));

    page.querySelector<HTMLButtonElement>('button.danger')!.click();
    http.expectOne({ method: 'DELETE', url: `${url}/link` }).flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.querySelector('input[type=password]')).not.toBeNull());
    await fixture.whenStable();

    const connect = async (password: string) => {
      fixture.componentInstance.form.setValue({ currentPassword: password });
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      return http.expectOne({ method: 'POST', url: `${url}/link` });
    };
    (await connect('wrong')).flush({ success: false, message: 'Current password is incorrect.' }, { status: 400, statusText: 'Bad Request' });
    await vi.waitFor(() => expect(page.querySelector('[role=alert]')?.textContent).toBe('Current password is incorrect.'));
    expect(openPage).not.toHaveBeenCalled();
    await fixture.whenStable();
    (await connect('Employee@123')).flush({ success: true, data: { url: 'https://accounts.example/authorize' } });
    await vi.waitFor(() => expect(openPage).toHaveBeenCalledWith('https://accounts.example/authorize'));
  });
});
