import { toDateOnly } from './date-only';

describe('toDateOnly', () => {
  // The first fails with UTC days east of London, the last one west of it
  it.each([
    [new Date(2026, 11, 29, 0, 0), '2026-12-29'],
    [new Date(2027, 0, 5, 12, 0), '2027-01-05'],
    [new Date(2026, 11, 31, 23, 59), '2026-12-31']
  ])('keeps the picked day of %s', (date, expected) => {
    expect(toDateOnly(date)).toBe(expected);
  });
});
