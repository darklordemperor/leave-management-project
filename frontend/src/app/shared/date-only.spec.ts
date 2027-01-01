import { countWorkingDays, formatPeriod, readableDates, toDateOnly } from './date-only';

describe('countWorkingDays', () => {
  // The same cases as WorkingDaysTests in the backend. 1 March 2027 is a Monday
  it.each([
    [new Date(2027, 2, 1), new Date(2027, 2, 1), 1],
    [new Date(2027, 2, 5), new Date(2027, 2, 8), 2],
    [new Date(2027, 2, 6), new Date(2027, 2, 7), 0],
    [new Date(2027, 2, 1), new Date(2027, 2, 14), 10],
    [new Date(2027, 2, 6), new Date(2027, 2, 15), 6],
    [new Date(2027, 2, 2), new Date(2027, 2, 1), 0],
    // The day has 23 hours in Europe, and the default of the form has a time
    [new Date(2027, 2, 26, 15, 30), new Date(2027, 2, 29), 2]
  ])('counts %s to %s', (start, end, expected) => {
    expect(countWorkingDays(start, end)).toBe(expected);
  });
});

describe('countWorkingDays with other working days', () => {
  const holiday = new Set(['2027-03-06']);

  it.each([
    [[1, 2, 3], undefined, 3],
    [[1, 2, 3, 4, 5, 6], undefined, 6],
    // A Saturday, which is only a holiday for who works then
    [[1, 2, 3, 4, 5, 6], holiday, 5],
    [[1, 2, 3], holiday, 3]
  ])('counts a week of %s', (days, holidays, expected) => {
    expect(countWorkingDays(new Date(2027, 2, 1), new Date(2027, 2, 7), holidays, new Set(days))).toBe(expected);
  });
});

describe('readableDates', () => {
  it('changes only what is a date', () => {
    expect(readableDates('From 2027-01-18 to 2027-01-19: ticket 2027-99-99')).toBe('From 18 Jan 2027 to 19 Jan 2027: ticket 2027-99-99');
  });
});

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
