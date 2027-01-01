import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar, MatSnackBarModule } from '@angular/material/snack-bar';
import { MatTableModule } from '@angular/material/table';
import { firstValueFrom } from 'rxjs';
import { API_BASE_URL } from '../core/api';
import { I18nStore } from '../core/i18n.store';
import { LeaveTypeStore } from '../core/leave-type.store';
import { LeaveRequestStore } from '../core/leave-request.store';
import { ApiResponse, LeaveRequest, LeaveStatus, LeaveType, ManagerDelegation } from '../core/models';
import { TeamStore } from '../core/team.store';
import { AttachmentsDialogComponent, AttachmentsDialogData } from '../shared/attachments-dialog.component';
import { LeavePeriodPipe } from '../shared/leave-period.pipe';
import { LeaveStatusPipe } from '../shared/leave-status.pipe';
import { LeaveTypeNamePipe } from '../shared/leave-type-name.pipe';
import { LeaveTypeComponent } from '../shared/leave-type.component';
import { ListStateComponent } from '../shared/list-state.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { RejectDialogComponent } from './reject-dialog.component';
import { TranslatePipe } from '../shared/translate.pipe';

/** Leave somebody asks to cancel is still approved, so it is no status of its own. */
type StatusFilter = LeaveStatus | 'CancellationRequested' | '';

