import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { OvertimeDecisionsComponent } from './overtime-decisions.component';

describe('OvertimeDecisionsComponent', () => {
  it('approves and rejects, and then takes no room', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(OvertimeDecisionsComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const asks = (id: string, employeeName: string) => ({
      id, employeeName, workedOn: '2027-01-09', days: 0.5, reason: 'Release', status: 'Pending', createdAt: '2027-01-10T00:00:00Z'
    });
    const list = (items: object[]) => vi.waitFor(() =>
      http.expectOne('/api/overtime-requests?toDecide=true').flush({ success: true, data: { items, nextCursor: null } }));
    const button = (root: ParentNode, label: string) => root.querySelector<HTMLButtonElement>(`button[aria-label="${label}"]`)!;

    await list([asks('o1', 'Eli Employee'), asks('o2', 'Ana Analyst')]);
    await vi.waitFor(() => expect(page.textContent).toContain('Worked on 9 Jan 2027'));
    button(page, 'Approve the overtime of Eli Employee').click();
    http.expectOne({ method: 'PATCH', url: '/api/overtime-requests/o1/approve' }).flush({ success: true, data: null });
    await list([asks('o2', 'Ana Analyst')]);
    await vi.waitFor(() => expect(page.querySelectorAll('.overtime')).toHaveLength(1));
    await fixture.whenStable();

    button(page, 'Reject the overtime of Ana Analyst').click();
    await fixture.whenStable();
    const dialog = document.querySelector('mat-dialog-container')!;
    expect(dialog.textContent).toContain('Ana Analyst, 9 Jan 2027');
    const reason = dialog.querySelector('textarea')!;
    reason.value = 'This was not agreed';
    reason.dispatchEvent(new Event('input'));
    dialog.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const rejected = await vi.waitFor(() => http.expectOne('/api/overtime-requests/o2/reject'));
    expect(rejected.request.body).toEqual({ rejectionReason: 'This was not agreed' });
    rejected.flush({ success: true, data: null });
    await list([]);
    await vi.waitFor(() => expect(page.querySelector('mat-card')).toBeNull());
    http.verify();
  });
});
