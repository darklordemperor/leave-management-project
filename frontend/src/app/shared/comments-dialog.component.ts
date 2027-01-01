import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { LeaveRequestStore } from '../core/leave-request.store';
import { ApiResponse, LeaveComment, LeaveRequest, Page } from '../core/models';
import { LOCALES } from './date-only';
import { LeavePeriodPipe } from './leave-period.pipe';
import { ListStateComponent } from './list-state.component';
import { TranslatePipe } from './translate.pipe';

/** What the employee, the manager, and HR wrote about a request. */
@Component({
  selector: 'app-comments-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    LeavePeriodPipe,
    ListStateComponent,
    TranslatePipe
  ],
  template: `
    <h2 mat-dialog-title>{{ 'Comments' | t }}</h2>
    <mat-dialog-content tabindex="0">
      <p>{{ request.employeeName }}, {{ request | leavePeriod }}</p>
      <form [formGroup]="form" (ngSubmit)="send()">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'Your comment' | t }}</mat-label>
          <textarea matInput rows="3" maxlength="1000" formControlName="text"></textarea>
          <mat-hint>{{ 'The employee, the manager, and HR can read it.' | t }}</mat-hint>
        </mat-form-field>
        <button mat-flat-button type="submit" [disabled]="sending()">{{ 'Send comment' | t }}</button>
      </form>
      @if (error(); as message) {
        <p class="form-error" role="alert">{{ message }}</p>
      }
      @for (comment of comments(); track comment.id) {
        <article>
          <strong>{{ comment.isOwn ? ('You' | t) : comment.authorName }}</strong>
          <span class="muted">{{ formatDate(comment.createdAt) }}</span>
          <p class="text">{{ comment.text }}</p>
        </article>
      }
      <app-list-state
        [loading]="loading()"
        [failed]="failed()"
        [empty]="comments().length === 0"
        icon="event_note"
        [text]="'No comments yet.' | t"
        (retry)="load()" />
      @if (nextCursor() && !loading()) {
        <button mat-button (click)="load()">{{ 'Load more' | t }}</button>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'Close' | t }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    form {
      display: grid;
      gap: 12px;
      justify-items: start;
      margin-bottom: 16px;
    }

    mat-form-field {
      width: 100%;
    }

    article {
      padding: 12px 0;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }

    article .muted {
      margin-inline-start: 8px;
    }

    .text {
      margin: 4px 0 0;
      overflow-wrap: anywhere;
      white-space: pre-line;
    }
  `
})
export class CommentsDialogComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(I18nStore);
  private readonly store = inject(LeaveRequestStore);
  readonly request = inject<LeaveRequest>(MAT_DIALOG_DATA);
  private readonly url = `${API_BASE_URL}/api/leave-requests/${this.request.id}/comments`;

  /** The newest first. */
  readonly comments = signal<LeaveComment[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly loading = signal(false);
  readonly failed = signal(false);
  readonly sending = signal(false);
  readonly error = signal<string | null>(null);
  readonly form = inject(FormBuilder).nonNullable.group({ text: ['', [Validators.required, Validators.pattern(/\S/)]] });

  ngOnInit(): void {
    void this.load();
  }

  /** The first page, or the next one. */
  async load(): Promise<void> {
    if (this.loading()) {
      return;
    }

    const cursor = this.nextCursor();
    this.loading.set(true);
    this.failed.set(false);
    try {
      const { data } = await firstValueFrom(
        this.http.get<ApiResponse<Page<LeaveComment>>>(this.url, { params: { ...(cursor && { cursor }) } }));
      this.comments.update((comments) => [...comments, ...(data?.items ?? [])]);
      this.nextCursor.set(data?.nextCursor ?? null);
    } catch {
      this.failed.set(true);
    } finally {
      this.loading.set(false);
    }
  }

  async send(): Promise<void> {
    if (this.sending() || this.form.invalid) {
      return;
    }

    this.sending.set(true);
    this.error.set(null);
    try {
      const { data } = await firstValueFrom(
        this.http.post<ApiResponse<LeaveComment>>(this.url, { text: this.form.getRawValue().text.trim() }));
      if (data) {
        this.comments.update((comments) => [data, ...comments]);
        this.store.addComment(this.request.id);
      }
      this.form.reset();
    } catch (error) {
      this.error.set(this.i18n.apiError(error, 'The comment could not be sent'));
    } finally {
      this.sending.set(false);
    }
  }

  formatDate(value: string): string {
    return new Intl.DateTimeFormat(LOCALES[this.i18n.lang()], { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value));
  }
}
