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
      const role = req.request.params.get('role');
      req.flush({ success: true, data: { items: users.filter((user) => !role || user.role === role), nextCursor: null } });
    }
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/activity-logs`).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/invitations`).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/public-holidays`).flush({ success: true, data: [] });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/rollovers`).flush({ success: true, data: [] });
    // The card of the leave types loads them once, and not again with the rest
    httpMock.match(`${API_BASE_URL}/api/leave-types`).forEach((req) => req.flush({ success: true, data: null }));
    httpMock.match(`${API_BASE_URL}/api/departments`).forEach((req) => req.flush({ success: true, data: [] }));
    for (const list of ['webhooks', 'activity-archives']) {
      httpMock.match(`${API_BASE_URL}/api/${list}`).forEach((req) => req.flush({ success: true, data: [] }));
    }
    httpMock.match(`${API_BASE_URL}/api/failed-events`).forEach((req) => req.flush({ success: true, data: { items: [], nextCursor: null } }));
    httpMock.match(`${API_BASE_URL}/api/blocked-periods`).forEach((req) => req.flush({ success: true, data: [] }));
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
    expect(changed.request.body).toEqual({ firstName: 'Mina', lastName: 'New', department: 'Ops', employedSince: null });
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
    const input = page.querySelector<HTMLInputElement>('input[type=file][accept=".csv,.ics"]')!;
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

  describe('with somebody in the list', () => {
    const eli: AdminUser = {
      id: 'e1', username: 'eli', role: 'Employee', firstName: 'Eli', lastName: 'Employee', department: 'Ops',
      createdAt: '2027-01-01T00:00:00Z', annualLeaveBalance: 7.5, sickLeaveBalance: 5, isActive: true,
      workingDays: ['Monday', 'Tuesday'], lastWorkingDay: '2027-06-30', annualDaysTooMany: 1.5
    };
    const mina: AdminUser = { id: 'm1', username: 'mina', role: 'Manager', createdAt: '2027-01-01T00:00:00Z', isActive: true };
    const max: AdminUser = { ...mina, id: 'm2', username: 'max' };

    async function open() {
      const fixture = TestBed.createComponent(AdminUsersComponent);
      fixture.detectChanges();
      flushInitialLoad([eli, mina, max]);
      const page: HTMLElement = fixture.nativeElement;
      await vi.waitFor(() => expect(page.textContent).toContain('eli'));
      const dialog = async () => {
        await fixture.whenStable();
        return [...document.querySelectorAll<HTMLElement>('mat-dialog-container')].at(-1)!;
      };
      const click = (root: ParentNode, label: string) =>
        [...root.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
      const request = (path: string) => vi.waitFor(() => httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/admin/${path}`));
      const refused = { status: 400, statusText: 'Bad Request' };
      return { fixture, page, dialog, click, request, refused, component: fixture.componentInstance };
    }

    it('shows who leaves, and changes the last working day', async () => {
      const { page, dialog, click, request, component } = await open();
      expect(page.textContent).toContain('Last working day: 30 Jun 2027');
      expect(page.textContent).toContain('Annual days used too many: 1.5');

      const saving = component.changeLastWorkingDay(eli);
      click(await dialog(), 'Save');
      const saved = await request('users/e1/last-working-day');
      expect(saved.request.body).toEqual({ lastWorkingDay: '2027-06-30', replacementManagerUsername: null });
      saved.flush({ success: true, data: {
        lastWorkingDay: '2027-06-30', cancelledRequests: 2, shortenedRequests: 1, annualDaysLeft: 0, annualDaysTooMany: 1.5
      } });
      await vi.waitFor(() => flushInitialLoad([eli]));
      await saving;
      expect(document.body.textContent)
        .toContain('Requests cancelled: 2, shortened: 1. Annual days left: 0. Annual days used too many: 1.5');

      const removing = component.changeLastWorkingDay(eli);
      click(await dialog(), 'They stay');
      const removed = await request('users/e1/last-working-day');
      expect(removed.request.body).toEqual({ lastWorkingDay: null, replacementManagerUsername: null });
      removed.flush({ success: true, data: null });
      await vi.waitFor(() => flushInitialLoad([eli]));
      await removing;
    });

    it('changes the working days, but not to none', async () => {
      const { fixture, dialog, click, request, refused, component } = await open();
      const saving = component.changeWorkingDays(eli);
      const days = await dialog();
      const boxes = [...days.querySelectorAll<HTMLInputElement>('input[type=checkbox]')];
      expect(boxes.map((box) => box.checked)).toEqual([true, true, false, false, false, false, false]);
      boxes[0].click();
      boxes[1].click();
      await fixture.whenStable();
      click(days, 'Save');
      expect(days.textContent).toContain('Choose at least one day');
      boxes[6].click();
      await fixture.whenStable();
      click(days, 'Save');
      const saved = await request('users/e1/working-days');
      expect(saved.request.body).toEqual({ workingDays: ['Sunday'] });
      saved.flush({ success: false, message: 'Resource not found' }, refused);
      await saving;
    });

    it('makes an employee a manager, and a manager an employee whose team somebody takes over', async () => {
      const { fixture, dialog, click, request, refused, component } = await open();
      const promoting = component.changeRole(eli);
      click(await dialog(), 'Change role');
      const promoted = await request('users/e1/role');
      expect(promoted.request.body).toEqual({ role: 'Manager', managerUsername: null, replacementManagerUsername: null });
      promoted.flush({ success: false, message: 'This account is deactivated.' }, refused);
      await promoting;

      const changing = component.changeRole(mina);
      const form = await dialog();
      form.querySelector<HTMLElement>('mat-select')!.click();
      await fixture.whenStable();
      const options = [...document.querySelectorAll<HTMLElement>('mat-option')];
      expect(options.map((option) => option.textContent?.trim().split(' ')[0])).toEqual(['Nobody:', 'max']);
      options[1].click();
      await fixture.whenStable();
      click(form, 'Change role');
      const changed = await request('users/m1/role');
      expect(changed.request.body).toEqual({ role: 'Employee', managerUsername: null, replacementManagerUsername: 'max' });
      changed.flush({ success: false, message: 'This account is deactivated.' }, refused);
      await changing;
    });

    it('runs a rollover only after its preview, and not with conflicts', async () => {
      const { dialog, click, request, refused, component } = await open();
      const person = {
        userId: 'e1', name: 'Eli Employee', department: 'Ops', annualDaysNow: 7.5, carriedOverDays: 5, lostDays: 2.5,
        annualDaysBooked: 0, newAnnualDays: 15, newSickDays: 5, conflicts: [] as string[]
      };
      const preview = (people: object[]) => ({ success: true, data: { year: 2028, alreadyCompleted: false, people } });

      const conflicted = component.previewRollover();
      (await request('rollover/preview')).flush(preview([{ ...person, newAnnualDays: -1, conflicts: ['Annual'] }]));
      const conflict = await vi.waitFor(async () => {
        const found = await dialog();
        expect(found.textContent).toContain('Too much booked: Annual');
        return found;
      });
      expect(conflict.textContent).not.toContain('Run rollover');
      click(conflict, 'Close');
      await conflicted;

      const running = component.previewRollover();
      (await request('rollover/preview')).flush(preview([person]));
      await vi.waitFor(async () => click(await dialog(), 'Run rollover'));
      const run = await request('rollover');
      expect(run.request.body).toMatchObject({ annualEntitlement: 10, maxCarryOverDays: 5 });
      run.flush({ success: false, message: 'Invalid rollover parameters' }, refused);
      await running;
    });

    it('checks a file of people before it creates the invitations', async () => {
      const { page, dialog, click, request } = await open();
      const choose = () => {
        const input = page.querySelector<HTMLInputElement>('input[type=file][accept=".csv"]')!;
        Object.defineProperty(input, 'files', { value: [new File(['x'], 'people.csv')], configurable: true });
        input.dispatchEvent(new Event('change'));
      };
      const row = { line: 1, name: 'Jane Doe', role: 'Employee', managerUsername: 'mina', error: null as string | null };

      choose();
      (await request('invitations/import')).flush({ success: true, data: {
        rows: [row, { ...row, line: 2, role: 'Boss', error: 'Role must be Manager or Employee.' }], created: [] } });
      const wrong = await vi.waitFor(async () => {
        const found = await dialog();
        expect(found.textContent).toContain('Lines with a problem: 1');
        return found;
      });
      expect(wrong.textContent).not.toContain('Create invitations');
      click(wrong, 'Close');
      await vi.waitFor(() => expect(document.querySelector('mat-dialog-container')).toBeNull());

      choose();
      const check = await request('invitations/import');
      expect(check.request.params.get('checkOnly')).toBe('true');
      check.flush({ success: true, data: { rows: [row], created: [] } });
      await vi.waitFor(async () => click(await dialog(), 'Create invitations'));
      const create = await request('invitations/import');
      expect(create.request.params.get('checkOnly')).toBe('false');
      create.flush({ success: true, data: { rows: [row], created: [
        { id: 'i1', code: 'INV-1', role: 'Employee', name: 'Jane Doe', createdAt: '2027-01-01T00:00:00Z', expiresAt: '2027-01-08T00:00:00Z' }
      ] } });
      await vi.waitFor(() => expect(page.textContent).toContain('INV-1'));
      expect(page.textContent).toContain('Jane Doe');
    });

    it('asks before a policy deletes files', async () => {
      const { dialog, click, component } = await open();
      const url = `${API_BASE_URL}/api/leave-policy`;
      component.policyForm.patchValue({ carryOverExpiry: '3-31' });
      await component.savePolicy();
      httpMock.expectNone({ method: 'PUT', url });

      component.policyForm.patchValue({ carryOverExpiry: '03-31', attachmentRetentionMonths: 24, activityLogRetentionMonths: 36 });
      const saving = component.savePolicy();
      const question = await dialog();
      expect(question.textContent).toContain('ended more than 24 months ago');
      httpMock.expectNone({ method: 'PUT', url });
      click(question, 'Save policy');
      const saved = await vi.waitFor(() => httpMock.expectOne({ method: 'PUT', url }));
      expect(saved.request.body).toMatchObject({ carryOverExpiry: '03-31', attachmentRetentionMonths: 24, notificationRetentionMonths: 0, activityLogRetentionMonths: 36 });
      saved.flush({ success: true, data: null });
      await saving;
    });

    it('saves years of service, part-time days, and the second approval', async () => {
      const { page, fixture, click, component } = await open();
      const url = `${API_BASE_URL}/api/leave-policy`;
      click(page, 'Add a step');
      await fixture.whenStable();
      // An empty step is not sent
      await component.savePolicy();
      httpMock.expectNone({ method: 'PUT', url });

      component.policyForm.patchValue({ serviceSteps: [{ years: 3, extraDays: 1 }], scaleByWorkingDays: true, secondApprovalDays: 5 });
      const saving = component.savePolicy();
      const saved = httpMock.expectOne({ method: 'PUT', url });
      expect(saved.request.body).toMatchObject({
        serviceSteps: [{ years: 3, extraDays: 1 }], scaleByWorkingDays: true, secondApprovalDays: 5, compensatoryDaysValidFor: 90
      });
      saved.flush({ success: true, data: null });
      await saving;

      page.querySelector<HTMLButtonElement>('button[aria-label="Remove step 1"]')!.click();
      expect(component.serviceSteps).toHaveLength(0);
    });
  });
});
