import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { API_BASE_URL } from '../core/api';
import { ManagerRequestsComponent } from './manager-requests.component';

describe('ManagerRequestsComponent', () => {
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [ManagerRequestsComponent],
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    httpMock.verify();
  });

  it('loads team limit, delegations, and pending requests, and updates the team limit', async () => {
    const fixture = TestBed.createComponent(ManagerRequestsComponent);
    fixture.detectChanges();

    httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`).flush({ success: true, data: { maxAwayPerDay: 2 } });
    httpMock.expectOne(`${API_BASE_URL}/api/team/delegations`).flush({ success: true, data: [] });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-requests`).flush({
      success: true,
      data: {
        items: [
          {
            id: 'r1',
            employeeId: 'e1',
            employeeName: 'Bob Dev',
            leaveType: 'Annual',
            startDate: '2027-05-03',
            endDate: '2027-05-04',
            days: 2,
            reason: 'Vacation',
            status: 'Pending',
            createdAt: '2027-04-01T00:00:00Z',
            updatedAt: '2027-04-01T00:00:00Z',
            expiresAt: '2027-05-01T00:00:00Z',
            version: 1
          }
        ],
        nextCursor: null
      }
    });

    await Promise.resolve();
    await Promise.resolve();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(fixture.componentInstance.limit.value).toBe(2);
    expect(fixture.nativeElement.textContent).toContain('Bob Dev');

    fixture.componentInstance.limit.setValue(3);
    const savePromise = fixture.componentInstance.saveLimit(new Event('submit'));
    const putReq = httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`);
    expect(putReq.request.method).toBe('PUT');
    expect(putReq.request.body).toEqual({ maxAwayPerDay: 3 });
    putReq.flush({ success: true, data: { maxAwayPerDay: 3 } });
    await savePromise;
  });
});
