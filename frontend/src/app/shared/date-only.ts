/** The day as the user sees it. toISOString() would give the day in UTC, which is the day before at midnight in Thailand. */
export function toDateOnly(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

// Dates without a time have no time zone, so both sides use UTC
const dayFormat = new Intl.DateTimeFormat('en-GB', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });

/** For example "7–8 Jan 2027", or "7 Jan 2027" for one day. */
export function formatPeriod(startDate: string, endDate: string): string {
  return dayFormat.formatRange(new Date(startDate), new Date(endDate));
}
