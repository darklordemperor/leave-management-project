import { booleanAttribute, Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { I18nStore } from '../core/i18n.store';
import { LeaveRequestStore } from '../core/leave-request.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { LeaveRequest, LeaveStatus, LeaveType } from '../core/models';
import { RejectDialogComponent } from '../manager/reject-dialog.component';
import { AttachmentsDialogComponent, AttachmentsDialogData } from './attachments-dialog.component';
import { CommentsDialogComponent } from './comments-dialog.component';
import { ConfirmDialogComponent, ConfirmDialogData } from './confirm-dialog.component';
import { formatPeriod } from './date-only';
import { LeavePeriodPipe } from './leave-period.pipe';
import { LeaveStatusPipe } from './leave-status.pipe';
import { LeaveTypeNamePipe } from './leave-type-name.pipe';
import { LeaveTypeComponent } from './leave-type.component';
import { ListStateComponent } from './list-state.component';
import { TranslatePipe } from './translate.pipe';

/** Leave somebody asks to cancel is still approved, so it is no status of its own. */
type StatusFilter = LeaveStatus | 'CancellationRequested' | '';

/** The requests of a team for its manager, or those HR decides about. */
@Component({
  selector: 'app-leave-decisions',
  imports: [
    MatButtonModule,
    MatCardModule,
    MatCheckboxModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatTableModule,
    LeavePeriodPipe,
    LeaveStatusPipe,
    LeaveTypeComponent,
    LeaveTypeNamePipe,
    ListStateComponent,
    TranslatePipe
  ],
  template: `
    <mat-card>
      <mat-card-header><h2 mat-card-title>{{ (hr() ? 'Requests' : 'Team leave requests') | t }}</h2></mat-card-header>
      <mat-card-content>
        @if (hr()) {
          <p class="muted">{{ 'HR decides about managers, about employees without a manager, and about long leave after the manager.' | t }}</p>
        }
        <div class="filters">
          @if (hr()) {
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'People' | t }}</mat-label>
              <mat-select [value]="everybody()" (selectionChange)="setEverybody($event.value)">
                <mat-option [value]="false">{{ 'HR decides' | t }}</mat-option>
                <mat-option [value]="true">{{ 'Everybody' | t }}</mat-option>
              </mat-select>
            </mat-form-field>
          }
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Status' | t }}</mat-label>
            <mat-select [value]="statusFilter" (selectionChange)="setStatusFilter($event.value)">
              <mat-option value="Pending">{{ 'Pending' | t }}</mat-option>
              <mat-option value="CancellationRequested">{{ 'Asks to cancel' | t }}</mat-option>
              <mat-option value="">{{ 'All' | t }}</mat-option>
              <mat-option value="Approved">{{ 'Approved' | t }}</mat-option>
              <mat-option value="Rejected">{{ 'Rejected' | t }}</mat-option>
              <mat-option value="Cancelled">{{ 'Cancelled' | t }}</mat-option>
              <mat-option value="Expired">{{ 'Expired' | t }}</mat-option>
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'Type' | t }}</mat-label>
            <mat-select [value]="typeFilter" (selectionChange)="setTypeFilter($event.value)">
              <mat-option value="">{{ 'All' | t }}</mat-option>
              @for (type of leaveTypes.types(); track type.name) {
                <mat-option [value]="type.name">{{ type.name | leaveType }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'From' | t }}</mat-label>
            <input matInput type="date" [value]="dateFromFilter" (change)="setDateFromFilter($any($event.target).value)" />
          </mat-form-field>
          <mat-form-field appearance="outline" subscriptSizing="dynamic">
            <mat-label>{{ 'To' | t }}</mat-label>
            <input matInput type="date" [value]="dateToFilter" (change)="setDateToFilter($any($event.target).value)" />
          </mat-form-field>
        </div>
        @if (selected().length > 0) {
          <div class="selection">
            <button mat-flat-button [disabled]="approving()" (click)="approveSelected()">
              {{ 'Approve selected ({count})' | t: { count: selected().length } }}
            </button>
            <button mat-button (click)="selectedIds.set(noIds)">{{ 'Clear selection' | t }}</button>
          </div>
        }
        @if (failures().length > 0) {
          <div class="form-error" role="alert">
            <p>{{ 'These requests were not approved:' | t }}</p>
            <ul>
              @for (failure of failures(); track failure.id) {
                <li>{{ failure.text }}</li>
              }
            </ul>
          </div>
        }
        @if (store.currentRequests().length > 0) {
          <table mat-table [dataSource]="store.currentRequests()" class="data-table">
            <ng-container matColumnDef="select">
              <th mat-header-cell *matHeaderCellDef>
                @if (selectable().length > 0) {
                  <mat-checkbox
                    [aria-label]="'Select all' | t"
                    [checked]="selected().length === selectable().length"
                    [indeterminate]="selected().length > 0 && selected().length < selectable().length"
                    (change)="selectAll($event.checked)" />
                }
              </th>
              <td mat-cell *matCellDef="let request">
                @if (isOpen(request)) {
                  <mat-checkbox
                    [aria-label]="'Select the request of {name}, {period}' | t: { name: request.employeeName, period: (request | leavePeriod) }"
                    [checked]="selectedIds().has(request.id)"
                    (change)="select(request, $event.checked)" />
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="employee">
              <th mat-header-cell *matHeaderCellDef>{{ 'Employee' | t }}</th>
              <td mat-cell [attr.data-label]="'Employee' | t" *matCellDef="let request"><strong>{{ request.employeeName }}</strong></td>
            </ng-container>
            <ng-container matColumnDef="leaveType">
              <th mat-header-cell *matHeaderCellDef>{{ 'Type' | t }}</th>
              <td mat-cell [attr.data-label]="'Type' | t" *matCellDef="let request"><app-leave-type [type]="request.leaveType" /></td>
            </ng-container>
            <ng-container matColumnDef="dates">
              <th mat-header-cell *matHeaderCellDef>{{ 'Dates' | t }}</th>
              <td mat-cell [attr.data-label]="'Dates' | t" *matCellDef="let request">{{ request | leavePeriod }}</td>
            </ng-container>
            <ng-container matColumnDef="days">
              <th mat-header-cell *matHeaderCellDef>{{ 'Days' | t }}</th>
              <td mat-cell [attr.data-label]="'Days' | t" *matCellDef="let request">{{ request.days }}</td>
            </ng-container>
            <ng-container matColumnDef="reason">
              <th mat-header-cell *matHeaderCellDef>{{ 'Reason' | t }}</th>
              <td mat-cell [attr.data-label]="'Reason' | t" *matCellDef="let request">{{ request.reason }}
                @if (request.attachmentCount) {
                  <button mat-button (click)="openFiles(request)">{{ 'Files ({count})' | t: { count: request.attachmentCount } }}</button>
                } @else if (request.status === 'Pending' && request.attachmentRequired) {
                  <span class="needs-file">{{ 'Needs a file before it can be approved' | t }}</span>
                }
                <button mat-button (click)="openComments(request)">{{ 'Comments ({count})' | t: { count: request.commentCount ?? 0 } }}</button>
                @if (request.cancellationRequestedAt) {
                  <span class="asks-to-cancel">{{ 'Asks to cancel: {reason}' | t: { reason: request.cancellationReason } }}</span>
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="actions">
              <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
              <td mat-cell *matCellDef="let request">
                @if (canDecide() && isOpen(request)) {
                  <div class="row-actions">
                    <button mat-flat-button (click)="approve(request)">{{ 'Approve' | t }}</button>
                    <button mat-stroked-button class="danger" (click)="reject(request)">{{ 'Reject' | t }}</button>
                  </div>
                } @else if (canDecide() && request.cancellationRequestedAt) {
                  <div class="row-actions">
                    <button mat-stroked-button class="danger" (click)="decideCancellation(request, 'approve')">{{ 'Cancel leave' | t }}</button>
                    <button mat-stroked-button (click)="decideCancellation(request, 'decline')">{{ 'Keep leave' | t }}</button>
                  </div>
                } @else {
                  <span>{{ request.status === 'Pending' && request.managerApprovedAt ? ('Waiting for HR' | t) : ((request.status | leaveStatus).label | t) }}</span>
                  @if (hr() && request.recordedByHr && request.status === 'Approved') {
                    <button mat-button class="danger" (click)="cancelRecorded(request)">{{ 'Cancel leave' | t }}</button>
                  }
                }
              </td>
            </ng-container>

            <tr mat-header-row *matHeaderRowDef="columns()"></tr>
            <tr mat-row *matRowDef="let row; columns: columns()"></tr>
          </table>
        }
        <app-list-state
          [loading]="store.loading()"
          [loadingMore]="store.loadingMore()"
          [columns]="columnNames()"
          [failed]="store.loadFailed()"
          [empty]="store.currentRequests().length === 0"
          icon="task_alt"
          [text]="'Nothing is waiting for you.' | t"
          (retry)="load()" />
        @if (store.nextCursor() && !store.loadingMore()) {
          <button mat-button (click)="store.loadMore()">{{ 'Load more' | t }}</button>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .needs-file {
      display: block;
      color: var(--mat-sys-error);
    }

    .asks-to-cancel {
      display: block;
      font-weight: 500;
    }

    .selection {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      margin-bottom: 12px;
    }

    .filters {
      display: flex;
      flex-wrap: wrap;
      gap: 12px;
      margin-bottom: 12px;
    }

    .filters mat-form-field {
      flex: 0 1 180px;
    }
  `
})
export class LeaveDecisionsComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveRequestStore);
  readonly leaveTypes = inject(LeaveTypeStore);

  readonly hr = input(false, { transform: booleanAttribute });
  /** HR can look at all requests, but the manager of a team decides about it. */
  readonly everybody = signal(false);
  readonly canDecide = computed(() => !this.hr() || !this.everybody());
  readonly columns = computed(() =>
    [...(this.canDecide() ? ['select'] : []), 'employee', 'leaveType', 'dates', 'days', 'reason', 'actions']);
  readonly columnNames = computed(() => [
    ...(this.canDecide() ? [''] : []),
    ...(['Employee', 'Type', 'Dates', 'Days', 'Reason'] as const).map((name) => this.i18n.t(name)),
    ''
  ]);

  readonly noIds: ReadonlySet<string> = new Set();
  readonly selectedIds = signal(this.noIds);
  /** The API takes no more at once. */
  readonly selectable = computed(() =>
    this.canDecide() ? this.store.currentRequests().filter((request) => this.isOpen(request)).slice(0, 100) : []);
  /** What left the list, for example through a filter, is not approved without being seen. */
  readonly selected = computed(() => this.selectable().filter((request) => this.selectedIds().has(request.id)));
  readonly approving = signal(false);
  readonly failures = signal<{ id: string; text: string }[]>([]);

  statusFilter: StatusFilter = 'Pending';
  typeFilter: LeaveType | '' = '';
  dateFromFilter = '';
  dateToFilter = '';

  /** After the manager approved long leave, only HR can decide. */
  isOpen(request: LeaveRequest): boolean {
    return request.status === 'Pending' && (this.hr() || !request.managerApprovedAt);
  }

  setEverybody(value: boolean): void {
    this.everybody.set(value);
    void this.load();
  }

  setStatusFilter(value: StatusFilter): void {
    this.statusFilter = value;
    void this.load();
  }

  setTypeFilter(value: LeaveType | ''): void {
    this.typeFilter = value;
    void this.load();
  }

  setDateFromFilter(value: string): void {
    this.dateFromFilter = value;
    void this.load();
  }

  setDateToFilter(value: string): void {
    this.dateToFilter = value;
    void this.load();
  }

  load(): Promise<void> {
    this.selectedIds.set(this.noIds);
    this.failures.set([]);
    const params: Record<string, string> = {};
    if (this.hr() && !this.everybody()) {
      params['withoutManager'] = 'true';
    }
    if (this.statusFilter === 'CancellationRequested') {
      params['cancellationRequested'] = 'true';
    } else if (this.statusFilter) {
      params['status'] = this.statusFilter;
    }
    if (this.typeFilter) {
      params['leaveType'] = this.typeFilter;
    }
    if (this.dateFromFilter) {
      params['dateFrom'] = this.dateFromFilter;
    }
    if (this.dateToFilter) {
      params['dateTo'] = this.dateToFilter;
    }
    return this.store.load(params);
  }

  ngOnInit(): void {
    void this.load();
  }

  async cancelRecorded(request: LeaveRequest): Promise<void> {
    const data: ConfirmDialogData = {
      title: this.i18n.t('Cancel the leave of {name}?', { name: request.employeeName }),
      text: this.i18n.t('{type} leave, {period}. They get the days back.', {
        type: this.i18n.leaveType(request.leaveType),
        period: formatPeriod(request.startDate, request.endDate, this.i18n.lang())
      }),
      confirm: this.i18n.t('Cancel leave'),
      dismiss: this.i18n.t('Keep leave')
    };
    if (!(await firstValueFrom(this.dialog.open(ConfirmDialogComponent, { data }).afterClosed()))) {
      return;
    }

    const error = await this.store.cancel(request);
    this.snackBar.open(error ?? this.i18n.t('Leave cancelled'), this.i18n.t('Close'), { duration: 2500 });
  }

  async approve(request: LeaveRequest): Promise<void> {
    const ok = await this.store.approveOptimistic(request);
    this.snackBar.open(ok ? this.i18n.t('Request approved') : this.store.lastError() ?? this.i18n.t('Approve failed'), this.i18n.t('Close'), { duration: 2500 });
  }

  select({ id }: LeaveRequest, checked: boolean): void {
    this.selectedIds.update((ids) => new Set(checked ? [...ids, id] : [...ids].filter((other) => other !== id)));
  }

  selectAll(checked: boolean): void {
    this.selectedIds.set(new Set(checked ? this.selectable().map((request) => request.id) : []));
  }

  async approveSelected(): Promise<void> {
    const requests = this.selected();
    this.approving.set(true);
    const results = await this.store.approveAll(requests);
    this.approving.set(false);
    if (!results) {
      this.snackBar.open(this.store.lastError() ?? this.i18n.t('Approve failed'), this.i18n.t('Close'), { duration: 4000 });
      return;
    }

    const byId = new Map(requests.map((request) => [request.id, request]));
    this.failures.set(results.filter((result) => !result.approved).map(({ id, message }) => {
      const request = byId.get(id)!;
      const period = formatPeriod(request.startDate, request.endDate, this.i18n.lang());
      return { id, text: `${request.employeeName}, ${period}: ${message ? this.i18n.fromApi(message) : this.i18n.t('Approve failed')}` };
    }));
    this.selectedIds.set(this.noIds);
    this.snackBar.open(
      this.i18n.t('{count} requests approved', { count: results.length - this.failures().length }),
      this.i18n.t('Close'), { duration: 4000 });
  }

  async decideCancellation(request: LeaveRequest, decision: 'approve' | 'decline'): Promise<void> {
    const error = await this.store.decideCancellation(request, decision);
    this.snackBar.open(
      error ?? this.i18n.t(decision === 'approve' ? 'Leave cancelled' : 'Leave stays approved'),
      this.i18n.t('Close'),
      { duration: 2500 });
  }

  openFiles(request: LeaveRequest): void {
    const data: AttachmentsDialogData = { request, own: false };
    this.dialog.open(AttachmentsDialogComponent, { data, width: '520px' });
  }

  openComments(request: LeaveRequest): void {
    this.dialog.open(CommentsDialogComponent, { data: request, width: '520px' });
  }

  async reject(request: LeaveRequest): Promise<void> {
    const reason = await firstValueFrom(this.dialog.open(RejectDialogComponent, { data: request, width: '480px' }).afterClosed());
    if (!reason) {
      return;
    }

    const ok = await this.store.reject(request, reason);
    this.snackBar.open(ok ? this.i18n.t('Request rejected') : this.store.lastError() ?? this.i18n.t('Reject failed'), this.i18n.t('Close'), { duration: 2500 });
  }
}
