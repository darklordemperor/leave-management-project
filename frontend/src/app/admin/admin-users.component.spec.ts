import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from '../core/api';
import { AdminUser } from '../core/models';
import { AdminUsersComponent } from './admin-users.component';

describe('AdminUsersComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [AdminUsersComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  function flushInitialLoad(users: AdminUser[] = []) {
    for (const req of httpMock.match((r) => r.url === `${API_BASE_URL}/api/admin/users`)) {
      req.flush({ success: true, data: { items: users, nextCursor: null } });
    }
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/activity-logs`).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/invitations`).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/public-holidays`).flush({ success: true, data: [] });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/rollovers`).flush({ success: true, data: [] });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-policy`).flush({
      success: true,
      data: { defaultAnnualDays: 10, defaultSickDays: 5, annualMinNoticeDays: 0, sickAttachmentThresholdDays: 0, updatedAt: '2027-01-01T00:00:00Z' }
    });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/login-history`).flush({ success: true, data: { items: [], nextCursor: null } });
  }

  it('deactivates and unlocks users and passes current language when exporting CSV', async () => {
    const alice: AdminUser = {
      id: 'u-1',
      username: 'alice',
      role: 'Employee',
      firstName: 'Alice',
      lastName: 'Smith',
      department: 'Engineering',
      createdAt: '2027-01-01T00:00:00Z',
      annualLeaveBalance: 10,
      sickLeaveBalance: 5,
      isActive: true,
      isLockedOut: true
    };

    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    flushInitialLoad([alice]);
    await Promise.resolve();
    await Promise.resolve();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.nativeElement.textContent).toContain('alice');
    expect(fixture.nativeElement.textContent).toContain('Locked');

    // Unlock user
    const unlockPromise = fixture.componentInstance.unlockUser(alice);
    const unlockReq = httpMock.expectOne(`${API_BASE_URL}/api/admin/users/u-1/unlock`);
    expect(unlockReq.request.method).toBe('POST');
    unlockReq.flush({ success: true, data: null });
    await Promise.resolve();
    flushInitialLoad([{ ...alice, isLockedOut: false }]);
    await unlockPromise;

    // Deactivate user
    const togglePromise = fixture.componentInstance.toggleUserStatus(alice);
    const statusReq = httpMock.expectOne(`${API_BASE_URL}/api/admin/users/u-1/status`);
    expect(statusReq.request.method).toBe('PATCH');
    expect(statusReq.request.body).toEqual({ isActive: false });
    statusReq.flush({ success: true, data: null });
    await Promise.resolve();
    flushInitialLoad([{ ...alice, isActive: false, isLockedOut: false }]);
    await togglePromise;

    // CSV export includes lang query param
    const originalCreateObjectURL = URL.createObjectURL;
    const originalRevokeObjectURL = URL.revokeObjectURL;
    URL.createObjectURL = vi.fn(() => 'blob:test');
    URL.revokeObjectURL = vi.fn();
    try {
      const csvPromise = fixture.componentInstance.downloadCsv('leave-requests.csv');
      const csvReq = httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/reports/leave-requests.csv`);
      expect(csvReq.request.params.get('lang')).toBe('en');
      csvReq.flush(new Blob(['\ufeffId\n']));
      await csvPromise;
    } finally {
      URL.createObjectURL = originalCreateObjectURL;
      URL.revokeObjectURL = originalRevokeObjectURL;
    }
  });
});
