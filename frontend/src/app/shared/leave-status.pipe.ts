import { Pipe, PipeTransform } from '@angular/core';
import { Text } from '../core/i18n.store';
import { LeaveStatus } from '../core/models';

export interface LeaveStatusView {
  label: Text;
  cssClass: string;
}

@Pipe({
  name: 'leaveStatus'
})
export class LeaveStatusPipe implements PipeTransform {
  transform(status: LeaveStatus): LeaveStatusView {
    const labels: Record<LeaveStatus, LeaveStatusView> = {
      Pending: { label: 'Pending', cssClass: 'status-pending' },
      Approved: { label: 'Approved', cssClass: 'status-approved' },
      Rejected: { label: 'Rejected', cssClass: 'status-rejected' },
      Cancelled: { label: 'Cancelled', cssClass: 'status-cancelled' },
      Expired: { label: 'Expired', cssClass: 'status-expired' }
    };

    return labels[status] ?? { label: status, cssClass: 'status-unknown' };
  }
}
