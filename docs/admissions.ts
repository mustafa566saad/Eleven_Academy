// Eleven Academy v1. Decimal amounts use EGP, dates are ISO strings.
export type Guid = string
export type DateTimeOffset = string
export type DateOnly = string
export interface PagedResult<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}
export interface ProblemDetails {
  status: number
  title: string
  type?: string
  detail?: string
  errors?: Record<string, string[]>
}

export enum PricingPlanType { Full = 1, Monthly = 2 }
export enum DiscountType { Percentage = 1, FixedAmount = 2 }
export enum StackingPolicy { Exclusive = 1, Stackable = 2 }
export enum DiscountRejectionReason { Inactive = 1, CouponRequired = 2, CodeMismatch = 3, NotStarted = 4, Expired = 5, GlobalLimitReached = 6, UserLimitReached = 7, NotStackable = 8 }
export enum EnrollmentRequestStatus { Pending, Approved, Rejected, Waitlisted, Cancelled, Expired, Enrolled }
export enum RequestKind { Course, Package, Trial }
export enum RedemptionStatus { Redeemed, Reserved, Released, Reversed }
export enum DiscountScope { All = 1, Course = 2, Plan = 3, Package = 4, Cohort = 5 }
export enum EnrollmentStatus { Active, Suspended, Completed, Cancelled }
export enum InstallmentStatus { Pending, Paid, Overdue, Waived }
export enum PaymentStatus { Completed, Refunded }
export enum PaymentMethod { Cash, Gateway }
export enum CohortStatus { Draft = 0, Open = 1, InProgress = 2, Completed = 3, Cancelled = 4 }
export enum AnnouncementAudienceType { All = 0, Cohort = 1, Role = 2 }
export enum NotificationType { AnnouncementPublished = 0, EvaluationPublished = 1, AssignmentCreated = 2, SubmissionGraded = 3, InstallmentDueSoon = 4, InstallmentOverdue = 5, Admission = 6 }

export interface Selection {
  cohortId: Guid
  planId?: Guid | null
  packageId?: Guid | null
  couponCodes?: string[] | null
  additionalCohortIds?: Guid[] | null
}

export interface Submission {
  cohortId: Guid
  clientRequestId: string
  planId?: Guid | null
  packageId?: Guid | null
  couponCodes?: string[] | null
  additionalCohortIds?: Guid[] | null
  quoteReference?: string | null
  studentNotes?: string | null
  joinWaitlistIfFull?: boolean
}

export interface Decision {
  clientRequestId: string
  reason?: string | null
  adminNotes?: string | null
  version?: string | null
}

export interface Cancellation {
  clientRequestId: string
  reason?: string | null
}

export interface AdmissionPayment {
  amount: number
  clientRequestId: string
  notes?: string | null
}

export interface CashReturn {
  clientRequestId: string
}

export interface TrialSetting {
  isTrial: boolean
}

export interface Quote {
  selection: Selection
  kind: RequestKind
  originalAmount: number
  subtotal: number
  discountTotal: number
  total: number
  currency: string
  planType: PricingPlanType | null
  applied: AppliedDiscount[]
  installments: number[]
  schedule: ScheduleItem[]
  activationAmount: number
  quoteReference: string
  recheckAtApproval: boolean
}

export interface PublicEvent {
  previous: EnrollmentRequestStatus | null
  status: EnrollmentRequestStatus
  at: DateTimeOffset
  reason: string | null
}

export interface PrivateEvent {
  event: PublicEvent
  actor: Guid | null
  adminNotes: string | null
}

export interface SeatDto {
  cohortId: Guid
  courseId: Guid
  code: string
  title: string
  instructors: string[]
  enrollmentId: Guid | null
}

export interface RequestSummary {
  id: Guid
  requestNumber: string
  status: EnrollmentRequestStatus
  courseId: Guid
  cohortId: Guid
  kind: RequestKind
  createdAt: DateTimeOffset
  deadline: DateTimeOffset | null
  needsConfirmation: boolean
  total: number
}

export interface RequestDetail {
  request: RequestSummary
  quote: Quote
  seats: SeatDto[]
  studentNotes: string | null
  reason: string | null
  updatedAt: DateTimeOffset
  reviewedAt: DateTimeOffset | null
  approvedAt: DateTimeOffset | null
  cancelledAt: DateTimeOffset | null
  received: number
  amountDue: number
  returnDue: number
  canCancel: boolean
  canReconfirm: boolean
  history: PublicEvent[]
  version: string
}

