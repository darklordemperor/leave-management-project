import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AuthStore } from '../core/auth.store';
import { AuthSession, UserRole } from '../core/models';
import { DashboardComponent } from './dashboard.component';

const leave = { employeeName: 'Anna Wong', leaveType: 'Annual', days: 1 };

describe('DashboardComponent', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<DashboardComponent>;

  const open = (role: UserRole) => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    http = TestBed.inject(HttpTestingController);
    TestBed.inject(AuthStore).session.set({ username: 'ada', role } as AuthSession);
    fixture = TestBed.createComponent(DashboardComponent);
    fixture.detectChanges();
  };
  const answer = (path: string, data: unknown) =>
    vi.waitFor(() => http.expectOne((request) => request.urlWithParams.startsWith(path)).flush({ success: true, data }));
  const text = async () => {
    await fixture.whenStable();
    return (fixture.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
  };

  it('says that the company account is connected, once', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(), provideHttpClientTesting(), provideRouter([{ path: 'dashboard', component: DashboardComponent }])
      ]
    });
    const harness = await RouterTestingHarness.create('/dashboard?company=LINKED');
    await harness.fixture.whenStable();
    expect(document.body.textContent).toContain('Your company account is connected');
    expect(TestBed.inject(Router).url).toBe('/dashboard');
  });

  it('shows employees what is left and their next leave first', async () => {
    open('Employee');
    await answer('/api/leave-availability', { annualDaysLeft: 7, sickDaysLeft: 4, maxAwayPerDay: null, fullDays: [] });
    await answer('/api/leave-requests?dateFrom=', {
      items: [
        { ...leave, id: 'r3', status: 'Rejected', startDate: '2027-01-04', endDate: '2027-01-04' },
        { ...leave, id: 'r2', status: 'Pending', startDate: '2027-03-01', endDate: '2027-03-01' },
        { ...leave, id: 'r1', status: 'Approved', startDate: '2027-02-01', endDate: '2027-02-01' }
      ],
      nextCursor: null
    });

    const page = await text();
    expect(page).toContain('7annual days left');
    expect(page).toContain('4sick days left');
    expect(page).toContain('1waiting for an answer');
    expect(page).toMatch(/1 Feb 2027.*1 Mar 2027/);
    expect(page).not.toContain('4 Jan 2027');
  });

  it('shows skeletons instead of numbers that are not known yet', async () => {
    open('Manager');
    const page: HTMLElement = fixture.nativeElement;
    expect(page.querySelectorAll('app-stat app-skeleton')).toHaveLength(3);
    expect(page.querySelectorAll('app-skeleton-list')).toHaveLength(2);
    // It once said this before the answer was there
    expect(page.textContent).not.toContain('No limit');
    expect(page.textContent).not.toContain('Nothing is waiting for you.');

    await answer('/api/team/leave-limit', { maxAwayPerDay: 2 });
    await answer('/api/leave-requests?status=Pending', { items: [], nextCursor: null });
    await answer('/api/leave-requests?status=Approved', { items: [], nextCursor: null });
    expect(await text()).toContain('2may be away');
    expect(page.querySelector('app-skeleton')).toBeNull();
  });

  it('shows managers who is waiting', async () => {
    open('Manager');
    await answer('/api/team/leave-limit', { maxAwayPerDay: null });
    await answer('/api/leave-requests?status=Pending', {
      items: [{ ...leave, id: 'r1', status: 'Pending', startDate: '2027-02-01', endDate: '2027-02-01' }],
      nextCursor: 'more'
    });
    await answer('/api/leave-requests?status=Approved', { items: [], nextCursor: null });

    const page = await text();
    expect(page).toContain('1+requests waiting for you');
    expect(page).toContain('No limit');
    expect(page).toContain('Anna Wong');
    expect(page).toContain('Nobody has approved leave.');
  });

  it('offers to try again when something could not be loaded', async () => {
    open('HRAdmin');
    await vi.waitFor(() => http.expectOne('/api/admin/users?limit=100').flush(null, { status: 503, statusText: 'Unavailable' }));
    http.match('/api/admin/analytics/summary').forEach((req) => req.flush({ success: true, data: null }));
    expect(await text()).toContain('This could not be loaded.');

    [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find((button) => button.textContent?.includes('Try again'))!.click();
    await answer('/api/admin/users?limit=100', { items: [{ role: 'Employee' }, { role: 'Employee' }, { role: 'Manager' }], nextCursor: null });
    expect(await text()).toContain('2employees');
  });
});
