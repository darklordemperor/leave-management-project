import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AdminReportsComponent } from './admin-reports.component';
import { AdminSystemComponent } from './admin-system.component';
import { ApiKeysComponent } from './api-keys.component';
import { LeavePolicyComponent } from './leave-policy.component';
import { PublicHolidaysComponent } from './public-holidays.component';
import { YearlyRolloverComponent } from './yearly-rollover.component';

/** The cards of the tabs with the rules, reports, and connections. */
describe('admin tabs', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  /** Opens it, and answers what it loads at the start. */
  function open<T>(type: Type<T>, answers: Record<string, unknown>) {
    const fixture = TestBed.createComponent(type);
    fixture.detectChanges();
    for (const [url, data] of Object.entries(answers)) {
      http.expectOne({ method: 'GET', url }).flush({ success: true, data });
    }
    if (Object.keys(answers).length > 0) {
      http.verify();
    }
    const page: HTMLElement = fixture.nativeElement;
    const dialog = async () => {
      await fixture.whenStable();
      return [...document.querySelectorAll<HTMLElement>('mat-dialog-container')].at(-1)!;
    };
    const click = (root: ParentNode, label: string) =>
      [...root.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
    const request = (url: string) => vi.waitFor(() => http.expectOne(url));
    return { fixture, page, dialog, click, request, component: fixture.componentInstance };
  }

  const nothing = { items: [], nextCursor: null };
  const policy = { defaultAnnualDays: 12, defaultSickDays: 30, annualMinNoticeDays: 0, sickAttachmentThresholdDays: 0, updatedAt: '2027-01-01T00:00:00Z' };
  const refused = { status: 400, statusText: 'Bad Request' };

  it('imports a file of holidays and shows them', async () => {
    const { page } = open(PublicHolidaysComponent, { '/api/public-holidays': [] });
    const input = page.querySelector<HTMLInputElement>('input[type=file][accept=".csv,.ics"]')!;
    Object.defineProperty(input, 'files', { value: [new File(['2027-04-13,Songkran'], 'holidays.csv')] });

    input.dispatchEvent(new Event('change'));
    const request = http.expectOne(`/api/public-holidays/import`);
    expect((request.request.body as FormData).get('file')).toMatchObject({ name: 'holidays.csv' });
    request.flush({ success: true, data: { added: 1, skipped: 0, leaveAdjusted: 3 } });
    const reload = await vi.waitFor(() => http.expectOne(`/api/public-holidays`));
    reload.flush({ success: true, data: [{ id: 'h', date: '2027-04-13', name: 'Songkran', createdAt: '2027-01-01T00:00:00Z' }] });

    await vi.waitFor(() => expect(page.textContent).toContain('Songkran'));
    expect(document.body.textContent).toContain('1 holidays added, 0 were there already. Leave requests that got days back: 3');
  });

  it('runs a rollover only after its preview, and not with conflicts', async () => {
    const { dialog, click, request, component } = open(YearlyRolloverComponent, { '/api/admin/rollovers': [], '/api/leave-policy': policy });
    const person = {
      userId: 'e1', name: 'Eli Employee', department: 'Ops', annualDaysNow: 7.5, carriedOverDays: 5, lostDays: 2.5,
      annualDaysBooked: 0, newAnnualDays: 15, newSickDays: 5, conflicts: [] as string[]
    };
    const preview = (people: object[]) => ({ success: true, data: { year: 2028, alreadyCompleted: false, people } });

    await vi.waitFor(() => expect(component.rolloverForm.value.annualEntitlement).toBe(12));
    const conflicted = component.previewRollover();
    (await request('/api/admin/rollover/preview')).flush(preview([{ ...person, newAnnualDays: -1, conflicts: ['Annual'] }]));
    const conflict = await vi.waitFor(async () => {
      const found = await dialog();
      expect(found.textContent).toContain('Too much booked: Annual');
      return found;
    });
    expect(conflict.textContent).not.toContain('Run rollover');
    click(conflict, 'Close');
    await conflicted;

    const running = component.previewRollover();
    (await request('/api/admin/rollover/preview')).flush(preview([person]));
    await vi.waitFor(async () => click(await dialog(), 'Run rollover'));
    const run = await request('/api/admin/rollover');
    expect(run.request.body).toMatchObject({ annualEntitlement: 12, maxCarryOverDays: 5, sickEntitlement: 30 });
    run.flush({ success: false, message: 'Invalid rollover parameters' }, refused);
    await running;
  });

  it('asks before a policy deletes files', async () => {
    const { dialog, click, component } = open(LeavePolicyComponent, { '/api/leave-policy': policy });
    await vi.waitFor(() => expect(component.policyForm.value.defaultAnnualDays).toBe(12));
    const url = `/api/leave-policy`;
    component.policyForm.patchValue({ carryOverExpiry: '3-31' });
    await component.savePolicy();
    http.expectNone({ method: 'PUT', url });

    component.policyForm.patchValue({ carryOverExpiry: '03-31', attachmentRetentionMonths: 24, activityLogRetentionMonths: 36 });
    const saving = component.savePolicy();
    const question = await dialog();
    expect(question.textContent).toContain('ended more than 24 months ago');
    http.expectNone({ method: 'PUT', url });
    click(question, 'Save policy');
    const saved = await vi.waitFor(() => http.expectOne({ method: 'PUT', url }));
    expect(saved.request.body).toMatchObject({ carryOverExpiry: '03-31', attachmentRetentionMonths: 24, notificationRetentionMonths: 0, activityLogRetentionMonths: 36 });
    saved.flush({ success: true, data: null });
    await saving;
  });

  it('saves years of service, part-time days, and the second approval', async () => {
    const { page, fixture, click, component } = open(LeavePolicyComponent, { '/api/leave-policy': policy });
    await vi.waitFor(() => expect(component.policyForm.value.defaultAnnualDays).toBe(12));
    const url = `/api/leave-policy`;
    click(page, 'Add a step');
    await fixture.whenStable();
    // An empty step is not sent
    await component.savePolicy();
    http.expectNone({ method: 'PUT', url });

    component.policyForm.patchValue({ serviceSteps: [{ years: 3, extraDays: 1 }], scaleByWorkingDays: true, secondApprovalDays: 5 });
    const saving = component.savePolicy();
    const saved = http.expectOne({ method: 'PUT', url });
    expect(saved.request.body).toMatchObject({
      serviceSteps: [{ years: 3, extraDays: 1 }], scaleByWorkingDays: true, secondApprovalDays: 5, compensatoryDaysValidFor: 90
    });
    saved.flush({ success: true, data: null });
    await saving;

    page.querySelector<HTMLButtonElement>('button[aria-label="Remove step 1"]')!.click();
    expect(component.serviceSteps).toHaveLength(0);
  });

  it('saves no policy before the saved one is there', async () => {
    const { page, component } = open(LeavePolicyComponent, {});
    expect(component.policyForm.disabled).toBe(true);
    expect(page.querySelector<HTMLButtonElement>('button[type=submit]')!.disabled).toBe(true);
    http.expectOne('/api/leave-policy').flush(null, { status: 503, statusText: 'Unavailable' });
    await vi.waitFor(() => expect(page.textContent).toContain('This could not be loaded.'));
    expect(component.policyForm.disabled).toBe(true);
  });

  it('exports CSV files in the language of the user', async () => {
    const { component } = open(AdminReportsComponent, {
      '/api/admin/activity-logs': { items: [
        { id: 'a', actorUsername: 'mina', action: 'LeaveApproved', message: 'Manager approved leave request from 2027-01-18 to 2027-01-19.', createdAt: '2027-01-02T03:00:00Z' }
      ], nextCursor: 'next' },
      '/api/activity-archives': [],
      '/api/admin/login-history': { items: [{ id: 'l', username: 'eli', succeeded: true, createdAt: '2027-01-02T03:00:00Z' }], nextCursor: null }
    });

    // CSV export includes lang query param
    const originalCreateObjectURL = URL.createObjectURL;
    const originalRevokeObjectURL = URL.revokeObjectURL;
    URL.createObjectURL = vi.fn(() => 'blob:test');
    URL.revokeObjectURL = vi.fn();
    try {
      const csvPromise = component.downloadCsv('leave-requests.csv');
      const csvReq = http.expectOne((r) => r.url === `/api/admin/reports/leave-requests.csv`);
      expect(csvReq.request.params.get('lang')).toBe('en');
      csvReq.flush(new Blob(['\ufeffId\n']));
      await csvPromise;
    } finally {
      URL.createObjectURL = originalCreateObjectURL;
      URL.revokeObjectURL = originalRevokeObjectURL;
    }
  });

  it('shows the activity, and more of it', async () => {
    const log = (id: string, message: string) => ({ id, actorUsername: 'mina', action: 'LeaveApproved', message, createdAt: '2027-01-02T03:00:00Z' });
    const { page, click } = open(AdminReportsComponent, {
      '/api/admin/activity-logs': { items: [log('a', 'On 2027-01-18')], nextCursor: 'next' },
      '/api/activity-archives': [],
      '/api/admin/login-history': { items: [{ id: 'l', username: 'eli', succeeded: true, createdAt: '2027-01-02T03:00:00Z' }], nextCursor: null }
    });
    await vi.waitFor(() => expect(page.textContent).toContain('On 18 Jan 2027'));
    expect(page.textContent).toContain('Leave Approved');
    expect(page.querySelector('app-login-history')!.textContent).toContain('eli');

    click(page, 'Load more');
    http.expectOne('/api/admin/activity-logs?cursor=next').flush({ success: true, data: { items: [log('b', 'Older')], nextCursor: null } });
    await vi.waitFor(() => expect(page.textContent).toContain('Older'));
  });

  it('loads only the connections in their tab', () => {
    const { page } = open(AdminSystemComponent, { '/api/admin/api-keys': [], '/api/webhooks': [], '/api/failed-events': nothing });
    // Failed events only show up when there are some
    expect([...page.querySelectorAll('h2')].map((title) => title.textContent))
      .toEqual(['Keys for other systems', 'Messages to other systems (webhooks)']);
  });

  it('shows a new key once, and deletes one after a question', async () => {
    const key = { id: 'k1', name: 'Payroll', start: 'leave_abcdef', createdAt: '2027-01-01T00:00:00Z', expiresAt: '2026-12-31T00:00:00Z', lastUsedAt: null };
    const { page, fixture, click, dialog, component } = open(ApiKeysComponent, { '/api/admin/api-keys': [] });
    const add = { method: 'POST', url: '/api/admin/api-keys' };
    click(page, 'Add key');
    http.expectNone(add);

    component.form.setValue({ name: ' Payroll ', expiresOn: '' });
    click(page, 'Add key');
    const added = http.expectOne(add);
    expect(added.request.body).toEqual({ name: 'Payroll', expiresOn: null });
    added.flush({ success: true, data: { apiKey: key, key: 'leave_abcdef0123' } });
    (await vi.waitFor(() => http.expectOne({ method: 'GET', url: add.url }))).flush({ success: true, data: [key] });
    await vi.waitFor(() => expect(page.textContent).toContain('leave_abcdef…'));
    expect(page.querySelector('.secret')!.textContent).toContain('leave_abcdef0123');
    expect(page.textContent).toContain('Never');
    expect(page.textContent).toContain('(Expired)');
    click(page, 'I saved it');
    await fixture.whenStable();
    expect(page.textContent).not.toContain('leave_abcdef0123');

    click(page, 'Delete');
    const question = await dialog();
    expect(question.textContent).toContain('Delete Payroll?');
    click(question, 'Delete');
    (await vi.waitFor(() => http.expectOne({ method: 'DELETE', url: `${add.url}/k1` }))).flush({ success: false, message: 'Resource not found' }, refused);
    await vi.waitFor(() => expect(document.body.textContent).toContain('Resource not found'));
  });
});
