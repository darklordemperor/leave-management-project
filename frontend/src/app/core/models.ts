export * from './api-types.generated';

export type UserRole = 'HRAdmin' | 'Manager' | 'Employee';
/** The name of a leave type: Annual, Sick, Personal, or one that HR added. */
export type LeaveType = string;
export type HalfDayPart = 'Full' | 'Morning' | 'Afternoon';
export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled' | 'Expired';
export type NotificationType =
  | 'RequestApproved'
  | 'RequestRejected'
  | 'RequestCancelled'
  | 'RequestExpired'
  | 'PendingReminder'
  | 'CancellationRequested'
  | 'CancellationApproved'
  | 'CancellationDeclined'
  | 'LeaveRecorded'
  | 'LeaveRecordCancelled'
  | 'LeaveDaysReturned'
  | 'LeaveAfterLastDay'
  | 'CarryOverReminder'
  | 'LeaveForwardedToHr'
  | 'SecondApprovalNeeded'
  | 'CommentAdded'
  | 'OvertimeRequested'
  | 'OvertimeApproved'
  | 'OvertimeRejected';

export interface AuthSession {
  accessToken: string;
  refreshToken: string;
  username: string;
  role: UserRole;
  userId: string;
}

export interface AuthResponse {
  accessToken: string;
  refreshToken: string;
}

export interface ApiResponse<T> {
  success: boolean;
  data: T | null;
  message?: string | null;
  code?: string | null;
}

/** One page of a list. The cursor gets the next page, and is null on the last one. */
export interface Page<T> {
  items: T[];
  nextCursor: string | null;
}

export interface LeaveRequest {
  id: string;
  employeeId: string;
  employeeName: string;
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  /** What the request costs. Days without work and public holidays are free; half-day costs 0.5. */
  days: number;
  halfDay?: HalfDayPart;
  reason: string;
  status: LeaveStatus;
  rejectionReason?: string | null;
  createdAt: string;
  updatedAt: string;
  expiresAt: string;
  version: number;
  attachmentCount?: number;
  /** The leave policy wants a file before a manager can approve it. */
  attachmentRequired?: boolean;
  /** Set while the manager has to decide whether approved leave is cancelled. */
  cancellationRequestedAt?: string | null;
  cancellationReason?: string | null;
  /** HR entered it for the employee, and can cancel it again. */
  recordedByHr?: boolean;
  /** Set for long leave that waits for HR, after the manager approved it. */
  managerApprovedAt?: string | null;
  commentCount?: number;
}

export interface LeaveComment {
  id: string;
  authorName: string;
  isOwn: boolean;
  text: string;
  createdAt: string;
}

/** Overtime for which an employee wants time off. */
export interface OvertimeRequest {
  id: string;
  employeeId: string;
  employeeName: string;
  workedOn: string;
  days: number;
  reason: string;
  status: Exclude<LeaveStatus, 'Expired'>;
  rejectionReason?: string | null;
  /** The last day on which the time off can be taken, when approved. */
  expiresOn?: string | null;
  createdAt: string;
}

export interface CompensatoryBalance {
  daysLeft: number;
  /** The next one first. */
  expiring: { expiresOn: string; days: number }[];
}

export interface Department {
  id: string;
  name: string;
  people: number;
}

/** Days on which nobody can take planned leave. */
export interface BlockedPeriod {
  id: string;
  startDate: string;
  endDate: string;
  /** Null for everybody. */
  department?: string | null;
  reason: string;
}

export interface CompanySignIn {
  isEnabled: boolean;
  /** Such as Microsoft. */
  name: string;
}

export interface CompanyAccount {
  email?: string | null;
  linkedAt: string;
}

export interface InvitationCheck {
  role: UserRole;
  name?: string | null;
  /** HR chose the manager already. */
  hasManager: boolean;
  /** Empty when HR has no list, and then any name is fine. */
  departments: string[];
}

export interface NotificationItem {
  id: string;
  message: string;
  type: NotificationType;
  isRead: boolean;
  createdAt: string;
  leaveRequestId?: string | null;
}

export interface NotificationPage extends Page<NotificationItem> {
  unreadCount: number;
}

export interface AdminUser {
  id: string;
  username: string;
  role: UserRole;
  firstName?: string | null;
  lastName?: string | null;
  department?: string | null;
  managerUsername?: string | null;
  createdAt: string;
  annualLeaveBalance?: number | null;
  sickLeaveBalance?: number | null;
  /** Balances of the leave types that HR added, by name. */
  otherLeaveBalances?: Record<string, number> | null;
  isActive?: boolean;
  isLockedOut?: boolean;
  hasTwoFactor?: boolean;
  /** Names of the days, such as Monday. */
  workingDays?: string[] | null;
  /** The account closes when this day is over. */
  lastWorkingDay?: string | null;
  /** Annual days that were used, but are more than the part of the year until the last working day. */
  annualDaysTooMany?: number;
  /** When the work began, if that was before the account. */
  employedSince?: string | null;
}

