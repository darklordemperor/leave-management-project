import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from './api';
import { LeaveRequestStore } from './leave-request.store';
import { LeaveRequest } from './models';

const request = { id: 'r1', status: 'Pending', version: 7 } as LeaveRequest;

describe('LeaveRequestStore', () => {
  let store: LeaveRequestStore;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    store = TestBed.inject(LeaveRequestStore);
    http = TestBed.inject(HttpTestingController);
    store.currentRequests.set([request]);
  });

  afterEach(() => http.verify());

  it('approves the version the manager looked at', async () => {
    const done = store.approveOptimistic(request);
    http.expectOne(`${API_BASE_URL}/api/leave-requests/r1/approve?version=7`).flush(null);

    expect(await done).toBe(true);
    expect(store.currentRequests()).toEqual([]);
  });

  it('brings the request back when it changed meanwhile', async () => {
    const done = store.approveOptimistic(request);
    http.expectOne(`${API_BASE_URL}/api/leave-requests/r1/approve?version=7`)
      .flush({ success: false, code: 'CONCURRENT_MODIFICATION' }, { status: 409, statusText: 'Conflict' });

    expect(await done).toBe(false);
    expect(store.currentRequests()).toEqual([request]);
    expect(store.lastError()).toBe('Please refresh and retry');
  });

  it('sends the version with a rejection', async () => {
    const done = store.reject(request, 'Not enough people left');
    const call = http.expectOne(`${API_BASE_URL}/api/leave-requests/r1/reject`);
    call.flush(null);

    expect(await done).toBe(true);
    expect(call.request.body).toEqual({ rejectionReason: 'Not enough people left', version: 7 });
  });

  it('says so when the list could not be loaded, and tries again', async () => {
    const first = store.load();
    expect(store.loading()).toBe(true);
    http.expectOne(`${API_BASE_URL}/api/leave-requests`).flush(null, { status: 503, statusText: 'Unavailable' });
    await first;
    expect([store.loading(), store.loadFailed()]).toEqual([false, true]);

    const second = store.load();
    http.expectOne(`${API_BASE_URL}/api/leave-requests`).flush({ success: true, data: { items: [request], nextCursor: null } });
    await second;
    expect(store.loadFailed()).toBe(false);
    expect(store.currentRequests()).toEqual([request]);
  });

  it('keeps the rows on the screen while it loads them again after a new request', async () => {
    store.currentRequests.set([request]);
    const done = store.submit({ leaveType: 'Annual', startDate: '2027-03-08', endDate: '2027-03-08', reason: 'x' });
    http.expectOne({ method: 'POST' }).flush({ success: true, data: request });
    await vi.waitFor(() => {
      const reload = http.expectOne({ method: 'GET' });
      expect(store.loading()).toBe(false);
      expect(store.currentRequests()).toEqual([request]);
      reload.flush({ success: true, data: { items: [request], nextCursor: null } });
    });
    expect(await done).toBe(true);
  });

  it('explains why a request could not be sent, with readable dates', async () => {
    const done = store.submit({ leaveType: 'Annual', startDate: '2027-03-08', endDate: '2027-03-08', reason: 'x' });
    http.expectOne(`${API_BASE_URL}/api/leave-requests`).flush(
      { success: false, code: 'TEAM_DAY_FULL', message: 'Too many people of your team are away on 2027-03-08' },
      { status: 409, statusText: 'Conflict' });

    expect(await done).toBe(false);
    expect(store.lastError()).toBe('Too many people of your team are away on 8 Mar 2027');
  });

  it('appends the next page of the same filter', async () => {
    const url = `${API_BASE_URL}/api/leave-requests`;
    const first = store.load({ status: 'Pending' });
    http.expectOne(`${url}?status=Pending`).flush({ success: true, data: { items: [request], nextCursor: 'abc' } });
    await first;

    const second = store.loadMore();
    http.expectOne(`${url}?status=Pending&cursor=abc`)
      .flush({ success: true, data: { items: [{ ...request, id: 'r2' }], nextCursor: null } });
    await second;

    expect(store.currentRequests().map(({ id }) => id)).toEqual(['r1', 'r2']);
    expect(store.nextCursor()).toBeNull();
  });
});
