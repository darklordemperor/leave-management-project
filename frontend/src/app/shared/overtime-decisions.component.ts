import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatSnackBar } from '@angular/material/snack-bar';
import { firstValueFrom } from 'rxjs';
import { I18nStore, Text } from '../core/i18n.store';
import { OvertimeRequest } from '../core/models';
import { OvertimeStore } from '../core/overtime.store';
import { RejectDialogComponent, RejectDialogData } from '../manager/reject-dialog.component';
import { ListStateComponent } from './list-state.component';
import { ReadableDatesPipe } from './readable-dates.pipe';
import { TranslatePipe } from './translate.pipe';

/** Overtime that the signed-in manager or HR admin has to decide. Takes no room while there is none. */
@Component({
  selector: 'app-overtime-decisions',
  imports: [MatButtonModule, MatCardModule, ListStateComponent, ReadableDatesPipe, TranslatePipe],
  template: `
    @if (requests().length > 0 || failed()) {
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Time off for overtime' | t }}</h2></mat-card-header>
        <mat-card-content>
          @for (request of requests(); track request.id) {
            <div class="overtime">
              <div class="text">
                <strong>{{ request.employeeName }}</strong>
                <span class="muted">{{ 'Worked on {date}' | t: { date: (request.workedOn | readableDates) } }} · {{ request.days }}&nbsp;{{ (request.days === 1 ? 'day' : 'days') | t }}</span>
                <span>{{ request.reason }}</span>
              </div>
              <div class="row-actions">
                <button
                  mat-flat-button
                  [disabled]="busy()"
                  [attr.aria-label]="'Approve the overtime of {name}' | t: { name: request.employeeName }"
                  (click)="approve(request)">{{ 'Approve' | t }}</button>
                <button
                  mat-stroked-button
                  class="danger"
                  [disabled]="busy()"
                  [attr.aria-label]="'Reject the overtime of {name}' | t: { name: request.employeeName }"
                  (click)="reject(request)">{{ 'Reject' | t }}</button>
              </div>
            </div>
          }
          <app-list-state [failed]="failed()" (retry)="load()" />
          @if (nextCursor() && !failed()) {
            <button mat-button [disabled]="busy()" (click)="loadMore()">{{ 'Load more' | t }}</button>
          }
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    :host:empty {
      display: none;
    }

    .overtime {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 12px 16px;
      padding: 12px 0;
      border-bottom: 1px solid var(--mat-sys-outline-variant);
    }

    .text {
      display: grid;
      flex: 1 1 240px;
      gap: 2px;
      min-width: 0;
      overflow-wrap: anywhere;
    }
  `
})
export class OvertimeDecisionsComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  private readonly store = inject(OvertimeStore);

  readonly requests = signal<OvertimeRequest[]>([]);
  readonly nextCursor = signal<string | null>(null);
  readonly failed = signal(false);
  readonly busy = signal(false);

  ngOnInit(): void {
    void this.load();
  }

  async load(): Promise<void> {
    this.failed.set(false);
    try {
      const page = await this.store.fetchPage(true, null);
      this.requests.set(page.items);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    }
  }

  async loadMore(): Promise<void> {
    this.busy.set(true);
    try {
      const page = await this.store.fetchPage(true, this.nextCursor());
      this.requests.update((requests) => [...requests, ...page.items]);
      this.nextCursor.set(page.nextCursor);
    } catch {
      this.failed.set(true);
    } finally {
      this.busy.set(false);
    }
  }

  approve({ id }: OvertimeRequest): Promise<void> {
    return this.decide(() => this.store.approve(id), 'Overtime approved');
  }

  async reject({ id, employeeName, workedOn }: OvertimeRequest): Promise<void> {
    const data: RejectDialogData = { employeeName, startDate: workedOn, endDate: workedOn };
    const reason: string | undefined = await firstValueFrom(
      this.dialog.open(RejectDialogComponent, { data, width: '480px' }).afterClosed());
    if (reason) {
      await this.decide(() => this.store.reject(id, reason), 'Overtime rejected');
    }
  }

  /** Loads again in any case: after an error somebody else may have decided, or the employee cancelled. */
  private async decide(work: () => Promise<void>, done: Text): Promise<void> {
    this.busy.set(true);
    try {
      await work();
      this.say(this.i18n.t(done));
    } catch (error) {
      this.say(this.i18n.apiError(error, 'Something went wrong'));
    }
    await this.load();
    this.busy.set(false);
  }

  private say(message: string): void {
    this.snackBar.open(message, this.i18n.t('Close'), { duration: 3000 });
  }
}
