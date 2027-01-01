import { HttpErrorResponse } from '@angular/common/http';
import { Text } from '../core/i18n.store';

/** The credentials are not to blame when Nginx refuses the request or no backend answers. */
export function authErrorMessage(error: unknown, otherwise: Text): Text {
  const status = error instanceof HttpErrorResponse ? error.status : null;
  const code = error instanceof HttpErrorResponse ? error.error?.code : null;
  if (code === 'ACCOUNT_DEACTIVATED') {
    return 'This account is deactivated. Please ask HR.';
  }
  if (code === 'ACCOUNT_LOCKED') {
    return 'This account is locked after too many wrong passwords. Try again later, or reset your password.';
  }
  if (code === 'TWO_FACTOR_INVALID') {
    return 'The code is wrong or was used already. Wait for the next one.';
  }
  if (status === 429) {
    return 'Too many attempts. Please wait a minute and try again.';
  }
  return status === 0 || status === 503 ? 'The service is not available. Please try again.' : otherwise;
}
