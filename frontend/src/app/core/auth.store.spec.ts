import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from './api';
import { AuthStore } from './auth.store';

describe('AuthStore', () => {
  it('refreshes once for requests that fail at the same time', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const store = TestBed.inject(AuthStore);
    const http = TestBed.inject(HttpTestingController);
    const accessToken = `header.${btoa(JSON.stringify({ sub: 'u1', username: 'ada', role: 'Employee' }))}.signature`;
    const answer = { success: true, data: { accessToken, refreshToken: 'next' } };

    const both = Promise.all([store.refresh(), store.refresh()]);
    http.expectOne(`${API_BASE_URL}/api/auth/refresh`).flush(answer);
    expect(await both).toEqual([accessToken, accessToken]);

    const later = store.refresh();
    http.expectOne(`${API_BASE_URL}/api/auth/refresh`).flush(answer);
    expect(await later).toBe(accessToken);
    http.verify();
  });
});
