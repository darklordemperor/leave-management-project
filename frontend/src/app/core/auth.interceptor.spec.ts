import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from './api';
import { authInterceptor } from './auth.interceptor';
import { AuthStore } from './auth.store';

describe('authInterceptor', () => {
  let http: HttpClient;
  let httpMock: HttpTestingController;
  let token = 'initial-token';
  let refreshSpy: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    token = 'initial-token';
    refreshSpy = vi.fn().mockResolvedValue('refreshed-token');

    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
        {
          provide: AuthStore,
          useValue: {
            accessToken: () => token,
            refresh: refreshSpy
          }
        }
      ]
    });

    http = TestBed.inject(HttpClient);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('attaches Bearer token and credentials to API requests', async () => {
    const promise = firstValueFrom(http.get(`${API_BASE_URL}/api/leave-requests`));
    const req = httpMock.expectOne(`${API_BASE_URL}/api/leave-requests`);
    expect(req.request.headers.get('Authorization')).toBe('Bearer initial-token');
    expect(req.request.withCredentials).toBe(true);
    req.flush({ success: true, data: [] });
    await promise;
  });

  it('refreshes the token on 401 and retries once with the new Bearer token', async () => {
    const promise = firstValueFrom(http.get<{ ok: boolean }>(`${API_BASE_URL}/api/leave-requests`));

    const first = httpMock.expectOne(`${API_BASE_URL}/api/leave-requests`);
    first.flush({ success: false, message: 'Expired' }, { status: 401, statusText: 'Unauthorized' });

    await Promise.resolve();
    const retry = httpMock.expectOne(`${API_BASE_URL}/api/leave-requests`);
    expect(retry.request.headers.get('Authorization')).toBe('Bearer refreshed-token');
    retry.flush({ ok: true });

    expect(await promise).toEqual({ ok: true });
    expect(refreshSpy).toHaveBeenCalledTimes(1);
  });

  it('does not attempt refresh when the refresh endpoint itself returns 401', async () => {
    const promise = firstValueFrom(http.post(`${API_BASE_URL}/api/auth/refresh`, {}));
    const req = httpMock.expectOne(`${API_BASE_URL}/api/auth/refresh`);
    req.flush({}, { status: 401, statusText: 'Unauthorized' });

    await expect(promise).rejects.toMatchObject({ status: 401 });
    expect(refreshSpy).not.toHaveBeenCalled();
  });
});
