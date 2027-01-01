import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { OvertimeComponent } from './overtime.component';

describe('OvertimeComponent', () => {
  it('asks for time off, says until when to take it, and cancels a request', async () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(OvertimeComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const url = '/api/overtime-requests';
    const load = async (items: object[]) => {
      await vi.waitFor(() => http.expectOne({ method: 'GET', url }).flush({ success: true, data: { items, nextCursor: null } }));
      http.expectOne(`${url}/balance`).flush({ success: true, data: { daysLeft: 1.5, expiring: [{ expiresOn: '2027-04-16', days: 1.5 }] } });
    };
    await load([]);
    await vi.waitFor(() => expect(page.textContent).toContain('Use 1.5 by 16 Apr 2027'));

    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    http.expectNone({ method: 'POST', url });
    fixture.componentInstance.form.setValue({ workedOn: '2027-01-01', days: 0.5, reason: ' Release ' });
    page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const sent = http.expectOne({ method: 'POST', url });
    expect(sent.request.body).toEqual({ workedOn: '2027-01-01', days: 0.5, reason: 'Release' });
    sent.flush({ success: true, data: null });
    const request = { id: 'o1', workedOn: '2027-01-01', days: 0.5, reason: 'Release', status: 'Pending' };
    await load([request, { ...request, id: 'o0', status: 'Rejected', rejectionReason: 'It was not agreed' }]);
    await vi.waitFor(() => expect(page.querySelectorAll('.request')).toHaveLength(2));
    expect(page.textContent).toContain('Why: It was not agreed');
    expect(fixture.componentInstance.form.value).toEqual({ workedOn: '', days: 1, reason: '' });
    await fixture.whenStable();

    page.querySelector<HTMLButtonElement>('button.cancel')!.click();
    http.expectOne(`${url}/o1/cancel`).flush({ success: true, data: null });
    await load([{ ...request, status: 'Cancelled' }]);
    await vi.waitFor(() => expect(page.querySelector('button.cancel')).toBeNull());
  });
});
