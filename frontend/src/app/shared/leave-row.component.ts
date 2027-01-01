import { booleanAttribute, Component, input } from '@angular/core';
import { LeaveRequest } from '../core/models';
import { LeavePeriodPipe } from './leave-period.pipe';
import { LeaveStatusPipe } from './leave-status.pipe';
import { LeaveTypeNamePipe } from './leave-type-name.pipe';
import { LeaveTypeComponent } from './leave-type.component';
import { TranslatePipe } from './translate.pipe';

/** One request in a list. What is inside the element comes below the dates. */
@Component({
  selector: 'app-leave-row',
  imports: [LeavePeriodPipe, LeaveStatusPipe, LeaveTypeComponent, LeaveTypeNamePipe, TranslatePipe],
  template: `
    @let leave = request();
    @let status = leave.status | leaveStatus;
    <app-leave-type [type]="leave.leaveType" iconOnly />
    <div class="text">
      <strong>{{ showEmployee() ? leave.employeeName : (leave.leaveType | leaveType) }}</strong>
      <span class="muted">
        @if (showEmployee()) {
          {{ leave.leaveType | leaveType }} ·
        }
        {{ leave | leavePeriod }} · {{ leave.days }}&nbsp;{{ (leave.days === 1 ? 'day' : 'days') | t }}
      </span>
      @if (leave.recordedByHr) {
        <span class="muted">{{ 'Entered by HR' | t }}</span>
      }
      @if (leave.status === 'Pending' && leave.managerApprovedAt) {
        <span class="muted">{{ 'The manager approved it. Waiting for HR.' | t }}</span>
      }
      <ng-content />
    </div>
    <span class="status-badge" [class]="status.cssClass">{{ status.label | t }}</span>
  `,
  styles: `
    :host {
      display: flex;
      align-items: center;
      gap: 16px;
      padding: 12px 0;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }

    :host(:first-child) {
      border-top: 0;
    }

    .text {
      display: grid;
      flex: 1;
      gap: 2px;
      min-width: 0;
      overflow-wrap: anywhere;
    }
  `
})
export class LeaveRowComponent {
  readonly request = input.required<LeaveRequest>();
  readonly showEmployee = input(false, { transform: booleanAttribute });
}
