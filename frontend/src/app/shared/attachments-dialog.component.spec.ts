import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA } from '@angular/material/dialog';
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveRequest } from '../core/models';
import { AttachmentsDialogComponent } from './attachments-dialog.component';

const URL_OF_FILES = '/api/leave-requests/r1/attachments';
const note = { id: 'a1', fileName: 'note.pdf', contentType: 'application/pdf', sizeBytes: 2048 };

describe('AttachmentsDialogComponent', () => {
  const open = async (own: boolean, status = 'Pending', files: object[] = [note]) => {
    const request = { id: 'r1', status, attachmentCount: files.length } as LeaveRequest;
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: MAT_DIALOG_DATA, useValue: { request, own } }]
    });
    const http = TestBed.inject(HttpTestingController);
    const store = TestBed.inject(LeaveRequestStore);
    store.currentRequests.set([request]);
    const fixture = TestBed.createComponent(AttachmentsDialogComponent);
    fixture.detectChanges();
    await vi.waitFor(() => http.expectOne(URL_OF_FILES).flush({ success: true, data: files }));
    await fixture.whenStable();
    const page: HTMLElement = fixture.nativeElement;
    const button = (label: string) => [...page.querySelectorAll('button')].find((found) => found.textContent?.trim() === label);
    const pick = (file: File) => {
      const input = page.querySelector('input')!;
      Object.defineProperty(input, 'files', { value: [file], configurable: true });
      Object.defineProperty(input, 'value', { value: '', writable: true, configurable: true });
      input.dispatchEvent(new Event('change'));
    };
    return { http, store, fixture, page, button, pick };
  };

  it('uploads and deletes files of an own pending request, and keeps the number in the list right', async () => {
    const { http, store, fixture, page, button, pick } = await open(true);
    expect(page.textContent).toContain('note.pdf');
    expect(page.textContent).toContain('2 KB');

    pick(new File(['x'], 'scan.png', { type: 'image/png' }));
    const upload = http.expectOne({ method: 'POST', url: URL_OF_FILES });
    expect((upload.request.body as FormData).get('file')).toBeInstanceOf(File);
    upload.flush({ success: true, data: { ...note, id: 'a2', fileName: 'scan.png', contentType: 'image/png' } });
    await vi.waitFor(() => expect(store.currentRequests()[0].attachmentCount).toBe(2));
    await fixture.whenStable();
    expect(page.querySelectorAll('.file')).toHaveLength(2);

    button('Delete')!.click();
    http.expectOne({ method: 'DELETE', url: `${URL_OF_FILES}/a2` }).flush({ success: true });
    await vi.waitFor(() => expect(store.currentRequests()[0].attachmentCount).toBe(1));
  });

  it('says why a file was refused', async () => {
    const { http, pick } = await open(true, 'Pending', []);
    pick(new File(['x'], 'big.pdf'));
    http.expectOne({ method: 'POST', url: URL_OF_FILES })
      .flush({ success: false, code: 'FILE_TOO_LARGE', message: 'The file is too large' }, { status: 413, statusText: 'Too Large' });
    await vi.waitFor(() => expect(document.body.textContent).toContain('The file is too large'));
  });

  it.each([
    ['a manager', false, 'Pending', [false, false]],
    ['the owner after the decision', true, 'Approved', [true, false]]
  ])('lets %s download, and nothing that the API would refuse', async (_, own, status, [canAdd, canDelete]) => {
    const { button } = await open(own, status);
    expect(button('Download')).toBeDefined();
    expect(button('Add a file') !== undefined).toBe(canAdd);
    expect(button('Delete') !== undefined).toBe(canDelete);
  });
});
