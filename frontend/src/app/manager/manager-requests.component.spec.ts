import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { API_BASE_URL } from '../core/api';
import { LeaveDecisionsComponent } from '../shared/leave-decisions.component';
import { ManagerRequestsComponent } from './manager-requests.component';

const OVERTIME = `${API_BASE_URL}/api/overtime-requests?toDecide=true`;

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
    httpMock.expectOne(OVERTIME).flush({ success: true, data: { items: [], nextCursor: null } });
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

  it('approves several requests at once and says which were not', async () => {
    const fixture = TestBed.createComponent(ManagerRequestsComponent);
    fixture.detectChanges();
    httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`).flush({ success: true, data: { maxAwayPerDay: null } });
    httpMock.expectOne(OVERTIME).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne(`${API_BASE_URL}/api/team/delegations`).flush({ success: true, data: [] });
    const waits = (id: string, status = 'Pending') => ({
      id, employeeName: `Bob ${id}`, leaveType: 'Annual', startDate: '2027-05-03', endDate: '2027-05-03', days: 1, reason: 'Vacation',
      status, version: 7
    });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-requests`)
      .flush({ success: true, data: { items: [waits('r1'), waits('r2'), waits('r3'), waits('r4', 'Approved')], nextCursor: null } });
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.querySelectorAll('tbody input[type=checkbox]')).toHaveLength(3));
    const boxes = () => page.querySelectorAll<HTMLInputElement>('input[type=checkbox]');
    expect(boxes()[1].getAttribute('aria-label')).toBe('Select the request of Bob r1, 3 May 2027');

    // All of them, and then not the third
    boxes()[0].click();
    await fixture.whenStable();
    boxes()[3].click();
    await fixture.whenStable();
    [...page.querySelectorAll('button')].find((button) => button.textContent?.trim() === 'Approve selected (2)')!.click();
    const request = httpMock.expectOne(`${API_BASE_URL}/api/leave-requests/approve`);
    expect(request.request.body).toEqual({ requests: [{ id: 'r1', version: 7 }, { id: 'r2', version: 7 }] });
    request.flush({ success: true, data: [
      { id: 'r1', approved: true },
      { id: 'r2', approved: false, message: 'This leave needs an attachment before it can be approved', code: 'ATTACHMENT_REQUIRED' }
    ] });

    await vi.waitFor(() => expect(page.querySelector('[role=alert]')?.textContent)
      .toContain('Bob r2, 3 May 2027: This leave needs an attachment before it can be approved'));
    expect(page.querySelector('tbody')!.textContent).not.toContain('Bob r1');
    expect(page.textContent).not.toContain('Approve selected');
    expect(document.body.textContent).toContain('1 requests approved');
  });

  it('leaves long leave to HR after the manager approved it', async () => {
    const fixture = TestBed.createComponent(ManagerRequestsComponent);
    fixture.detectChanges();
    httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`).flush({ success: true, data: { maxAwayPerDay: null } });
    httpMock.expectOne(OVERTIME).flush({ success: true, data: { items: [], nextCursor: null } });
    httpMock.expectOne(`${API_BASE_URL}/api/team/delegations`).flush({ success: true, data: [] });
    httpMock.expectOne((r) => r.url === `${API_BASE_URL}/api/leave-requests`).flush({ success: true, data: { items: [{
      id: 'r1', employeeName: 'Bob Dev', leaveType: 'Annual', startDate: '2027-05-03', endDate: '2027-05-14', days: 10, reason: 'Trip',
      status: 'Pending', version: 7, managerApprovedAt: '2027-01-01T00:00:00Z', commentCount: 2
    }], nextCursor: null } });
    const page: HTMLElement = fixture.nativeElement;
    await vi.waitFor(() => expect(page.textContent).toContain('Waiting for HR'));

    const labels = [...page.querySelectorAll('tbody button')].map((button) => button.textContent?.trim());
    expect(labels).toEqual(['Comments (2)']);
    expect(page.querySelector('tbody input[type=checkbox]')).toBeNull();
  });

  it('loads team limit, delegations, and pending requests, and updates the team limit', async () => {
    const fixture = TestBed.createComponent(ManagerRequestsComponent);
    fixture.detectChanges();

    httpMock.expectOne(`${API_BASE_URL}/api/team/leave-limit`).flush({ success: true, data: { maxAwayPerDay: 2 } });
    httpMock.expectOne(OVERTIME).flush({ success: true, data: { items: [], nextCursor: null } });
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
