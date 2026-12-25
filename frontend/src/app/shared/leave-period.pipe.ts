import { Pipe, PipeTransform } from '@angular/core';
import { LeaveRequest } from '../core/models';
import { formatPeriod } from './date-only';

@Pipe({ name: 'leavePeriod' })
export class LeavePeriodPipe implements PipeTransform {
  transform({ startDate, endDate }: Pick<LeaveRequest, 'startDate' | 'endDate'>): string {
    return formatPeriod(startDate, endDate);
  }
}
