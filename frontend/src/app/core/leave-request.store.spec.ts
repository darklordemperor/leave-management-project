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
});
