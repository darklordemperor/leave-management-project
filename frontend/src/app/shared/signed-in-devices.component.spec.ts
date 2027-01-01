import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { SignedInDevicesComponent } from './signed-in-devices.component';

describe('SignedInDevicesComponent', () => {
  const windows = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36';
  const phone = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/604.1';
  const device = (id: string, userAgent: string | null, isCurrent = false) =>
    ({ id, userAgent, ipAddress: '10.0.0.1', startedAt: '2027-01-01T00:00:00Z', lastUsedAt: '2027-01-02T00:00:00Z', isCurrent });

  it('lists the devices, and signs out another one', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SignedInDevicesComponent);
    fixture.detectChanges();
    http.expectOne('/api/auth/sessions')
      .flush({ success: true, data: [device('a', `${windows} Edg/140.0.0.0`, true), device('b', phone), device('c', windows), device('d', null)] });
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.querySelectorAll('li')).toHaveLength(4));

    expect([...page.querySelectorAll('strong')].map((name) => name.textContent))
      .toEqual(['Edge, Windows', 'Safari, iOS', 'Chrome, Windows', 'Unknown device']);
    expect(page.querySelector('li')!.textContent).toContain('this device');
    expect(page.querySelectorAll('li')[0].querySelector('button')).toBeNull();

    page.querySelector<HTMLButtonElement>('[aria-label="Sign out Safari, iOS"]')!.click();
    http.expectOne({ method: 'DELETE', url: '/api/auth/sessions/b' }).flush(null, { status: 500, statusText: 'Error' });
    await vi.waitFor(() => expect(document.body.textContent).toContain('Something went wrong'));
    expect(page.querySelectorAll('li')).toHaveLength(4);

    // Somebody else ended it meanwhile, which is as good
    page.querySelector<HTMLButtonElement>('[aria-label="Sign out Safari, iOS"]')!.click();
    http.expectOne({ method: 'DELETE', url: '/api/auth/sessions/b' }).flush(null, { status: 404, statusText: 'Not Found' });
    await vi.waitFor(() => expect(page.querySelectorAll('li')).toHaveLength(3));
  });
});
