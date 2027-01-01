import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { provideRouter } from '@angular/router';
import { API_BASE_URL } from '../core/api';
import { AdminUser } from '../core/models';
import { AdminUsersComponent } from './admin-users.component';

describe('AdminUsersComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [AdminUsersComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), provideNativeDateAdapter()]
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
    // The card of the leave types loads them once, and not again with the rest
    httpMock.match(`${API_BASE_URL}/api/leave-types`).forEach((req) => req.flush({ success: true, data: null }));
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-policy`).flush({
      success: true,
      data: { defaultAnnualDays: 10, defaultSickDays: 5, annualMinNoticeDays: 0, sickAttachmentThresholdDays: 0, updatedAt: '2027-01-01T00:00:00Z' }
    });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/login-history`).flush({ success: true, data: { items: [], nextCursor: null } });
  }

  it('hands the team of a deactivated manager to another active one', async () => {
    const manager = (id: string, isActive = true): AdminUser =>
      ({ id, username: id, role: 'Manager', createdAt: '2027-01-01T00:00:00Z', isActive });
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    flushInitialLoad([manager('mina'), manager('max'), manager('gone', false)]);
    await vi.waitFor(() => expect(fixture.componentInstance.managers()).toHaveLength(2));

    const done = fixture.componentInstance.toggleUserStatus(manager('mina'));
    await fixture.whenStable();
    const dialog = document.querySelector('mat-dialog-container')!;
    dialog.querySelector<HTMLElement>('mat-select')!.click();
    await fixture.whenStable();
    const options = [...document.querySelectorAll<HTMLElement>('mat-option')];
    expect(options.map((option) => option.textContent?.trim().split(' ')[0])).toEqual(['Nobody:', 'max']);
    options[1].click();
    await fixture.whenStable();
    dialog.querySelector<HTMLButtonElement>('button.danger')!.click();

    const request = await vi.waitFor(() => httpMock.expectOne(`${API_BASE_URL}/api/admin/users/mina/status`));
    expect(request.request.body).toEqual({ isActive: false, replacementManagerUsername: 'max' });
    request.flush({ success: false, message: 'Manager username was not found.' }, { status: 400, statusText: 'Bad Request' });
    await done;
  });

  it('corrects a profile and enters leave for a manager', async () => {
    const mina: AdminUser = {
      id: 'm1', username: 'mina', role: 'Manager', firstName: 'Mina', lastName: 'Old', department: 'Ops',
      createdAt: '2027-01-01T00:00:00Z', annualLeaveBalance: 7.5, sickLeaveBalance: 5, isActive: true
    };
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    flushInitialLoad([mina]);
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.textContent).toContain('7.5 annual / 5 sick'));
    const type = (field: HTMLInputElement | HTMLTextAreaElement, text: string) => {
      field.value = text;
      field.dispatchEvent(new Event('input'));
    };
    const dialog = async () => {
      await fixture.whenStable();
      return [...document.querySelectorAll('mat-dialog-container')].at(-1)!;
    };

    const editing = fixture.componentInstance.editProfile(mina);
    const profile = await dialog();
    const lastName = profile.querySelectorAll('input')[1];
    type(lastName, '  ');
    profile.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    httpMock.expectNone(`${API_BASE_URL}/api/admin/users/m1/profile`);
    type(lastName, ' New ');
    profile.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const changed = await vi.waitFor(() => httpMock.expectOne(`${API_BASE_URL}/api/admin/users/m1/profile`));
    expect(changed.request.body).toEqual({ firstName: 'Mina', lastName: 'New', department: 'Ops' });
    changed.flush({ success: true, data: null });
    await vi.waitFor(() => flushInitialLoad([{ ...mina, lastName: 'New' }]));
    await editing;

    const entering = fixture.componentInstance.enterLeave(mina);
    const leave = await dialog();
    expect(leave.textContent).toContain('Enter leave for Mina Old');
    type(leave.querySelector('textarea')!, 'Called in sick');
    leave.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const entered = await vi.waitFor(() => httpMock.expectOne(`${API_BASE_URL}/api/leave-requests`));
    expect(entered.request.body).toMatchObject({ employeeId: 'm1', leaveType: 'Sick', reason: 'Called in sick', halfDay: 'Full' });
    expect(entered.request.body).not.toHaveProperty('version');
    entered.flush({ success: false, message: 'Insufficient leave balance' }, { status: 422, statusText: 'Unprocessable' });
    await entering;
  });

  it('imports a file of holidays and shows them', async () => {
    const fixture = TestBed.createComponent(AdminUsersComponent);
    fixture.detectChanges();
    flushInitialLoad();
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const input = page.querySelector<HTMLInputElement>('input[type=file]')!;
    Object.defineProperty(input, 'files', { value: [new File(['2027-04-13,Songkran'], 'holidays.csv')] });

    input.dispatchEvent(new Event('change'));
    const request = httpMock.expectOne(`${API_BASE_URL}/api/public-holidays/import`);
    expect((request.request.body as FormData).get('file')).toMatchObject({ name: 'holidays.csv' });
    request.flush({ success: true, data: { added: 1, skipped: 0, leaveAdjusted: 3 } });
    const reload = await vi.waitFor(() => httpMock.expectOne(`${API_BASE_URL}/api/public-holidays`));
    reload.flush({ success: true, data: [{ id: 'h', date: '2027-04-13', name: 'Songkran', createdAt: '2027-01-01T00:00:00Z' }] });

    await vi.waitFor(() => expect(page.textContent).toContain('Songkran'));
    expect(document.body.textContent).toContain('1 holidays added, 0 were there already. Leave requests that got days back: 3');
  });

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

    // Deactivate user, only after a confirmation
    const togglePromise = fixture.componentInstance.toggleUserStatus(alice);
    await fixture.whenStable();
    httpMock.expectNone(`${API_BASE_URL}/api/admin/users/u-1/status`);
    const dialog = document.querySelector('mat-dialog-container')!;
    expect(dialog.textContent).toContain('Their waiting leave requests are cancelled');
    dialog.querySelector<HTMLButtonElement>('button.danger')!.click();
    const statusReq = await vi.waitFor(() => httpMock.expectOne(`${API_BASE_URL}/api/admin/users/u-1/status`));
    expect(statusReq.request.method).toBe('PATCH');
    expect(statusReq.request.body).toEqual({ isActive: false, replacementManagerUsername: null });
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
