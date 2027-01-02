import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { PushSettingsComponent } from '../shared/push-settings.component';
import { AuthStore } from './auth.store';
import { AuthSession } from './models';
import { PushStore } from './push.store';

const URL = '/api/notifications/push';

describe('PushStore', () => {
  /** The subscription of the browser. */
  let current: { endpoint: string; unsubscribe: () => Promise<boolean>; toJSON: () => object } | null;
  let permission: NotificationPermission;
  const subscribe = vi.fn(async () => {
    current = {
      endpoint: 'https://push.example.com/1',
      unsubscribe: async () => {
        current = null;
        return true;
      },
      toJSON: () => ({ endpoint: 'https://push.example.com/1', keys: { p256dh: 'P', auth: 'A' } })
    };
    return current;
  });

  beforeEach(() => {
    current = null;
    permission = 'granted';
    subscribe.mockClear();
    localStorage.clear();
    vi.stubGlobal('PushManager', class {});
    vi.stubGlobal('Notification', { requestPermission: async () => permission });
    Object.defineProperty(navigator, 'serviceWorker', {
      configurable: true,
      value: { getRegistration: async () => ({ pushManager: { getSubscription: async () => current, subscribe } }) }
    });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    delete (navigator as { serviceWorker?: unknown }).serviceWorker;
    localStorage.clear();
  });

  function setUp(userId = 'eli', publicKey: string | null = 'KEY') {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(AuthStore).session.set({ username: userId, userId, role: 'Employee' } as AuthSession);
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(PushSettingsComponent);
    fixture.detectChanges();
    http.expectOne(URL).flush({ success: true, data: { publicKey } });
    const page: HTMLElement = fixture.nativeElement;
    const click = () => page.querySelector('button')!.click();
    return { http, page, click, fixture, store: TestBed.inject(PushStore) };
  }

  it('turns the notifications of a device on and off', async () => {
    const { http, page, click } = setUp();
    await vi.waitFor(() => expect(page.textContent).toContain('Turn on'));

    click();
    const on = await vi.waitFor(() => http.expectOne(`${URL}/subscribe`));
    expect(subscribe).toHaveBeenCalledWith({ userVisibleOnly: true, applicationServerKey: 'KEY' });
    expect(on.request.body).toEqual({ endpoint: 'https://push.example.com/1', p256dh: 'P', auth: 'A', language: 'en' });
    on.flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.textContent).toContain('This device now gets notifications'));

    click();
    const off = await vi.waitFor(() => http.expectOne(`${URL}/unsubscribe`));
    expect(off.request.body).toEqual({ endpoint: 'https://push.example.com/1' });
    off.flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.textContent).toContain('This device gets no more notifications'));
    expect(current).toBeNull();
  });

  it('says so when the browser does not allow it', async () => {
    permission = 'denied';
    const { page, click } = setUp();
    await vi.waitFor(() => expect(page.textContent).toContain('Turn on'));
    click();
    await vi.waitFor(() => expect(page.textContent).toContain('The browser does not allow notifications.'));
    expect(subscribe).not.toHaveBeenCalled();
  });

  it('shows nothing without a key, and what to do where it is not supported', async () => {
    const { page, fixture } = setUp('eli', null);
    await fixture.whenStable();
    expect(page.textContent).toBe('');

    TestBed.resetTestingModule();
    vi.unstubAllGlobals();
    const { page: other } = setUp();
    await vi.waitFor(() => expect(other.textContent).toContain('add the app to the home screen first'));
  });

  it('keeps it for the same user, and ends it for another one', async () => {
    await subscribe();
    localStorage.setItem('leave_push_owner', 'eli');
    const { http, store } = setUp();
    const starting = store.start();
    (await vi.waitFor(() => http.expectOne(`${URL}/subscribe`))).flush({ success: true, data: null });
    await starting;
    expect(current).not.toBeNull();

    TestBed.inject(AuthStore).session.set({ username: 'max', userId: 'max', role: 'Employee' } as AuthSession);
    await store.start();
    http.expectNone(`${URL}/subscribe`);
    expect(current).toBeNull();
    expect(localStorage.getItem('leave_push_owner')).toBeNull();
  });
});