export interface ReceiptDto {
  id: Guid
  amount: number
  at: DateTimeOffset
  receivedBy: Guid
  notes: string | null
  paymentId: Guid | null
  returnDue: boolean
  returnedAt: DateTimeOffset | null
  returnedBy: Guid | null
}

export interface CouponUse {
  discountId: Guid
  code: string | null
  status: RedemptionStatus
  savings: number | null
  reservedUntil: DateTimeOffset | null
}

export interface AdminDetail {
  detail: RequestDetail
  studentId: Guid
  studentName: string
  email: string | null
  adminNotes: string | null
  reviewerId: Guid | null
  waitlistPosition: number | null
  history: PrivateEvent[]
  uses: CouponUse[]
  receipts: ReceiptDto[]
}

export interface AdminRow {
  request: RequestSummary
  studentId: Guid
  studentName: string
  email: string | null
  waitlistPosition: number | null
}

export interface AdmissionsFilter {
  status?: EnrollmentRequestStatus | null
  studentName?: string | null
  email?: string | null
  requestNumber?: string | null
  courseId?: Guid | null
  cohortId?: Guid | null
  promoCode?: string | null
  from?: DateTimeOffset | null
  to?: DateTimeOffset | null
  sort?: string
  page?: number
  pageSize?: number
}

export interface AdmissionsStats {
  total: number
  pending: number
  approved: number
  rejected: number
  waitlisted: number
  cancelled: number
  expired: number
  enrolled: number
  conversionRate: number
}

export interface Meeting {
  id: Guid
  title: string
  startsAt: DateTimeOffset
  endsAt: DateTimeOffset
  room: string | null
}

export interface AvailableCohort {
  id: Guid
  courseId: Guid
  code: string
  startDate: DateOnly
  endDate: DateOnly
  location: string | null
  instructors: string[]
  schedule: Meeting[]
  capacity: number | null
  availableSeats: number | null
  isFull: boolean
  canWaitlist: boolean
  isTrial: boolean
}

export interface PublicPlan {
  id: Guid
  courseId: Guid
  name: string
  type: PricingPlanType
  price: number
  discountedPrice: number | null
  installmentsCount: number
  installments: number[]
  currency: string
}

export interface PublicPackage {
  id: Guid
  name: string
  description: string
  price: number
  currency: string
  courseIds: Guid[]
}

export interface AdminDiscountDto {
  id: Guid
  code: string | null
  name: string
  type: DiscountType
  value: number
  scope: DiscountScope
  scopeEntityId: Guid | null
  globalLimit: number | null
  usageCount: number
  perUserLimit: number | null
  startsAt: DateTimeOffset | null
  endsAt: DateTimeOffset | null
  isActive: boolean
  stacking: StackingPolicy
  createdAt: DateTimeOffset
  updatedAt: DateTimeOffset | null
  perStudentLimit: number | null
  maxDiscountAmount: number | null
  eligibleStudentIds: Guid[] | null
  courseIds: Guid[] | null
  cohortIds: Guid[] | null
  packageIds: Guid[] | null
  planIds: Guid[] | null
  version: string | null
  isAvailable: boolean
  reserved: number
}

export interface CreateDiscountRequest {
  code?: string | null
  name: string
  type: DiscountType
  value: number
  scope?: DiscountScope
  scopeEntityId?: Guid | null
  globalLimit?: number | null
  perUserLimit?: number | null
  startsAt?: DateTimeOffset | null
  endsAt?: DateTimeOffset | null
  isActive?: boolean
  stacking?: StackingPolicy
  perStudentLimit?: number | null
  maxDiscountAmount?: number | null
  eligibleStudentIds?: Guid[] | null
  courseIds?: Guid[] | null
  cohortIds?: Guid[] | null
  packageIds?: Guid[] | null
  planIds?: Guid[] | null
  version?: string | null
}

export interface UpdateDiscountRequest {
  code?: string | null
  name: string
  type: DiscountType
  value: number
  scope?: DiscountScope
  scopeEntityId?: Guid | null
  globalLimit?: number | null
  perUserLimit?: number | null
  startsAt?: DateTimeOffset | null
  endsAt?: DateTimeOffset | null
  isActive?: boolean
  stacking?: StackingPolicy
  perStudentLimit?: number | null
  maxDiscountAmount?: number | null
  eligibleStudentIds?: Guid[] | null
  courseIds?: Guid[] | null
  cohortIds?: Guid[] | null
  packageIds?: Guid[] | null
  planIds?: Guid[] | null
  version?: string | null
}

