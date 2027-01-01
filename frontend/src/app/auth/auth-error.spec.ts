import { HttpErrorResponse } from '@angular/common/http';
import { authErrorMessage } from './auth-error';

describe('authErrorMessage', () => {
  it.each([
    [429, 'Too many attempts. Please wait a minute and try again.'],
    [503, 'The service is not available. Please try again.'],
    [0, 'The service is not available. Please try again.'],
    [401, 'Registration failed']
  ])('explains status %i', (status, expected) => {
    expect(authErrorMessage(new HttpErrorResponse({ status }), 'Registration failed')).toBe(expected);
  });

  it.each([
    [403, 'ACCOUNT_DEACTIVATED', 'This account is deactivated. Please ask HR.'],
    [429, 'ACCOUNT_LOCKED', 'This account is locked after too many wrong passwords. Try again later, or reset your password.']
  ])('explains %i %s', (status, code, expected) => {
    expect(authErrorMessage(new HttpErrorResponse({ status, error: { code } }), 'Invalid username or password')).toBe(expected);
  });
});
