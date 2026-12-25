import { Pipe, PipeTransform } from '@angular/core';
import { readableDates } from './date-only';

@Pipe({ name: 'readableDates' })
export class ReadableDatesPipe implements PipeTransform {
  transform(text: string): string {
    return readableDates(text);
  }
}
