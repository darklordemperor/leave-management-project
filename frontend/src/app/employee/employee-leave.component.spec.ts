import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideNativeDateAdapter } from '@angular/material/core';
import { toDateOnly } from '../shared/date-only';
import { EmployeeLeaveComponent } from './employee-leave.component';

describe('EmployeeLeaveComponent', () => {
  it('shows the days left and refuses full days, except for sick leave', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideNativeDateAdapter()]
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
    expect(page.textContent).toContain('2027-03-05 to 2027-03-08 · 4 days');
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
