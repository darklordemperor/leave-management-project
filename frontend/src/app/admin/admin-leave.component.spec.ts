import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { LeaveDecisionsComponent } from '../shared/leave-decisions.component';
import { AdminLeaveComponent } from './admin-leave.component';

describe('AdminLeaveComponent', () => {
  it('decides about people without a manager, and only looks at the others', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(AdminLeaveComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const leave = { employeeName: 'Mina Manager', leaveType: 'Annual', startDate: '2027-03-01', endDate: '2027-03-01', days: 1, version: 3 };
    const answer = (withoutManager: string | null, items: object[]) => http
      .expectOne((r) => r.url === '/api/leave-requests' && r.params.get('withoutManager') === withoutManager)
      .flush({ success: true, data: { items, nextCursor: null } });
    const button = (root: ParentNode, label: string) =>
      [...root.querySelectorAll('button')].find((found) => found.textContent?.trim() === label);

    http.expectOne('/api/overtime-requests?toDecide=true').flush({ success: true, data: { items: [], nextCursor: null } });
    answer('true', [{ ...leave, id: 'r1', status: 'Pending' }]);
    await vi.waitFor(() => expect(button(page, 'Approve')).toBeDefined());
    button(page, 'Approve')!.click();
    http.expectOne('/api/leave-requests/r1/approve?version=3').flush(null);

    const decisions: LeaveDecisionsComponent = fixture.debugElement.query(By.directive(LeaveDecisionsComponent)).componentInstance;
    decisions.setEverybody(true);
    answer(null, [
      { ...leave, id: 'r2', status: 'Pending' },
      { ...leave, id: 'r3', status: 'Approved' },
      { ...leave, id: 'r4', status: 'Approved', recordedByHr: true }
    ]);
    await vi.waitFor(() => expect(page.querySelectorAll('tbody tr')).toHaveLength(3));
    expect(button(page, 'Approve')).toBeUndefined();
    expect([...page.querySelectorAll('button')].filter((found) => found.textContent?.trim() === 'Cancel leave')).toHaveLength(1);

    button(page, 'Cancel leave')!.click();
    await fixture.whenStable();
    button(document.querySelector('mat-dialog-container')!, 'Cancel leave')!.click();
    await vi.waitFor(() => http.expectOne('/api/leave-requests/r4/cancel').flush(null));
    await vi.waitFor(() => expect(button(page, 'Cancel leave')).toBeUndefined());
    http.verify();
  });
});