@Component({
  selector: 'app-manager-requests',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatSnackBarModule,
    MatTableModule,
    LeavePeriodPipe,
    LeaveStatusPipe,
    LeaveTypeComponent,
    LeaveTypeNamePipe,
    ListStateComponent,
    SkeletonComponent,
    TranslatePipe
  ],
  template: `
    <section class="content-layout single">
      <h1 class="page-title">{{ 'Team requests' | t }}</h1>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Team limit' | t }}</h2></mat-card-header>
        <mat-card-content>
          @if (team.limitLoading()) {
            <span class="cdk-visually-hidden" role="status">{{ 'Loading…' | t }}</span>
            <div class="team-limit" aria-hidden="true">
              <div class="limit-field"><app-skeleton height="56px" /><app-skeleton class="hint" width="80%" height="12px" /><app-skeleton class="hint" width="20%" height="12px" /></div>
              <app-skeleton class="save" width="78px" height="40px" round />
            </div>
          } @else if (team.limit() === undefined) {
            <app-list-state failed (retry)="loadLimit()" />
          } @else {
            <form class="team-limit" (submit)="saveLimit($event)">
              <mat-form-field appearance="outline" subscriptSizing="dynamic">
                <mat-label>{{ 'People away per day' | t }}</mat-label>
                <input matInput type="number" min="1" max="1000" step="1" [placeholder]="'No limit' | t" [formControl]="limit" />
                <mat-hint>{{ 'Empty for no limit. Sick leave and weekends do not count.' | t }}</mat-hint>
                <mat-error>{{ '1 to 1000, or empty for no limit' | t }}</mat-error>
              </mat-form-field>
              <button mat-flat-button type="submit">{{ 'Save' | t }}</button>
            </form>
          }
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Approval delegation' | t }}</h2></mat-card-header>
        <mat-card-content>
          <form class="filters" [formGroup]="delegationForm" (ngSubmit)="addDelegation()">
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'Delegate manager username' | t }}</mat-label>
              <input matInput formControlName="delegateUsername" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'From' | t }}</mat-label>
              <input matInput type="date" formControlName="startDate" />
            </mat-form-field>
            <mat-form-field appearance="outline" subscriptSizing="dynamic">
              <mat-label>{{ 'To' | t }}</mat-label>
              <input matInput type="date" formControlName="endDate" />
            </mat-form-field>
            <button mat-flat-button type="submit">{{ 'Delegate' | t }}</button>
          </form>
          @for (d of delegations(); track d.id) {
            <div class="row-actions">
              <span>{{ d.delegateUsername }} ({{ d | leavePeriod }})</span>
              <button mat-button class="danger" (click)="revokeDelegation(d)">{{ 'Revoke' | t }}</button>
            </div>
          }
        </mat-card-content>
      </mat-card>
      <mat-card>
        <mat-card-header><h2 mat-card-title>{{ 'Team leave requests' | t }}</h2></mat-card-header>
        <mat-card-content>
          <div class="filters">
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
          @if (store.currentRequests().length > 0) {
            <table mat-table [dataSource]="store.currentRequests()" class="data-table">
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
                  @if (request.cancellationRequestedAt) {
                    <span class="asks-to-cancel">{{ 'Asks to cancel: {reason}' | t: { reason: request.cancellationReason } }}</span>
                  }
                </td>
              </ng-container>
              <ng-container matColumnDef="actions">
                <th mat-header-cell *matHeaderCellDef><span class="cdk-visually-hidden">{{ 'Actions' | t }}</span></th>
                <td mat-cell *matCellDef="let request">
                  @if (request.status === 'Pending') {
                    <div class="row-actions">
                      <button mat-flat-button (click)="approve(request)">{{ 'Approve' | t }}</button>
                      <button mat-stroked-button class="danger" (click)="reject(request)">{{ 'Reject' | t }}</button>
                    </div>
                  } @else if (request.cancellationRequestedAt) {
                    <div class="row-actions">
                      <button mat-stroked-button class="danger" (click)="decideCancellation(request, 'approve')">{{ 'Cancel leave' | t }}</button>
                      <button mat-stroked-button (click)="decideCancellation(request, 'decline')">{{ 'Keep leave' | t }}</button>
                    </div>
                  } @else {
                    <span>{{ (request.status | leaveStatus).label | t }}</span>
                  }
                </td>
              </ng-container>

              <tr mat-header-row *matHeaderRowDef="columns"></tr>
              <tr mat-row *matRowDef="let row; columns: columns"></tr>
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
    </section>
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

    .limit-field {
      flex: 0 1 360px;
    }

    .hint {
      margin-top: 5px;
    }

    .save {
      align-self: start;
      margin-top: 8px;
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
export class ManagerRequestsComponent implements OnInit {
  private readonly i18n = inject(I18nStore);
  private readonly http = inject(HttpClient);
  private readonly fb = inject(FormBuilder);
  private readonly dialog = inject(MatDialog);
  private readonly snackBar = inject(MatSnackBar);
  readonly store = inject(LeaveRequestStore);
  readonly team = inject(TeamStore);
  readonly leaveTypes = inject(LeaveTypeStore);
  readonly delegations = signal<ManagerDelegation[]>([]);
  readonly delegationForm = this.fb.nonNullable.group({
    delegateUsername: ['', Validators.required],
    startDate: ['', Validators.required],
    endDate: ['', Validators.required]
  });
  readonly limit = new FormControl<number | null>(null, [
    Validators.min(1),
    Validators.max(1000),
    Validators.pattern(/^\d*$/)
  ]);
  readonly columns = ['employee', 'leaveType', 'dates', 'days', 'reason', 'actions'];
  readonly columnNames = computed(() => [
    ...(['Employee', 'Type', 'Dates', 'Days', 'Reason'] as const).map((name) => this.i18n.t(name)),
    ''
  ]);

  ngOnInit(): void {
    void this.load();
    void this.loadLimit();
    void this.loadDelegations();
  }

  async loadDelegations(): Promise<void> {
    try {
      const res = await firstValueFrom(
        this.http.get<ApiResponse<ManagerDelegation[]>>(`${API_BASE_URL}/api/team/delegations`)
      );
      this.delegations.set(res.data ?? []);
    } catch {
      // Optional section
    }
  }

  async addDelegation(): Promise<void> {
    if (this.delegationForm.invalid) {
      return;
    }

    try {
      const res = await firstValueFrom(
        this.http.post<ApiResponse<ManagerDelegation>>(`${API_BASE_URL}/api/team/delegations`, this.delegationForm.getRawValue())
      );
      if (res.data) {
        this.delegations.update((list) => [res.data!, ...list]);
        this.delegationForm.reset({ delegateUsername: '', startDate: '', endDate: '' });
        this.snackBar.open(this.i18n.t('Delegation created'), this.i18n.t('Close'), { duration: 2500 });
      }
    } catch (error) {
      const msg = error instanceof HttpErrorResponse && error.error?.message
        ? this.i18n.fromApi(error.error.message)
        : this.i18n.t('Delegation failed');
      this.snackBar.open(msg, this.i18n.t('Close'), { duration: 3000 });
    }
  }

  async revokeDelegation(delegation: ManagerDelegation): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`${API_BASE_URL}/api/team/delegations/${delegation.id}`));
      this.delegations.update((list) => list.filter((d) => d.id !== delegation.id));
      this.snackBar.open(this.i18n.t('Delegation revoked'), this.i18n.t('Close'), { duration: 2500 });
    } catch {
      this.snackBar.open(this.i18n.t('Could not revoke delegation'), this.i18n.t('Close'), { duration: 2500 });
    }
  }

  async loadLimit(): Promise<void> {
    this.limit.setValue(this.team.limit() ?? null);
    await this.team.loadLimit().catch(() => undefined);
    // Not over what the manager typed meanwhile
    if (this.limit.pristine) {
      this.limit.setValue(this.team.limit() ?? null);
    }
  }

  statusFilter: StatusFilter = 'Pending';
  typeFilter: LeaveType | '' = '';
  dateFromFilter = '';
  dateToFilter = '';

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
    const params: Record<string, string> = {};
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

  async saveLimit(event: Event): Promise<void> {
    event.preventDefault();
    if (this.limit.invalid) {
      return;
    }

    const error = await this.team.saveLimit(this.limit.value);
    this.snackBar.open(error ?? this.i18n.t('Limit saved'), this.i18n.t('Close'), { duration: 2500 });
  }

  async approve(request: LeaveRequest): Promise<void> {
    const ok = await this.store.approveOptimistic(request);
    this.snackBar.open(ok ? this.i18n.t('Request approved') : this.store.lastError() ?? this.i18n.t('Approve failed'), this.i18n.t('Close'), { duration: 2500 });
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

  async reject(request: LeaveRequest): Promise<void> {
    const reason = await firstValueFrom(this.dialog.open(RejectDialogComponent, { data: request, width: '480px' }).afterClosed());
    if (!reason) {
      return;
    }

    const ok = await this.store.reject(request, reason);
    this.snackBar.open(ok ? this.i18n.t('Request rejected') : this.store.lastError() ?? this.i18n.t('Reject failed'), this.i18n.t('Close'), { duration: 2500 });
  }
}
