import { formatPeriod, toDateOnly } from './date-only';

describe('formatPeriod', () => {
  it.each([
    ['2027-01-07', '2027-01-07', '7 Jan 2027'],
    ['2027-01-07', '2027-01-08', '7 – 8 Jan 2027'],
    ['2027-01-29', '2027-02-02', '29 Jan – 2 Feb 2027'],
    ['2026-12-31', '2027-01-04', '31 Dec 2026 – 4 Jan 2027']
  ])('writes %s to %s', (start, end, expected) => {
    // Whether there are spaces around the dash, and which, depends on the browser
    expect(formatPeriod(start, end).replace(/\s*–\s*/, ' – ')).toBe(expected);
  });
});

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
