import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { API_BASE_URL } from '../core/api';
import { LeaveDecisionsComponent } from '../shared/leave-decisions.component';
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

  it('lists who asks to cancel approved leave, and cancels or keeps it', async () => {
    const fixture = TestBed.createComponent(ManagerRequestsComponent);
    fixture.detectChanges();
    httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`).flush({ success: true, data: { maxAwayPerDay: null } });
    httpMock.expectOne(`${API_BASE_URL}/api/team/delegations`).flush({ success: true, data: [] });
    const list = (items: object[]) =>
      httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-requests`).flush({ success: true, data: { items, nextCursor: null } });
    list([]);

    const decisions: LeaveDecisionsComponent = fixture.debugElement.query(By.directive(LeaveDecisionsComponent)).componentInstance;
    decisions.setStatusFilter('CancellationRequested');
    const filtered = httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-requests`);
    expect(filtered.request.params.get('cancellationRequested')).toBe('true');
    expect(filtered.request.params.has('status')).toBe(false);
    const asks = (id: string) => ({
      id, employeeName: 'Bob Dev', leaveType: 'Annual', startDate: '2099-05-04', endDate: '2099-05-04', days: 1, reason: 'Vacation',
      status: 'Approved', version: 7, cancellationRequestedAt: '2027-01-01T00:00:00Z', cancellationReason: 'Trip is off'
    });
    filtered.flush({ success: true, data: { items: [asks('r1'), asks('r2')], nextCursor: null } });

    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.textContent).toContain('Asks to cancel: Trip is off'));
    const click = (label: string) =>
      [...page.querySelectorAll('button')].find((button) => button.textContent?.trim() === label)!.click();

    click('Cancel leave');
    httpMock.expectOne(`${API_BASE_URL}/api/leave-requests/r1/cancellation/approve?version=7`).flush({ success: true, data: null });
    await vi.waitFor(() => list([asks('r2')]));
    await vi.waitFor(() => expect(page.querySelectorAll('.asks-to-cancel')).toHaveLength(1));

    click('Keep leave');
    httpMock.expectOne(`${API_BASE_URL}/api/leave-requests/r2/cancellation/decline?version=7`).flush({ success: true, data: null });
    await vi.waitFor(() => list([]));
    await vi.waitFor(() => expect(page.querySelectorAll('.asks-to-cancel')).toHaveLength(0));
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
