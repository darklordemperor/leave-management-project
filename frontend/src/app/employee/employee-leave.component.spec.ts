import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { provideRouter } from '@angular/router';
import { toDateOnly } from '../shared/date-only';
import { EmployeeLeaveComponent } from './employee-leave.component';

describe('EmployeeLeaveComponent', () => {
  const open = async (
    requests: object[], left: object = { annualDaysLeft: 3, sickDaysLeft: 1 }, { blocked = [] as object[], expiring = [] as object[], drafts = [] as object[] } = {}
  ) => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), provideNativeDateAdapter()]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(EmployeeLeaveComponent);
    fixture.detectChanges();
    // Without the filter a manager would see the team here
    http.expectOne((r) => r.url === '/api/leave-requests' && r.params.get('own') === 'true').flush({ success: true, data: { items: requests, nextCursor: null } });
    http.expectOne((r) => r.url === '/api/leave-availability')
      .flush({ success: true, data: { ...left, maxAwayPerDay: null, fullDays: [] } });
    http.expectOne('/api/blocked-periods').flush({ success: true, data: blocked });
    http.expectOne('/api/leave-drafts').flush({ success: true, data: drafts });
    http.expectOne('/api/overtime-requests').flush({ success: true, data: { items: [], nextCursor: null } });
    http.expectOne('/api/overtime-requests/balance').flush({ success: true, data: { daysLeft: 1.5, expiring } });
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.querySelector('app-skeleton')).toBeNull());
    return { http, fixture, page, form: fixture.componentInstance.form };
  };

  it('says what a request costs before it is sent', async () => {
    const { fixture, page, form } = await open([]);
    const cost = async (values: object) => {
      form.patchValue(values);
      await fixture.whenStable();
      return page.querySelector('.cost')?.textContent;
    };

    // Friday to Monday
    expect(await cost({ startDate: new Date(2027, 2, 5), endDate: new Date(2027, 2, 8) }))
      .toBe('This costs 2 days. You keep 1 annual day.');
    expect(await cost({ leaveType: 'Sick' })).toBe('This costs 2 days, but you have only 1 sick left.');
    expect(await cost({ leaveType: 'Personal' })).toBe('This is 2 days. Personal leave does not use your balance.');

    // The end moves along, so it is never before the start
    form.controls.startDate.setValue(new Date(2027, 2, 10));
    expect(toDateOnly(form.controls.endDate.value)).toBe('2027-03-10');
  });

  it('saves a draft, and sends it later', async () => {
    const draft = { id: 'd1', leaveType: null, startDate: null, endDate: null, halfDay: 'Full', reason: 'Trip', updatedAt: '2027-01-01T00:00:00Z' };
    const { http, fixture, page, form } = await open([], undefined, { drafts: [draft] });
    const click = async (label: string) => {
      [...page.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
      await fixture.whenStable();
    };
    expect(page.querySelector('.drafts')!.textContent).toContain('No type yet');
    expect(page.querySelector('.drafts')!.textContent).toContain('No days yet');

    await click('Open');
    expect(form.value.reason).toBe('Trip');
    form.patchValue({ halfDay: 'Morning', startDate: new Date(2027, 2, 5), endDate: new Date(2027, 2, 8) });
    await click('Save draft');
    const saved = http.expectOne('/api/leave-drafts/d1');
    expect(saved.request.method).toBe('PUT');
    expect(saved.request.body).toEqual({ leaveType: 'Annual', halfDay: 'Morning', startDate: '2027-03-05', endDate: '2027-03-05', reason: 'Trip' });
    saved.flush({ success: true, data: null });
    const full = { ...draft, leaveType: 'Annual', startDate: '2027-03-05', endDate: '2027-03-05', halfDay: 'Morning' };
    (await vi.waitFor(() => http.expectOne('/api/leave-drafts'))).flush({ success: true, data: [full] });
    await vi.waitFor(() => expect(page.querySelector('.drafts')!.textContent).toContain('5 Mar 2027'));
    expect(form.value.reason).toBe('');

    await click('Open');
    await click('Send request');
    const sent = http.expectOne({ method: 'POST', url: '/api/leave-requests' });
    expect(sent.request.body).toMatchObject({ draftId: 'd1', startDate: '2027-03-05', halfDay: 'Morning' });
    sent.flush({ success: true, data: null });
    (await vi.waitFor(() => http.expectOne((r) => r.method === 'GET' && r.url === '/api/leave-requests'))).flush({ success: true, data: { items: [], nextCursor: null } });
    (await vi.waitFor(() => http.expectOne((r) => r.url === '/api/leave-availability'))).flush({ success: true, data: null });
    http.expectOne('/api/overtime-requests/balance').flush({ success: true, data: null });
    (await vi.waitFor(() => http.expectOne('/api/leave-drafts'))).flush({ success: true, data: [] });
    await vi.waitFor(() => expect(page.querySelector('.drafts')).toBeNull());
  });

  it('starts a new draft, and deletes one', async () => {
    const draft = { id: 'd1', leaveType: 'Sick', startDate: '2027-03-05', endDate: null, halfDay: 'Full', reason: '', updatedAt: '2027-01-01T00:00:00Z' };
    const { http, fixture, page } = await open([], undefined, { drafts: [draft] });
    const click = async (label: string) => {
      [...page.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();
      await fixture.whenStable();
    };
    await click('Save as draft');
    http.expectOne({ method: 'POST', url: '/api/leave-drafts' })
      .flush({ success: false, message: 'There can be at most 10 drafts' }, { status: 409, statusText: 'Conflict' });
    await vi.waitFor(() => expect(document.body.textContent).toContain('There can be at most 10 drafts'));

    await click('Open');
    expect(page.textContent).toContain('Start a new request');
    await click('Delete');
    http.expectOne({ method: 'DELETE', url: '/api/leave-drafts/d1' }).flush({ success: true, data: null });
    await vi.waitFor(() => expect(page.querySelector('.drafts')).toBeNull());
    expect(page.textContent).not.toContain('Start a new request');
  });

  it('takes the days of each year from that year', async () => {
    const { fixture, page, form } = await open([], {
      annualDaysLeft: 1, sickDaysLeft: 1, balanceYear: 2027,
      upcomingYears: [{ year: 2028, annualDaysLeft: 10, sickDaysLeft: 5, otherDaysLeft: {} }]
    });
    expect(page.textContent).toContain('For leave in 2028: 10 annual and 5 sick days.');
    const cost = async (start: Date, end: Date) => {
      form.patchValue({ startDate: start, endDate: end });
      await fixture.whenStable();
      const element = page.querySelector('.cost')!;
      return [element.textContent, element.classList.contains('too-much')];
    };

    // Thursday to Tuesday, and Wednesday is the first day in the second one
    expect(await cost(new Date(2027, 11, 31), new Date(2028, 0, 4)))
      .toEqual(['This costs 1 day. You keep 0 annual days. This costs 2 days of 2028. You keep 8 annual days.', false]);
    expect(await cost(new Date(2027, 11, 30), new Date(2028, 0, 3)))
      .toEqual(['This costs 2 days, but you have only 1 annual left. This costs 1 day of 2028. You keep 9 annual days.', true]);
    expect((await cost(new Date(2028, 0, 3), new Date(2028, 0, 3)))[0]).toBe('This costs 1 day of 2028. You keep 9 annual days.');
  });

  it('counts the working days of the employee, and tells about days of last year and the last working day', async () => {
    const { fixture, page, form } = await open([], {
      annualDaysLeft: 9, sickDaysLeft: 1, workingDays: ['Monday', 'Saturday'],
      carriedOverDaysLeft: 2.5, carryOverExpiresOn: '2027-03-31', lastWorkingDay: '2027-06-30'
    });
    form.patchValue({ startDate: new Date(2027, 2, 1), endDate: new Date(2027, 2, 7) });
    await fixture.whenStable();

    expect(page.querySelector('.cost')!.textContent).toBe('This costs 2 days. You keep 7 annual days.');
    expect(page.textContent).toContain('2.5 of the annual days are from last year and are used first. They expire after 31 Mar 2027.');
    expect(page.textContent).toContain('Your last working day is 30 Jun 2027.');
  });

  it('allows only sick leave on the days that HR blocked', async () => {
    const { fixture, page, form } = await open([], undefined, {
      // Thursday to Sunday
      blocked: [{ id: 'b1', startDate: '2099-12-24', endDate: '2099-12-27', department: null, reason: 'Year end' }]
    });
    const error = async (values: object) => {
      form.patchValue({ reason: 'Trip', ...values });
      await fixture.whenStable();
      return [page.querySelector('.form-error')?.textContent ?? null, form.valid];
    };

    expect(await error({ startDate: new Date(2099, 11, 24), endDate: new Date(2099, 11, 24) }))
      .toEqual([expect.stringMatching(/^No leave is possible on 24\s*–\s*27 Dec 2099: Year end$/), false]);
    // Around them is no better, but free days in them cost nothing
    expect((await error({ startDate: new Date(2099, 11, 22), endDate: new Date(2099, 11, 29) }))[0]).toContain('Year end');
    expect(await error({ startDate: new Date(2099, 11, 27), endDate: new Date(2099, 11, 28) })).toEqual([null, true]);
    expect(await error({ leaveType: 'Sick', startDate: new Date(2099, 11, 24), endDate: new Date(2099, 11, 24) })).toEqual([null, true]);
  });

  it('counts only the time off for overtime that is valid long enough', async () => {
    const { fixture, page, form } = await open([], undefined, {
      expiring: [{ expiresOn: '2099-03-03', days: 1 }, { expiresOn: '2099-04-30', days: 0.5 }]
    });
    const cost = async (day: Date) => {
      form.patchValue({ leaveType: 'Compensatory', startDate: day, endDate: day });
      await fixture.whenStable();
      return page.querySelector('.cost')?.textContent;
    };

    expect(page.textContent).toContain('Use 0.5 by 30 Apr 2099');
    expect(await cost(new Date(2099, 2, 3))).toBe('This costs 1 day. You keep 0.5 days off for overtime.');
    expect(await cost(new Date(2099, 2, 4))).toBe('This costs 1 day, but for these dates you have only 0.5 days off for overtime.');
  });

  it('explains what is missing instead of sending', async () => {
    const { http, fixture, page } = await open([]);
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await fixture.whenStable();

    expect(page.textContent).toContain('Say why');
    http.verify();
  });

  it('shows why a request was rejected, and cancels only after a confirmation', async () => {
    const leave = { leaveType: 'Annual', startDate: '2027-03-05', endDate: '2027-03-05', days: 1 };
    const { http, fixture, page } = await open([
      { ...leave, id: 'r1', status: 'Rejected', rejectionReason: 'Too many projects' },
      { ...leave, id: 'r2', status: 'Pending' }
    ]);
    const click = async (root: ParentNode, label: string) => {
      const found = [...root.querySelectorAll('button')].filter((button) => button.textContent?.trim() === label);
      expect(found).toHaveLength(1);
      found[0].click();
      await fixture.whenStable();
    };
    expect(page.textContent).toContain('Why: Too many projects');

    await click(page, 'Cancel request');
    const dialog = document.querySelector('mat-dialog-container')!;
    expect(dialog.textContent).toContain('5 Mar 2027. You get the days back.');
    http.verify();

    await click(dialog, 'Cancel request');
    await vi.waitFor(() => http.expectOne('/api/leave-requests/r2/cancel').flush(null));
    await vi.waitFor(() => expect(page.textContent).toContain('Cancelled'));
  });

  it('asks the manager to cancel approved leave that has not started, with a reason', async () => {
    const leave = { leaveType: 'Annual', status: 'Approved', days: 1 };
    const future = { ...leave, id: 'r1', startDate: '2099-03-05', endDate: '2099-03-05' };
    const { http, fixture, page } = await open([
      future,
      { ...leave, id: 'r2', startDate: '2026-03-05', endDate: '2026-03-05' },
      { ...leave, id: 'r3', startDate: '2099-04-06', endDate: '2099-04-06', cancellationRequestedAt: '2027-01-01T00:00:00Z' }
    ]);
    const buttons = () => [...page.querySelectorAll('button')].filter((button) => button.textContent?.trim() === 'Ask to cancel');
    expect(buttons()).toHaveLength(1);
    expect(page.textContent).toContain('You asked to cancel this leave.');

    buttons()[0].click();
    await fixture.whenStable();
    const dialog = document.querySelector('mat-dialog-container')!;
    const field = dialog.querySelector('textarea')!;
    const submit = async (text: string) => {
      field.value = text;
      field.dispatchEvent(new Event('input'));
      dialog.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      await fixture.whenStable();
    };

    await submit('   ');
    http.verify();
    await submit(' Trip is off ');
    const request = await vi.waitFor(() => http.expectOne('/api/leave-requests/r1/request-cancellation'));
    expect(request.request.body).toEqual({ reason: 'Trip is off' });
    request.flush({ success: true, data: null });
    await vi.waitFor(() => http.expectOne((r) => r.url === '/api/leave-requests').flush({
      success: true, data: { items: [{ ...future, cancellationRequestedAt: '2027-01-01T00:00:00Z' }], nextCursor: null }
    }));
    await vi.waitFor(() => expect(buttons()).toHaveLength(0));
  });

  it('shows the days left and refuses full days, except for sick leave', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), provideNativeDateAdapter()]
    });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(EmployeeLeaveComponent);
    fixture.detectChanges();
    const today = toDateOnly(new Date());
    http.expectOne((r) => r.url === '/api/leave-requests').flush({
      success: true,
      data: {
        items: [{ id: 'r1', leaveType: 'Annual', status: 'Pending', startDate: '2027-03-05', endDate: '2027-03-08', days: 4 }],
        nextCursor: null
      }
    });
    http.expectOne((r) => r.url === '/api/leave-availability' && r.params.get('from') === today).flush({
      success: true,
      data: { annualDaysLeft: 7, sickDaysLeft: 4, maxAwayPerDay: 2, fullDays: [today] }
    });
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const form = fixture.componentInstance.form;
    form.controls.reason.setValue('Holiday');
    await fixture.whenStable();

    // What the request really cost, also when it is from before weekends were free
    expect(page.textContent).toMatch(/5\s*–\s*8 Mar 2027 · 4\sdays/);
    expect(page.textContent).toContain('You have 7 annual and 4 sick days left.');
    expect(page.textContent).toContain('This day is full');
    expect(form.valid).toBe(false);

    form.controls.leaveType.setValue('Sick');
    await fixture.whenStable();
    expect(page.textContent).not.toContain('This day is full');
    expect(form.valid).toBe(true);

    form.controls.leaveType.setValue('Annual');
    const tomorrow = new Date();
    tomorrow.setDate(tomorrow.getDate() + 1);
    form.patchValue({ startDate: tomorrow, endDate: tomorrow });
    await fixture.whenStable();
    expect(page.textContent).toContain('at most 2 of your team can be away');
    expect(form.valid).toBe(true);
  });
});
