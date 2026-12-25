import { booleanAttribute, Component, input } from '@angular/core';

/** A gray shape in the place of something that is still loading. Give it the size of the real thing, so nothing jumps. */
@Component({
  selector: 'app-skeleton',
  template: '',
  host: {
    'aria-hidden': 'true',
    '[style.width]': 'width()',
    '[style.height]': 'height()',
    '[class.round]': 'round()'
  },
  styles: `
    :host {
      display: block;
      max-width: 100%;
      border-radius: 6px;
      background: linear-gradient(
          90deg,
          transparent 30%,
          var(--app-skeleton-shine, rgb(255 255 255 / 65%)) 50%,
          transparent 70%
        )
        var(--app-skeleton-color, var(--mat-sys-surface-container-highest));
      background-size: 300% 100%;
      /* Appears a moment later, because an answer that comes at once should not flicker */
      animation:
        appear 200ms 120ms both,
        shine 1.6s linear infinite;
    }

    :host(.round) {
      border-radius: 999px;
    }

    @keyframes appear {
      from {
        opacity: 0;
      }
    }

    @keyframes shine {
      from {
        background-position: 100% 0;
      }
      to {
        background-position: 0 0;
      }
    }

    @media (prefers-reduced-motion: reduce) {
      :host {
        background-image: none;
        animation: appear 1ms 120ms both;
      }
    }
  `
})
export class SkeletonComponent {
  readonly width = input('100%');
  readonly height = input('14px');
  readonly round = input(false, { transform: booleanAttribute });
}
