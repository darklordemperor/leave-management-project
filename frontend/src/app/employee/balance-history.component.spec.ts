import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { BalanceHistoryComponent } from './balance-history.component';

describe('BalanceHistoryComponent', () => {
  const open = (query: Record<string, string>) => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap(query) } } }
      ]
    });
    const fixture = TestBed.createComponent(BalanceHistoryComponent);
    fixture.detectChanges();
    return { fixture, http: TestBed.inject(HttpTestingController), page: fixture.nativeElement as HTMLElement };
  };
  const change = { createdAt: '2027-01-05T03:00:00Z', leaveType: 'Annual', actorUsername: 'hradmin' };

  it('shows when and why days changed, page by page', async () => {
    const { http, page } = open({});
    http.expectOne('/api/leave-balance/history').flush({
      success: true, data: { items: [{ ...change, id: 'c2', year: 2028, days: -2, daysLeft: null, reason: 'LeaveTaken' }], nextCursor: 'next' }
    });
    await vi.waitFor(() => expect(page.querySelectorAll('tbody tr')).toHaveLength(1));
    expect([...page.querySelectorAll('tbody td')].slice(1).map((cell) => cell.textContent!.trim()))
      .toEqual(['Annual', '2028', '-2', '-', 'Leave', 'hradmin']);

    [...page.querySelectorAll('button')].find((button) => button.textContent?.includes('Load more'))!.click();
    http.expectOne('/api/leave-balance/history?cursor=next').flush({
      success: true, data: { items: [{ ...change, id: 'c1', year: 2027, days: 2.5, daysLeft: 12.5, reason: 'AdjustedByHr' }], nextCursor: null }
    });
    await vi.waitFor(() => expect(page.querySelectorAll('tbody tr')).toHaveLength(2));
    expect(page.textContent).toContain('+2.5');
    expect(page.textContent).toContain('Changed by HR');
    expect(page.textContent).not.toContain('Load more');
  });

  it('shows HR the history of one employee, and can try again', async () => {
    const { http, page } = open({ employeeId: 'e1' });
    http.expectOne('/api/leave-balance/history?employeeId=e1').flush(null, { status: 503, statusText: 'Unavailable' });
    await vi.waitFor(() => expect(page.textContent).toContain('This could not be loaded.'));

    [...page.querySelectorAll('button')].find((button) => button.textContent?.includes('Try again'))!.click();
    http.expectOne('/api/leave-balance/history?employeeId=e1').flush({ success: true, data: { items: [], nextCursor: null } });
    await vi.waitFor(() => expect(page.textContent).toContain('Nothing has happened yet.'));
  });
});
