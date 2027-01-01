import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from '../core/api';
import { TeamCalendarComponent } from './team-calendar.component';

describe('TeamCalendarComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [TeamCalendarComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads team calendar entries and public holidays and shifts months', async () => {
    const fixture = TestBed.createComponent(TeamCalendarComponent);
    fixture.detectChanges();

    const initialReq = httpMock.expectOne((r) => r.url.startsWith(`${API_BASE_URL}/api/team/calendar`));
    const firstMonth = fixture.componentInstance.currentMonth();
    const dayInMonth = `${firstMonth.getFullYear()}-${String(firstMonth.getMonth() + 1).padStart(2, '0')}-15`;

    initialReq.flush({
      success: true,
      data: {
        entries: [
          {
            id: 'e1',
            employeeId: 'u1',
            employeeName: 'Ada Lovelace',
            leaveType: 'Annual',
            startDate: dayInMonth,
            endDate: dayInMonth,
            days: 1,
            halfDay: 'Full',
            status: 'Approved'
          }
        ],
        holidays: [{ id: 'h1', date: dayInMonth, name: 'Founders Day', createdAt: '2027-01-01T00:00:00Z' }]
      }
    });

    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance.cells()).toHaveLength(42);
    expect(fixture.nativeElement.textContent).toContain('Ada Lovelace');
    expect(fixture.nativeElement.textContent).toContain('Founders Day');

    fixture.componentInstance.shiftMonth(1);
    const nextReq = httpMock.expectOne((r) => r.url.startsWith(`${API_BASE_URL}/api/team/calendar`));
    nextReq.flush({ success: true, data: { entries: [], holidays: [] } });
    await fixture.whenStable();
    expect(fixture.componentInstance.currentMonth().getMonth()).toBe((firstMonth.getMonth() + 1) % 12);
  });
});
