import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA } from '@angular/material/dialog';
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveRequest } from '../core/models';
import { CommentsDialogComponent } from './comments-dialog.component';

describe('CommentsDialogComponent', () => {
  it('shows the conversation and adds to it', async () => {
    const request = { id: 'r1', employeeName: 'Eli Employee', startDate: '2027-03-01', endDate: '2027-03-02', commentCount: 2 } as LeaveRequest;
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MAT_DIALOG_DATA, useValue: request }]
    });
    const http = TestBed.inject(HttpTestingController);
    const store = TestBed.inject(LeaveRequestStore);
    store.currentRequests.set([request]);
    const fixture = TestBed.createComponent(CommentsDialogComponent);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    const url = '/api/leave-requests/r1/comments';
    const comment = (id: string, text: string, isOwn = false) =>
      ({ id, text, isOwn, authorName: 'Mina Manager', createdAt: '2027-01-02T03:00:00Z' });
    const texts = () => [...page.querySelectorAll('article')].map((article) =>
      `${article.querySelector('strong')!.textContent}: ${article.querySelector('.text')!.textContent}`);

    http.expectOne(url).flush({ success: true, data: { items: [comment('c2', 'Who takes over?')], nextCursor: 'next' } });
    await vi.waitFor(() => expect(texts()).toEqual(['Mina Manager: Who takes over?']));
    [...page.querySelectorAll('button')].find((button) => button.textContent?.trim() === 'Load more')!.click();
    http.expectOne(`${url}?cursor=next`).flush({ success: true, data: { items: [comment('c1', 'Hello')], nextCursor: null } });
    await vi.waitFor(() => expect(texts()).toHaveLength(2));

    const send = async (text: string) => {
      fixture.componentInstance.form.setValue({ text });
      await fixture.whenStable();
      page.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    };
    await send('   ');
    http.expectNone({ method: 'POST', url });
    await send(' Bob does ');
    const sent = http.expectOne({ method: 'POST', url });
    expect(sent.request.body).toEqual({ text: 'Bob does' });
    sent.flush({ success: true, data: comment('c3', 'Bob does', true) });

    await vi.waitFor(() => expect(texts()).toEqual(['You: Bob does', 'Mina Manager: Who takes over?', 'Mina Manager: Hello']));
    expect(store.currentRequests()[0].commentCount).toBe(3);
  });
});