export interface DiscountPatch {
  version: string
  code?: string | null
  name?: string | null
  type?: DiscountType | null
  value?: number | null
  scope?: DiscountScope | null
  globalLimit?: number | null
  perStudentLimit?: number | null
  maxDiscountAmount?: number | null
  startsAt?: DateTimeOffset | null
  endsAt?: DateTimeOffset | null
  isActive?: boolean | null
  stacking?: StackingPolicy | null
  eligibleStudentIds?: Guid[] | null
  courseIds?: Guid[] | null
  cohortIds?: Guid[] | null
  packageIds?: Guid[] | null
  planIds?: Guid[] | null
  clearAudience?: boolean
  clearLimits?: boolean
  clearDates?: boolean
  clearCap?: boolean
}

export interface DiscountStatus {
  isActive: boolean
  version: string
}

export interface PromotionStatistics {
  redeemed: number
  reserved: number
  remaining: number | null
  uniqueStudents: number
  periodRedemptions: number
  discountGranted: number
  netSales: number
  refunds: number
  currency: string
}

export interface RedemptionDto {
  id: Guid
  studentId: Guid
  requestId: Guid | null
  enrollmentId: Guid | null
  status: RedemptionStatus
  code: string | null
  savings: number | null
  appliedAt: DateTimeOffset
  redeemedAt: DateTimeOffset | null
  reservedUntil: DateTimeOffset | null
  releasedAt: DateTimeOffset | null
}

export interface DiscountUsageOverride {
  globalUsed?: number
  userUsed?: number
}

export interface CalculatePriceRequest {
  planId: Guid
  couponCodes?: string[] | null
  userId?: Guid | null
  asOf?: DateTimeOffset | null
  usageOverrides?: Record<string, DiscountUsageOverride> | null
  studentId?: Guid | null
  cohortId?: Guid | null
  packageId?: Guid | null
  additionalCohortIds?: Guid[] | null
}

export interface AppliedDiscount {
  id: Guid
  code: string | null
  type: DiscountType
  value: number
  amountOff: number
  allocations: Record<string, number> | null
}

export interface RejectedDiscount {
  id: Guid
  reason: DiscountRejectionReason
}

export interface PriceBreakdown {
  subtotal: number
  applied: AppliedDiscount[]
  rejected: RejectedDiscount[]
  discountTotal: number
  total: number
  planType: PricingPlanType
  installments: number[]
  currency: string
  originalAmount: number
  activationAmount: number
  schedule: ScheduleItem[]
  quoteReference: string
  recheckAtApproval: boolean
}

export interface SnapshotPriceData {
  schemaVersion: number
  planType: PricingPlanType
  subtotal: number
  appliedDiscounts: AppliedDiscount[]
  total: number
  installments: number[]
  currency: string
  calculatedAt: DateTimeOffset
}

export interface ScheduleItem {
  sequence: number
  dueDate: DateOnly
  amount: number
}

export interface CohortDto {
  id: Guid
  courseId: Guid
  code: string
  startDate: DateOnly
  endDate: DateOnly
  capacity: number | null
  enrolledCount: number
  availableSeats: number | null
  status: CohortStatus
  location: string | null
  notes: string | null
  createdAt: DateTimeOffset
  updatedAt: DateTimeOffset | null
  isTrial: boolean
  reservedSeats: number
}

export interface CreateEnrollmentRequest {
  studentId: Guid
  cohortId: Guid
  planId: Guid
  couponCodes?: string[] | null
  firstDueDate?: DateOnly | null
  notes?: string | null
}

export interface EnrollmentDetailDto {
  id: Guid
  studentId: Guid
  cohortId: Guid
  planId: Guid | null
  status: EnrollmentStatus
  snapshotPriceData: SnapshotPriceData
  enrolledAt: DateTimeOffset
  cancelledAt: DateTimeOffset | null
  notes: string | null
  totalAmount: number
  paidAmount: number
  outstanding: number
  installments: InstallmentDetailDto[]
  priceSnapshot: SnapshotPriceData
}

export interface InstallmentDetailDto {
  id: Guid
  sequence: number
  dueDate: DateOnly
  amount: number
  paidAmount: number
  status: InstallmentStatus
}

