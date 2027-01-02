/* eslint-disable */
// Auto-generated from OpenAPI v1. Do not edit manually.

export interface AddLeaveCommentRequest {
  text: string;
}

export interface AdminResetPasswordRequest {
  newPassword: string;
}

export interface ApproveLeaveRequest {
  id: string;
  version: number;
}

export interface ApproveLeaveRequestsRequest {
  requests: (ApproveLeaveRequest)[];
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

export interface ChangeUserRoleRequest {
  role: string;
  managerUsername?: string | null;
  replacementManagerUsername?: string | null;
}

export interface CheckInvitationRequest {
  registerKey: string;
}

export interface ConfirmEmailRequest {
  code: string | null;
}

export interface CreateApiKeyRequest {
  name: string | null;
  expiresOn?: string | null;
}

export interface CreateBlockedPeriodRequest {
  startDate: string;
  endDate: string;
  department: string | null;
  reason: string;
}

export interface CreateDelegationRequest {
  delegateUsername: string;
  startDate: string;
  endDate: string;
}

export interface CreateInvitationRequest {
  role: string;
  managerUsername?: string | null;
  expiresInDays?: number | null;
  name?: string | null;
}

export interface CreateLeaveRequestRequest {
  leaveType: string;
  startDate: string;
  endDate: string;
  reason: string;
  halfDay?: string | null;
  employeeId?: string | null;
  draftId?: string | null;
}

export interface CreateLeaveTypeRequest {
  name: string;
  thaiName: string;
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
}

export interface CreateOvertimeRequest {
  workedOn: string;
  days: number;
  reason: string;
}

export interface CreatePublicHolidayRequest {
  date: string;
  name: string;
}

export interface CreateWebhookRequest {
  name: string | null;
  url: string | null;
}

export interface DisableTwoFactorRequest {
  currentPassword: string | null;
  code: string | null;
}

export interface EnableTwoFactorRequest {
  code: string | null;
}

export interface ForgotPasswordRequest {
  username: string;
}

export type IFormFile = string;

export interface LinkCompanyAccountRequest {
  currentPassword: string;
}

export interface LoginRequest {
  username: string;
  password: string;
  newPassword?: string | null;
  code?: string | null;
}

export interface PushSubscriptionRequest {
  endpoint: string | null;
  p256dh: string | null;
  auth: string | null;
  language?: string | null;
}

export interface PushUnsubscribeRequest {
  endpoint: string | null;
}

export interface RegisterRequest {
  username: string;
  password: string;
  registerKey: string;
  role: string;
  firstName: string;
  lastName: string;
  department: string;
  managerUsername?: string | null;
}

export interface RejectLeaveRequestRequest {
  rejectionReason: string;
  version?: number | null;
}

export interface RequestCancellationRequest {
  reason: string;
}

export interface ResetPasswordRequest {
  token: string;
  newPassword: string;
}

export interface RunRolloverRequest {
  year: number;
  annualEntitlement?: number;
  sickEntitlement?: number;
  maxCarryOverDays?: number;
}

export interface SaveDepartmentRequest {
  name: string;
}

export interface SaveLeaveDraftRequest {
  leaveType?: string | null;
  startDate?: string | null;
  endDate?: string | null;
  halfDay?: string | null;
  reason?: string | null;
}

export interface ServiceStepDto {
  years: number;
  extraDays: number;
}

export interface SetLastWorkingDayRequest {
  lastWorkingDay: string | null;
  replacementManagerUsername?: string | null;
}

export interface SetUpTwoFactorRequest {
  currentPassword: string | null;
}

export interface SetUserStatusRequest {
  isActive: boolean;
  replacementManagerUsername?: string | null;
}

export interface TeamLeaveLimit {
  maxAwayPerDay: number | null;
}

export interface UpdateEmployeeBalanceRequest {
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  otherLeaveBalances?: Record<string, unknown> | null;
}

export interface UpdateEmployeeManagerRequest {
  managerUsername: string | null;
}

export interface UpdateLeavePolicyRequest {
  defaultAnnualDays: number;
  defaultSickDays: number;
  annualMinNoticeDays: number;
  sickAttachmentThresholdDays: number;
  prorateFirstYear?: boolean | null;
  carryOverExpiry?: string | null;
  attachmentRetentionMonths?: number | null;
  notificationRetentionMonths?: number | null;
  serviceSteps?: (ServiceStepDto)[] | null;
  scaleByWorkingDays?: boolean | null;
  secondApprovalDays?: number | null;
  compensatoryDaysValidFor?: number | null;
  activityLogRetentionMonths?: number | null;
}

export interface UpdateLeaveRequestRequest {
  leaveType: string;
  startDate: string;
  endDate: string;
  reason: string;
  version: number;
  halfDay?: string | null;
}

export interface UpdateLeaveTypeRequest {
  thaiName: string;
  defaultDays: number | null;
  minNoticeDays: number;
  attachmentThresholdDays: number;
  countsForTeamLimit: boolean;
  isActive: boolean;
}

export interface UpdateNotificationPreferenceRequest {
  emailEnabled: boolean;
  emailAddress: string | null;
  language?: string | null;
  currentPassword?: string | null;
  summaryEmail?: string | null;
}

export interface UpdateUserProfileRequest {
  firstName: string;
  lastName: string;
  department: string;
  employedSince?: string | null;
}

export interface UpdateWorkingDaysRequest {
  workingDays: (string)[];
}
