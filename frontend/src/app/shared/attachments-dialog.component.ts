import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, inject, resource, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore, Text } from '../core/i18n.store';
import { LeaveRequestStore } from '../core/leave-request.store';
import { ApiResponse, LeaveAttachment, LeaveRequest } from '../core/models';
import { ListStateComponent } from './list-state.component';
import { TranslatePipe } from './translate.pipe';

export interface AttachmentsDialogData {
  request: LeaveRequest;
  /** Employees add files to their own requests, and delete them while the request is pending. */
  own: boolean;
}

@Component({
  selector: 'app-attachments-dialog',
  imports: [MatButtonModule, MatDialogModule, MatIconModule, ListStateComponent, TranslatePipe],
  template: `
    <h2 mat-dialog-title>{{ 'Files of this request' | t }}</h2>
    <mat-dialog-content>
      @for (file of files.value(); track file.id) {
        <div class="file">
          <mat-icon aria-hidden="true">{{ file.contentType === 'application/pdf' ? 'picture_as_pdf' : 'image' }}</mat-icon>
          <span class="name">{{ file.fileName }} <span class="muted">{{ size(file) }}</span></span>
          <button mat-button [attr.aria-label]="'Download {name}' | t: { name: file.fileName }" (click)="download(file)">
            {{ 'Download' | t }}
          </button>
          @if (canDelete) {
            <button mat-button class="danger" [attr.aria-label]="'Delete {name}' | t: { name: file.fileName }" (click)="remove(file)">
              {{ 'Delete' | t }}
            </button>
          }
        </div>
      }
      <app-list-state
        [loading]="files.isLoading() && files.value().length === 0"
        [failed]="!!files.error()"
        [empty]="files.value().length === 0"
        icon="attach_file"
        [text]="'No files yet.' | t"
        (retry)="files.reload()" />
      @if (data.own) {
        <p class="muted">{{ 'PDF, PNG, JPEG, or WebP, up to 5 MB' | t }}</p>
        <input #picker type="file" hidden accept=".pdf,.png,.jpg,.jpeg,.webp" (change)="upload($event)" />
        <button mat-stroked-button [disabled]="uploading()" (click)="picker.click()">
          {{ (uploading() ? 'Uploading…' : 'Add a file') | t }}
        </button>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Close' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .file {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 8px;
      padding: 8px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    .name {
      flex: 1 1 160px;
      min-width: 0;
      overflow-wrap: anywhere;
    }
  `
})
export class AttachmentsDialogComponent {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly snackBar = inject(MatSnackBar);
  private readonly store = inject(LeaveRequestStore);
  readonly data = inject<AttachmentsDialogData>(MAT_DIALOG_DATA);

  private readonly url = `${API_BASE_URL}/api/leave-requests/${this.data.request.id}/attachments`;
  readonly canDelete = this.data.own && this.data.request.status === 'Pending';
  readonly uploading = signal(false);
  readonly files = resource<LeaveAttachment[], unknown>({
    defaultValue: [],
    loader: async () => (await firstValueFrom(this.http.get<ApiResponse<LeaveAttachment[]>>(this.url))).data ?? []
  });

  size({ sizeBytes }: LeaveAttachment): string {
    return sizeBytes < 1024 * 1024 ? `${Math.ceil(sizeBytes / 1024)} KB` : `${(sizeBytes / 1024 / 1024).toFixed(1)} MB`;
  }

  async upload(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // Otherwise the same file could not be picked again after an error
    input.value = '';
    if (!file) {
      return;
    }

    const body = new FormData();
    body.append('file', file);
    this.uploading.set(true);
    try {
      const { data } = await firstValueFrom(this.http.post<ApiResponse<LeaveAttachment>>(this.url, body));
      if (data) {
        this.show([data, ...this.files.value()]);
      }
      this.say(this.i18n.t('Attached {name}', { name: file.name }));
    } catch (error) {
      this.fail(error, 'The file could not be uploaded');
    } finally {
      this.uploading.set(false);
    }
  }

  async download({ id, fileName }: LeaveAttachment): Promise<void> {
    try {
      const url = URL.createObjectURL(await firstValueFrom(this.http.get(`${this.url}/${id}`, { responseType: 'blob' })));
      const link = document.createElement('a');
      link.href = url;
      link.download = fileName;
      link.click();
      URL.revokeObjectURL(url);
    } catch {
      this.say(this.i18n.t('The file could not be downloaded'));
    }
  }

  async remove({ id }: LeaveAttachment): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${this.url}/${id}`));
      this.show(this.files.value().filter((file) => file.id !== id));
      this.say(this.i18n.t('File deleted'));
    } catch (error) {
      this.fail(error, 'The file could not be deleted');
    }
  }

  private show(files: LeaveAttachment[]): void {
    this.files.set(files);
    this.store.setAttachmentCount(this.data.request.id, files.length);
  }

  private fail(error: unknown, otherwise: Text): void {
    const message = error instanceof HttpErrorResponse ? error.error?.message : null;
    this.say(message ? this.i18n.fromApi(message) : this.i18n.t(otherwise));
  }

  private say(message: string): void {
    this.snackBar.open(message, this.i18n.t('Close'), { duration: 3000 });
  }
}
