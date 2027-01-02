import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivityArchivesComponent } from './activity-archives.component';
import { FailedEventsComponent } from './failed-events.component';
import { WebhooksComponent } from './webhooks.component';

describe('Webhooks, failed events, and archived activity', () => {
  const open = <T>(component: Type<T>) => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(component);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const button = (label: string) =>
      [...page.querySelectorAll('button')].find((item) => (item.getAttribute('aria-label') ?? item.textContent?.trim()) === label)!;
    const answer = (method: string, url: string, data: unknown) =>
      vi.waitFor(() => http.expectOne({ method, url }).flush({ success: true, data }));
    return { http, fixture, page, button, answer };
  };

  it('shows the secret of a new webhook once, tests it, and asks before deleting it', async () => {
    const { http, fixture, page, button, answer } = open(WebhooksComponent);
    const url = '/api/webhooks';
    const payroll = { id: 'w1', name: 'Payroll', url: 'https://pay.example.com/leave', createdAt: '2027-01-01T00:00:00Z', waiting: 0, failed: 0 };
    await answer('GET', url, []);

    fixture.componentInstance.form.setValue({ name: 'Payroll', url: 'http://pay.example.com' });
    button('Add webhook').click();
    http.expectNone({ method: 'POST', url });
    fixture.componentInstance.form.setValue({ name: ' Payroll ', url: payroll.url });
    button('Add webhook').click();
    const added = http.expectOne({ method: 'POST', url });
    expect(added.request.body).toEqual({ name: 'Payroll', url: payroll.url });
    added.flush({ success: true, data: { webhook: payroll, secret: 'abc123' } });
    await answer('GET', url, [payroll]);
    await vi.waitFor(() => expect(page.textContent).toContain('abc123'));
    button('I saved it').click();
    await vi.waitFor(() => expect(page.textContent).not.toContain('abc123'));
    expect(button('Send again to Payroll')).toBeUndefined();

    button('Test Payroll').click();
    http.expectOne({ method: 'POST', url: `${url}/w1/test` })
      .flush({ success: false, message: 'The other system answered with 500' }, { status: 409, statusText: 'Conflict' });
    await answer('GET', url, [{ ...payroll, waiting: 1, failed: 2, lastError: 'The other system answered with 500' }]);
    await vi.waitFor(() => expect(page.querySelector('tbody')?.textContent).toContain('2 given up'));
    expect(page.querySelector('tbody')?.textContent).toContain('1 waiting');
    await vi.waitFor(() => expect(button('Send again to Payroll').disabled).toBe(false));
    button('Send again to Payroll').click();
    await answer('POST', `${url}/w1/retry`, null);
    await answer('GET', url, [payroll]);

    await vi.waitFor(() => expect(button('Delete Payroll').disabled).toBe(false));
    button('Delete Payroll').click();
    await fixture.whenStable();
    http.expectNone({ method: 'DELETE', url: `${url}/w1` });
    document.querySelector<HTMLButtonElement>('mat-dialog-container button.danger')!.click();
    await answer('DELETE', `${url}/w1`, null);
    await answer('GET', url, []);
    await vi.waitFor(() => expect(page.querySelector('table')).toBeNull());
  });

  it('tries failed events again, removes them, and shows nothing without any', async () => {
    const { http, page, button, answer } = open(FailedEventsComponent);
    const url = '/api/failed-events';
    const event = { id: 'e1', type: 'Approved', startDate: '2027-03-10', endDate: '2027-03-12', error: 'No such user', failedAt: '2027-01-01T00:00:00Z' };
    const broken = { id: 'e2', type: null, error: 'Not JSON', failedAt: '2027-01-01T00:00:00Z' };
    await answer('GET', url, { items: [event], nextCursor: 'next' });
    await vi.waitFor(() => expect(page.textContent).toContain('No such user'));
    button('Load more').click();
    await answer('GET', `${url}?cursor=next`, { items: [broken], nextCursor: null });
    await vi.waitFor(() => expect(page.textContent).toContain('Cannot be read'));

    button('Try again').click();
    http.expectOne({ method: 'POST', url: `${url}/e1/retry` })
      .flush({ success: false, message: 'The event failed again' }, { status: 409, statusText: 'Conflict' });
    await vi.waitFor(() => expect(document.body.textContent).toContain('The event failed again'));
    await answer('GET', url, { items: [event], nextCursor: null });
    await vi.waitFor(() => expect(button('Try again').disabled).toBe(false));
    button('Remove').click();
    await answer('DELETE', `${url}/e1`, null);
    await answer('GET', url, { items: [], nextCursor: null });
    await vi.waitFor(() => expect(page.querySelector('mat-card')).toBeNull());
  });

  it('downloads a month of the archive', async () => {
    const { http, page, button, answer } = open(ActivityArchivesComponent);
    await answer('GET', '/api/activity-archives', [{ id: 'a1', month: '2025-03-01', entries: 42, createdAt: '2027-01-01T00:00:00Z' }]);
    await vi.waitFor(() => expect(page.textContent).toContain('March 2025 · 42 entries'));
    const create = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:test');
    const revoke = vi.spyOn(URL, 'revokeObjectURL').mockReturnValue();
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockReturnValue();
    try {
      button('Download March 2025').click();
      http.expectOne('/api/activity-archives/a1').flush(new Blob(['x']));
      await vi.waitFor(() => expect(click).toHaveBeenCalled());
      expect((click.mock.contexts[0] as HTMLAnchorElement).download).toBe('activity-log-2025-03.csv');
    } finally {
      [create, revoke, click].forEach((spy) => spy.mockRestore());
    }
  });
});
