import { HttpErrorResponse } from '@angular/common/http';
import { Text } from '../core/i18n.store';

/** The credentials are not to blame when Nginx refuses the request or no backend answers. */
export function authErrorMessage(error: unknown, otherwise: Text): Text {
  const status = error instanceof HttpErrorResponse ? error.status : null;
  if (status === 429) {
    return 'Too many attempts. Please wait a minute and try again.';
  }
  return status === 0 || status === 503 ? 'The service is not available. Please try again.' : otherwise;
}