export interface AdminEnrollmentSummaryDto {
  id: Guid
  studentId: Guid
  studentName: string | null
  studentEmail: string | null
  cohortId: Guid
  cohortCode: string | null
  planId: Guid | null
  planName: string | null
  status: EnrollmentStatus
  totalAmount: number
  paidAmount: number
  outstanding: number
  enrolledAt: DateTimeOffset
}

export interface EnrollmentInstallmentsDto {
  enrollmentId: Guid
  balance: EnrollmentBalance
  items: InstallmentItemDto[]
}

export interface InstallmentItemDto {
  id: Guid
  sequence: number
  dueDate: DateOnly
  amount: number
  paidAmount: number
  remaining: number
  status: InstallmentStatus
  effectiveStatus: InstallmentStatus
}

export interface RecordPaymentRequest {
  amount: number
  targetInstallmentId?: Guid | null
  receivedAt?: DateTimeOffset | null
  notes?: string | null
  clientRequestId?: string | null
}

export interface PaymentAllocationDto {
  id: Guid
  installmentId: Guid
  amount: number
}

export interface PaymentDto {
  id: Guid
  enrollmentId: Guid
  amount: number
  method: PaymentMethod
  status: PaymentStatus
  receivedAt: DateTimeOffset
  receivedBy: string | null
  notes: string | null
  clientRequestId: string | null
  createdAt: DateTimeOffset
  allocations: PaymentAllocationDto[]
}

export interface RecordCashPaymentResult {
  payment: PaymentDto
  balance: EnrollmentBalance
}

export interface RefundPaymentRequest {
  reason: string
}

export interface RefundPaymentAllocationDto {
  id: Guid
  installmentId: Guid
  amount: number
}

export interface RefundedPaymentDto {
  id: Guid
  enrollmentId: Guid
  amount: number
  method: PaymentMethod
  status: PaymentStatus
  receivedAt: DateTimeOffset
  receivedBy: string | null
  notes: string | null
  clientRequestId: string | null
  refundedAt: DateTimeOffset | null
  refundedBy: string | null
  refundReason: string | null
  createdAt: DateTimeOffset
  allocations: RefundPaymentAllocationDto[]
}

export interface RefundPaymentResult {
  payment: RefundedPaymentDto
  balance: EnrollmentBalance
}

export interface StudentEnrollmentDto {
  id: Guid
  cohortId: Guid
  cohortCode: string | null
  courseId: Guid
  planId: Guid | null
  planName: string | null
  status: EnrollmentStatus
  totalAmount: number
  paidAmount: number
  outstanding: number
  enrolledAt: DateTimeOffset
}

export interface StudentInstallmentDto {
  id: Guid
  sequence: number
  dueDate: DateOnly
  amount: number
  paidAmount: number
  remaining: number
  status: InstallmentStatus
  effectiveStatus: InstallmentStatus
}

export interface StudentEnrollmentInstallmentsDto {
  enrollmentId: Guid
  balance: EnrollmentBalance
  installments: StudentInstallmentDto[]
}

export interface StudentPaymentAllocationDto {
  installmentId: Guid
  amount: number
}

export interface StudentPaymentDto {
  id: Guid
  enrollmentId: Guid
  amount: number
  method: PaymentMethod
  status: PaymentStatus
  receivedAt: DateTimeOffset
  refundedAt: DateTimeOffset | null
  allocations: StudentPaymentAllocationDto[]
}

export interface EnrollmentBalance {
  totalAmount: number
  paidAmount: number
  outstanding: number
  overdueAmount: number
  overdueCount: number
}

export interface StudentNotificationsQuery {
  isRead?: boolean | null
  page?: number
  pageSize?: number
}

export interface NotificationItemDto {
  id: Guid
  title: string
  message: string
  type: NotificationType
  relatedEntityId: Guid | null
  isRead: boolean
  readAt: DateTimeOffset | null
  createdAt: DateTimeOffset
}

export interface StudentNotificationsResponse {
  items: NotificationItemDto[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
  unreadCount: number
}


export interface ChangeEnrollmentStatusRequest {
  action: "Suspend" | "Reactivate" | "Complete" | "Cancel" | 0 | 1 | 2 | 3
  reason?: string | null
}

export interface DiscountFilters {
  isActive?: boolean
  available?: boolean
  search?: string
  code?: string
  type?: DiscountType
  scope?: DiscountScope
  from?: DateTimeOffset
  to?: DateTimeOffset
  page?: number
  pageSize?: number
}
