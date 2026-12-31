import { booleanAttribute, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { LeaveType } from '../core/models';
import { TranslatePipe } from './translate.pipe';

/** Icon and name of a leave type in its own color, or only the icon next to a text that has the name already. */
@Component({
  selector: 'app-leave-type',
  imports: [MatIconModule, TranslatePipe],
  template: `
    <mat-icon aria-hidden="true">{{ icons[type()] }}</mat-icon>
    @if (!iconOnly()) {
      {{ type() | t }}
    }
  `,
  host: { '[class]': 'type().toLowerCase()', '[class.icon-only]': 'iconOnly()' },
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      padding: 4px 12px 4px 8px;
      border-radius: 999px;
      font-weight: 500;
      white-space: nowrap;
    }

    :host(.icon-only) {
      padding: 10px;
    }

    mat-icon {
      width: 20px;
      height: 20px;
      font-size: 20px;
    }

    :host(.annual) {
      background: #d8f3ee;
      color: #00574b;
    }

    :host(.sick) {
      background: #fde2ec;
      color: #93104a;
    }

    :host(.personal) {
      background: #ece4fb;
      color: #51309c;
    }
  `
})
export class LeaveTypeComponent {
  readonly type = input.required<LeaveType>();
  readonly iconOnly = input(false, { transform: booleanAttribute });
  readonly icons: Record<LeaveType, string> = { Annual: 'beach_access', Sick: 'medical_services', Personal: 'person' };
}