export interface ActivityLog {
  id: string;
  action:
    | 'LeaveRequested'
    | 'LeaveUpdated'
    | 'LeaveApproved'
    | 'LeaveRejected'
    | 'LeaveCancelled'
    | 'LeaveExpired'
    | 'EmployeeManagerChanged'
    | 'EmployeeBalanceAdjusted'
    | 'YearlyRolloverCompleted'
    | 'UserDeactivated'
    | 'UserReactivated'
    | 'CancellationRequested'
    | 'CancellationDeclined'
    | 'LeaveRecorded'
    | 'ProfileChanged'
    | 'SettingsChanged'
    | 'LeaveDaysReturned'
    | 'UserRoleChanged'
    | 'LastWorkingDayChanged'
    | 'LeaveForwardedToHr'
    | 'OvertimeRequested'
    | 'OvertimeApproved'
    | 'OvertimeRejected'
    | 'OvertimeCancelled';
  actorUserId: string;
  actorUsername: string;
  message: string;
  createdAt: string;
  leaveRequestId?: string | null;
}

export interface Invitation {
  id: string;
  code: string;
  role: UserRole;
  managerUsername?: string | null;
  createdAt: string;
  expiresAt: string;
  usedAt?: string | null;
  /** Who it is for, as a note of HR. */
  name?: string | null;
}

/** A line of a file with people to invite. */
export interface InvitationRow {
  line: number;
  name: string;
  role: string;
  managerUsername?: string | null;
  error?: string | null;
}

export interface ImportInvitationsResult {
  rows: InvitationRow[];
  /** Empty when a row has an error, or when the file was only checked. */
  created: Invitation[];
}

export interface PublicHoliday {
  id: string;
  date: string;
  name: string;
  createdAt: string;
  /** Requests that cost less now. Only in the answer to adding it. */
  leaveAdjusted?: number;
}

export interface TeamCalendarEntry {
  id: string;
  employeeId: string;
  employeeName: string;
  /** 'Away' for colleagues: only managers and HR admins see what it is. */
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  days: number;
  halfDay: HalfDayPart;
  status: LeaveStatus;
}

export interface TeamCalendarResponse {
  entries: TeamCalendarEntry[];
  holidays: PublicHoliday[];
}

export interface YearlyRollover {
  id: string;
  year: number;
  annualEntitlement: number;
  sickEntitlement: number;
  maxCarryOverDays: number;
  employeesUpdated: number;
  executedAt: string;
}

export interface RolloverPreview {
  year: number;
  alreadyCompleted: boolean;
  /** Conflicts first. */
  people: RolloverPreviewRow[];
}

export interface RolloverPreviewRow {
  userId: string;
  name: string;
  department: string;
  /** Annual days of the new year, with years of service and working days. */
  annualEntitlement?: number;
  sickEntitlement?: number;
  annualDaysNow: number;
  carriedOverDays: number;
  lostDays: number;
  annualDaysBooked: number;
  /** Less than 0 in a conflict. */
  newAnnualDays: number;
  newSickDays: number;
  /** Leave types of which more is booked than the new year gives. */
  conflicts: LeaveType[];
}

export interface LastWorkingDayResult {
  lastWorkingDay?: string | null;
  cancelledRequests: number;
  shortenedRequests: number;
  annualDaysLeft: number;
  annualDaysTooMany: number;
}

/** A device on which the user is signed in. */
export interface SignedInDevice {
  id: string;
  userAgent?: string | null;
  ipAddress?: string | null;
  startedAt: string;
  lastUsedAt: string;
  isCurrent: boolean;
}

export interface ApproveResult {
  id: string;
  approved: boolean;
  message?: string | null;
  code?: string | null;
}

export interface NotificationPreference {
  emailEnabled: boolean;
  emailAddress?: string | null;
  language?: 'en' | 'th';
  /** Password reset links and summary emails only go to a confirmed address. */
  emailConfirmed?: boolean;
  summaryEmail?: SummaryEmail;
}

/** An email for managers and HR with what waits for them and who is away. */
export type SummaryEmail = 'Off' | 'Daily' | 'Weekly';

export interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
}

export interface TwoFactorSetup {
  secret: string;
  uri: string;
}

export interface LeaveAttachment {
  id: string;
  leaveRequestId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  createdAt: string;
}

export interface ManagerDelegation {
  id: string;
  managerId: string;
  delegateManagerId: string;
  delegateUsername: string;
  startDate: string;
  endDate: string;
  createdAt: string;
}

