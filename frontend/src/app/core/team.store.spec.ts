import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthStore } from './auth.store';
import { AuthSession } from './models';
import { TeamStore } from './team.store';

describe('TeamStore', () => {
  const data = { annualDaysLeft: 7, sickDaysLeft: 4, maxAwayPerDay: null, fullDays: [] };
  let store: TeamStore;
  let http: HttpTestingController;

  const signIn = (userId: string) => TestBed.inject(AuthStore).session.set({ userId } as AuthSession);
  const request = () => http.expectOne((r) => r.url === '/api/leave-availability');

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
    store = TestBed.inject(TeamStore);
    signIn('anna');
  });

  it('is loading only as long as there is nothing to show', async () => {
    const first = store.loadAvailability();
    expect(store.availabilityLoading()).toBe(true);
    request().flush({ success: true, data });
    await first;
    expect(store.availabilityLoading()).toBe(false);

    const second = store.loadAvailability();
    expect(store.availabilityLoading()).toBe(false);
    expect(store.availability()).toEqual(data);
    request().flush({ success: true, data });
    await second;
  });

  it('does not show the days of the person before', async () => {
    const loaded = store.loadAvailability();
    request().flush({ success: true, data });
    await loaded;

    signIn('ben');
    expect(store.availability()).toBeNull();
  });

  it('knows no limit from a limit it could not load', async () => {
    const failed = store.loadLimit().catch(() => undefined);
    expect(store.limitLoading()).toBe(true);
    http.expectOne('/api/team/leave-limit').flush(null, { status: 503, statusText: 'Unavailable' });
    await failed;
    expect([store.limitLoading(), store.limit()]).toEqual([false, undefined]);

    const loaded = store.loadLimit();
    http.expectOne('/api/team/leave-limit').flush({ success: true, data: { maxAwayPerDay: null } });
    await loaded;
    expect(store.limit()).toBeNull();
  });
});
