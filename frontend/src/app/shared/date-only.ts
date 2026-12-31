/** The day as the user sees it. toISOString() would give the day in UTC, which is the day before at midnight in Thailand. */
export function toDateOnly(date: Date): string {
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${date.getFullYear()}-${month}-${day}`;
}

export type AppLanguage = 'en' | 'th';

/** Thai would count the years from Buddha, but the date fields of browsers and the exports do not. */
export const LOCALES: Record<AppLanguage, string> = { en: 'en-GB', th: 'th-TH-u-ca-gregory' };

// Dates without a time have no time zone, so both sides use UTC
const dayFormat = (lang: AppLanguage) =>
  new Intl.DateTimeFormat(LOCALES[lang], { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
const DAY_FORMATS: Record<AppLanguage, Intl.DateTimeFormat> = { en: dayFormat('en'), th: dayFormat('th') };

/** For example "7–8 Jan 2027", or "7 Jan 2027" for one day. */
export function formatPeriod(startDate: string, endDate: string, lang: AppLanguage = 'en'): string {
  return DAY_FORMATS[lang].formatRange(new Date(startDate), new Date(endDate));
}

/** The API writes days as 2027-01-07 into its texts. */
export function readableDates(text: string, lang: AppLanguage = 'en'): string {
  return text.replace(/\b\d{4}-\d{2}-\d{2}\b/g, (day) => {
    const date = new Date(day);
    return Number.isNaN(date.getTime()) ? day : DAY_FORMATS[lang].format(date);
  });
}

/** Monday to Friday, excluding optional public holidays. A typed year can be far away, so this does not look at every day. */
export function countWorkingDays(start: Date, end: Date, holidays?: ReadonlySet<string>): number {
  const days = (utcDay(end) - utcDay(start)) / 86_400_000 + 1;
  if (days < 1) {
    return 0;
  }

  const afterLastWeek = Array.from({ length: days % 7 }, (_, day) => (start.getDay() + day) % 7);
  const weekdays = Math.floor(days / 7) * 5 + afterLastWeek.filter((weekday) => weekday !== 0 && weekday !== 6).length;
  if (!holidays || holidays.size === 0) {
    return weekdays;
  }

  const startStr = toDateOnly(start);
  const endStr = toDateOnly(end);
  let weekdayHolidays = 0;
  for (const holiday of holidays) {
    if (holiday >= startStr && holiday <= endStr) {
      const dayOfWeek = new Date(`${holiday}T00:00:00Z`).getUTCDay();
      if (dayOfWeek !== 0 && dayOfWeek !== 6) {
        weekdayHolidays++;
      }
    }
  }
  return Math.max(0, weekdays - weekdayHolidays);
}

function utcDay(date: Date): number {
  return Date.UTC(date.getFullYear(), date.getMonth(), date.getDate());
}