export interface LeavePolicy {
  defaultAnnualDays: number;
  defaultSickDays: number;
  annualMinNoticeDays: number;
  sickAttachmentThresholdDays: number;
  /** Who joins during a year gets the annual days of the months that are left. */
  prorateFirstYear?: boolean;
  /** Month and day until which carried-over days can be used, such as 03-31. Null when they do not expire. */
  carryOverExpiry?: string | null;
  /** 0 keeps the files forever. */
  attachmentRetentionMonths?: number;
  /** 0 keeps the notifications forever. */
  notificationRetentionMonths?: number;
  /** Older months of the activity log go into files. 0 keeps all in the list. */
  activityLogRetentionMonths?: number;
  /** More annual days by full years of service. */
  serviceSteps?: { years: number; extraDays: number }[] | null;
  /** Who works on fewer than five days gets fewer days. */
  scaleByWorkingDays?: boolean;
  /** Leave of this many days needs HR after the manager. 0 for never. */
  secondApprovalDays?: number;
  compensatoryDaysValidFor?: number;
  updatedAt: string;
}

/** Another system that gets messages about approved leave. */
export interface Webhook {
  id: string;
  name: string;
  url: string;
  createdAt: string;
  lastDeliveredAt?: string | null;
  waiting: number;
  /** Given up after six attempts. */
  failed: number;
  lastError?: string | null;
}

export interface CreatedWebhook {
  webhook: Webhook;
  secret: string;
}

/** With which another system reads approved leave. */
export interface ApiKey {
  id: string;
  name: string;
  /** The first characters. */
  start: string;
  createdAt: string;
  expiresAt?: string | null;
  lastUsedAt?: string | null;
}

export interface CreatedApiKey {
  apiKey: ApiKey;
  key: string;
}

/** A request that is not sent yet. Everything can be missing. */
export interface LeaveDraft {
  id: string;
  leaveType?: LeaveType | null;
  startDate?: string | null;
  endDate?: string | null;
  halfDay: HalfDayPart;
  reason: string;
  updatedAt: string;
}

/** An event that did not become a notification. Without a type it could not even be read. */
export interface FailedEvent {
  id: string;
  type?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  error: string;
  failedAt: string;
}

export interface ActivityArchive {
  id: string;
  /** The first day of the month. */
  month: string;
  entries: number;
  createdAt: string;
}

export interface CalendarFeedToken {
  token: string;
  feedPath: string;
}

export interface AnalyticsSummary {
  year: number;
  totalRequests: number;
  approvedRequests: number;
  rejectedRequests: number;
  pendingRequests: number;
  averageApprovalHours: number;
  byMonth: { month: number; requests: number; totalDays: number }[];
  byDepartment: { department: string; requests: number; totalDays: number }[];
  byType: { leaveType: string; requests: number; totalDays: number }[];
}

export interface LoginAttempt {
  id: string;
  username: string;
  succeeded: boolean;
  failureReason?: string | null;
  ipAddress?: string | null;
  createdAt: string;
}

export interface TeamLeaveLimit {
  /** Null for no limit. */
  maxAwayPerDay: number | null;
}

export interface LeaveAvailability extends TeamLeaveLimit {
  annualDaysLeft: number;
  sickDaysLeft: number;
  fullDays: string[];
  holidays?: string[];
  /** Balances of the leave types that HR added, by name. A type without a balance is missing. */
  otherDaysLeft?: Record<string, number> | null;
  /** The year of these balances. */
  balanceYear?: number;
  /** Leave in a later year uses the days of that year. */
  upcomingYears?: LeaveYearBalance[] | null;
  /** Names of the days on which the employee works. */
  workingDays?: string[] | null;
  /** The part of the annual days that is from last year, and used first. */
  carriedOverDaysLeft?: number;
  /** The last day for them, or null for the whole year. */
  carryOverExpiresOn?: string | null;
  lastWorkingDay?: string | null;
}

export interface LeaveYearBalance {
  year: number;
  annualDaysLeft: number;
  sickDaysLeft: number;
  otherDaysLeft: Record<string, number>;
}

export interface LeaveBalanceChange {
  id: string;
  createdAt: string;
  year: number;
  leaveType: LeaveType;
  /** Negative for days that were taken. */
  days: number;
  /** Null for a year that has not started. */
  daysLeft: number | null;
  reason: 'Opening' | 'Entitlement' | 'CarriedOver' | 'LeaveTaken' | 'LeaveReturned' | 'HolidayReturned' | 'AdjustedByHr'
    | 'CarryOverExpired' | 'LastDayChanged' | 'Overtime' | 'OvertimeExpired';
  actorUsername: string;
  leaveRequestId?: string | null;
}

export interface LeaveTypeRules {
  name: LeaveType;
  thaiName: string;
  /** Null for a type without a balance. */
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
  isActive: boolean;
  /** Follows the leave policy. */
  builtIn: boolean;
}
