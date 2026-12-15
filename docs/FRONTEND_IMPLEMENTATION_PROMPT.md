# Eleven Academy — Frontend Implementation Prompt

Act as a **senior frontend engineer and product-focused UI/UX engineer** working on the existing Eleven Academy frontend application.

Implement the complete frontend integration for **enrollment requests, admissions management, free trial bookings, advanced promo codes, pricing previews, payment activation, waitlists, notifications and reporting**.

The backend implementation is complete. Your responsibility is to deliver a production-ready frontend experience integrated with the actual backend.

## 1. Mandatory reference files

Read the following files completely before implementing any changes.

| File | Purpose |
|---|---|
| `docs/openapi-updated.json` | Actual backend API specification, request schemas, responses and endpoints |
| `docs/ENROLLMENT_REQUESTS_FRONTEND_GUIDE.md` | Business workflows, integration instructions, examples, permissions and error handling |
| `docs/admissions.ts` | TypeScript interfaces, DTOs and enum mappings |

The files are available in the backend repository:

```text
D:\projects\Eleven_Academy\docs\openapi-updated.json

D:\projects\Eleven_Academy\docs\ENROLLMENT_REQUESTS_FRONTEND_GUIDE.md

D:\projects\Eleven_Academy\docs\admissions.ts
```

You may read these files from the backend repository or use the attached copies.

### Source-of-truth priority

1. Actual deployed backend behavior and verified API responses.
2. Updated OpenAPI specification.
3. Backend frontend integration guide.
4. Provided TypeScript interfaces.
5. Existing frontend assumptions.

If discrepancies exist, investigate them and document the resolution.

**Do not modify the backend repository.**

Do not invent endpoints, request properties, response fields, permissions, enum values or business rules.

Do not use mocked responses, hardcoded business data, simulated payments or temporary frontend-only implementations in production code.

---

# 2. Inspect the existing frontend first

Before changing code, inspect the repository thoroughly.

Read applicable `AGENTS.md`, `README.md`, architecture documentation and development instructions.

Identify and understand:

- Framework and version.
- Project architecture and feature structure.
- Routing and lazy loading.
- Existing API client and HTTP services.
- Authentication and authorization.
- JWT refresh and session handling.
- Role and permission guards.
- State management.
- Existing admin dashboard.
- Existing student portal.
- Public course catalog.
- Course details pages.
- Cohort management.
- Package management.
- Pricing plans.
- Existing discounts and coupons.
- Enrollment management.
- Payment recording and refunds.
- Notification system.
- Shared components.
- Design system and theme.
- Forms and validation patterns.
- Tables, pagination and filtering.
- Dialogs, drawers and confirmation components.
- Arabic and English localization.
- RTL and LTR support.
- Responsive layouts.
- Existing unit, integration and end-to-end tests.

Search for partially implemented functionality before creating new files.

Extend existing features in place wherever possible.

### Implementation principles

- Preserve the existing frontend architecture.
- Preserve working functionality and existing URLs.
- Reuse shared components and services.
- Follow existing naming conventions.
- Avoid introducing unnecessary dependencies.
- Maintain strict TypeScript typing.
- Avoid `any` and unsafe type assertions.
- Keep components focused and maintainable.
- Keep API and business-state handling separate from presentation.
- Avoid unrelated refactoring.
- Do not redesign unrelated application pages.
- Do not replace the existing authentication system.
- Do not create a second design system.

Provide a concise summary of your findings, then proceed directly with implementation.

Do not stop after producing a plan.

---

# 3. Product objectives

The completed frontend must support the following journeys.

## 3.1 Student journey

1. Browse published courses and packages.
2. Open course details.
3. View available cohorts.
4. Compare schedules, instructors, locations and availability.
5. Select a cohort.
6. Select a compatible pricing plan or package.
7. Preview the price.
8. Apply a promo code.
9. Review the updated server-calculated price.
10. Remove or replace the promo code.
11. Review installments and activation requirements.
12. Submit an enrollment request.
13. Track the request status.
14. Receive notifications.
15. Review the admission decision.
16. Review payment requirements and deadlines.
17. Reconfirm changed pricing when required.
18. Cancel an eligible request.
19. Access the enrolled course after activation.

## 3.2 Administrator journey

1. Create and manage pricing promotions.
2. Target promotions to courses, cohorts, plans, packages or students.
3. Review promo usage and statistics.
4. View incoming enrollment requests.
5. Review student information and selected programs.
6. Review accepted pricing and applied discounts.
7. Approve, reject, waitlist or cancel requests.
8. Manage available seats and waitlists.
9. Record confirmed cash payments.
10. Track outstanding payment requirements.
11. Handle expired reservations.
12. Reconcile partial cash payments when required.
13. Manage free trials.
14. Track admissions statistics and conversion.
15. Continue using direct admin enrollment.

---

# 4. API integration requirements

All backend routes are relative to:

```text
/api/v1
```

Use the existing frontend environment configuration and API base URL.

Do not hardcode localhost addresses.

Reuse the existing authentication interceptor, language interceptor, error handling and token-refresh mechanism.

## 4.1 Required public endpoints

| Method | Endpoint |
|---|---|
| GET | `/courses/{courseId}/available-cohorts` |
| GET | `/courses/{courseId}/pricing-plans` |
| GET | `/packages` |

## 4.2 Required student endpoints

| Method | Endpoint |
|---|---|
| POST | `/me/enrollment-requests/preview` |
| POST | `/me/enrollment-requests` |
| GET | `/me/enrollment-requests` |
| GET | `/me/enrollment-requests/{id}` |
| PATCH | `/me/enrollment-requests/{id}/cancel` |
| PATCH | `/me/enrollment-requests/{id}/reconfirm` |
| GET | `/me/enrollments` |
| GET | `/me/enrollments/{id}/installments` |
| GET | `/me/payments` |
| GET | `/me/notifications` |
| PATCH | `/me/notifications/{id}/read` |
| POST | `/me/notifications/read-all` |

## 4.3 Required admissions administration endpoints

| Method | Endpoint |
|---|---|
| GET | `/admin/enrollment-requests` |
| GET | `/admin/enrollment-requests/{id}` |
| GET | `/admin/enrollment-requests/statistics` |
| PATCH | `/admin/enrollment-requests/{id}/approve` |
| PATCH | `/admin/enrollment-requests/{id}/reject` |
| PATCH | `/admin/enrollment-requests/{id}/waitlist` |
| PATCH | `/admin/enrollment-requests/{id}/cancel` |
| POST | `/admin/enrollment-requests/{id}/payments` |
| POST | `/admin/enrollment-requests/{id}/cash-return` |
| PATCH | `/admin/cohorts/{cohortId}/trial` |

## 4.4 Required promotional pricing endpoints

| Method | Endpoint |
|---|---|
| GET | `/admin/pricing/discounts` |
| POST | `/admin/pricing/discounts` |
| GET | `/admin/pricing/discounts/{id}` |
| PUT | `/admin/pricing/discounts/{id}` |
| PATCH | `/admin/pricing/discounts/{id}` |
| PATCH | `/admin/pricing/discounts/{id}/status` |
| GET | `/admin/pricing/discounts/{id}/statistics` |
| GET | `/admin/pricing/discounts/{id}/redemptions` |
| DELETE | `/admin/pricing/discounts/{id}` |
| POST | `/admin/pricing/calculate` |

## 4.5 Existing endpoints that must continue working

- Pricing plan management.
- Package management.
- Course and cohort management.
- Student and user management.
- Direct administrative enrollment.
- Enrollment status changes.
- Enrollment installment schedules.
- Cash payment recording.
- Payment refunds.
- Student course access.
- Student notifications.

Verify their exact contracts against OpenAPI before modifying their frontend integrations.

---

# 5. TypeScript models and enum compatibility

Use the supplied `admissions.ts` as the starting point.

Integrate its interfaces into the existing project structure.

Avoid duplicate or conflicting definitions.

If the project generates clients from OpenAPI, follow its existing generation process and reconcile generated types with the provided interfaces.

## 5.1 Enrollment request status

```typescript
export enum EnrollmentRequestStatus {
  Pending = 0,
  Approved = 1,
  Rejected = 2,
  Waitlisted = 3,
  Cancelled = 4,
  Expired = 5,
  Enrolled = 6
}
```

## 5.2 Existing enrollment status

```typescript
export enum EnrollmentStatus {
  Active = 0,
  Suspended = 1,
  Completed = 2,
  Cancelled = 3
}
```

These are separate state machines.

Never use `EnrollmentStatus` to represent an enrollment request.

## 5.3 Pricing plan type

```typescript
export enum PricingPlanType {
  Full = 1,
  Monthly = 2
}
```

Display `Monthly` as installments or monthly installments in the UI.

## 5.4 Discount type

```typescript
export enum DiscountType {
  Percentage = 1,
  FixedAmount = 2
}
```

## 5.5 Discount scope

```typescript
export enum DiscountScope {
  All = 1,
  Course = 2,
  Plan = 3,
  Package = 4,
  Cohort = 5
}
```

**Important compatibility correction**

The previous frontend may assume that scope `3` means Cohort.

The implemented backend uses:

- `3` for Pricing Plan.
- `5` for Cohort.

Search the entire frontend and correct every conflicting mapping, including dropdowns, filters, forms, DTOs, display helpers and tests.

## 5.6 Stacking policy

```typescript
export enum StackingPolicy {
  Exclusive = 1,
  Stackable = 2
}
```

## 5.7 Request kind

```typescript
export enum RequestKind {
  Course = 0,
  Package = 1,
  Trial = 2
}
```

## 5.8 Redemption status

```typescript
export enum RedemptionStatus {
  Redeemed = 0,
  Reserved = 1,
  Released = 2,
  Reversed = 3
}
```

## 5.9 Notification type

Extend the existing notification enum with:

```typescript
Admission = 6
```

Preserve all existing notification values.

Handle numeric zero values correctly throughout the application. Avoid truthiness checks that accidentally treat valid enum values as missing.

---

# 6. Public course details and enrollment entry point

Update the existing public course details experience.

## 6.1 Available cohorts

Fetch:

```http
GET /api/v1/courses/{courseId}/available-cohorts
```

Display available cohorts using the existing visual language.

Each cohort should display relevant available information:

- Cohort code.
- Course title where appropriate.
- Start date.
- End date.
- Schedule.
- Session dates and times.
- Instructor names.
- Location.
- Available seats.
- Capacity.
- Full status.
- Waitlist eligibility.
- Free trial designation.

Use a clear visual hierarchy that makes choosing a cohort easy.

### Availability states

| Condition | UI behavior |
|---|---|
| Available seats greater than zero | Allow selection |
| Unlimited capacity | Show unlimited availability |
| Full with waitlist eligibility | Offer joining the waitlist |
| Full without waitlist eligibility | Disable enrollment |
| No eligible cohorts | Show an informative empty state |
| Trial cohort | Show the free trial booking action |

Never interpret `null` capacity or `null` available seats as zero.

Do not expose private session links, private admin notes or restricted materials on public pages.

## 6.2 Pricing plans

Fetch:

```http
GET /api/v1/courses/{courseId}/pricing-plans
```

Display compatible active plans with:

- Plan name.
- Original price.
- Discounted plan price when applicable.
- Full payment or installment option.
- Installment count.
- Installment amounts.
- Currency.

Allow students to compare available payment options.

Always request the authenticated server preview before presenting final purchase terms.

## 6.3 Enrollment actions

Provide context-sensitive actions such as:

- Enroll now.
- Request enrollment.
- Join waiting list.
- Book free trial.
- View existing request.
- Continue enrollment.

For anonymous visitors:

- Allow browsing public information.
- Prompt authentication before submitting or accessing private pricing previews.
- Preserve the selected public course, cohort, package and plan across the existing login flow where possible.
- Return the student to the appropriate enrollment step.

Avoid storing sensitive student information or private pricing snapshots in browser storage.

---

# 7. Student enrollment experience

Implement a professional enrollment experience consistent with the existing application.

Use an existing page, stepper, drawer or dialog pattern where suitable.

A recommended flow is:

1. Select cohort.
2. Select pricing plan or package.
3. Review pricing and apply promo codes.
4. Confirm and submit.
5. Show submission confirmation.

Adapt this structure to the existing application.

## 7.1 Student preview

Use:

```http
POST /api/v1/me/enrollment-requests/preview
```

Example request:

```json
{
  "cohortId": "33333333-3333-4333-8333-333333333333",
  "planId": "44444444-4444-4444-8444-444444444444",
  "packageId": null,
  "couponCodes": ["ELEVEN20"],
  "additionalCohortIds": []
}
```

Implement the preview using the actual `Selection` and `Quote` DTOs.

Refresh the preview whenever applicable selections change:

- Cohort.
- Pricing plan.
- Package.
- Additional package cohort.
- Applied promo codes.
- Removed promo codes.

The preview must always reflect the most recent selection.

### Handle asynchronous requests correctly

- Cancel obsolete HTTP requests where supported.
- Prevent old responses from overwriting newer selections.
- Avoid duplicate calls for unchanged selections.
- Show appropriate loading indicators.
- Prevent submission while the latest preview is loading.
- Invalidate the previous accepted quote when selections change.
- Prevent submission with a failed or stale preview.
- Preserve user-entered notes when pricing refreshes.

## 7.2 Pricing summary

Display the server-provided financial breakdown:

- Original amount.
- Eligible subtotal.
- Applied discounts.
- Individual discount savings.
- Total discount.
- Final amount.
- Currency.
- Plan type.
- Installment amounts.
- Installment due dates.
- Required activation amount.

Example presentation:

```text
Course price                         1,000 EGP
Promo code ELEVEN20                   -200 EGP
------------------------------------------------
Total                                  800 EGP

Payment method                 2 installments
First installment                     400 EGP
Second installment                    400 EGP

Required for activation               400 EGP
```

Use the actual amounts returned by the backend.

Do not independently calculate promotion savings, percentage caps, stacking results, installment rounding or activation thresholds.

Display an informative message explaining that promo availability and seats are checked again when the request is approved.

---

# 8. Student promo code interaction

Implement a polished promo code section within the enrollment experience.

## 8.1 Required functionality

- Text input for the promo code.
- Apply button.
- Loading state.
- Enter-key submission.
- Applied code display.
- Savings display.
- Remove action.
- Replace action.
- Support for multiple codes where permitted.
- Inline localized validation messages.
- Prevention of duplicate codes.
- Automatic repricing after removal.

Normalize input by trimming surrounding whitespace.

Treat code comparison as case-insensitive.

Use the server response as the final eligibility decision.

### Successful application

When a code is accepted:

- Update the pricing summary.
- Display the applied code.
- Show the amount saved.
- Update installments.
- Update the activation requirement.
- Update the quote reference.
- Provide clear success feedback.

### Failed application

When a code fails:

- Display the localized error near the coupon field.
- Preserve the student's current selection.
- Preserve previously valid codes where appropriate.
- Ensure the displayed quote corresponds to the actual accepted code list.
- Allow correction or removal.
- Avoid representing an invalid code as applied.

Never expose eligible student lists or other private promotion information to students.

## 8.2 Required coupon error handling

Support the implemented machine-readable codes, including:

```text
Coupon.Invalid
Coupon.Duplicate
Coupon.Inactive
Coupon.NotStarted
Coupon.Expired
Coupon.ScopeMismatch
Coupon.Ineligible
Coupon.GlobalLimitReached
Coupon.UserLimitReached
Coupon.NotStackable
Coupon.StudentRequired
```

Use the exact backend contract and integration guide.

Provide suitable Arabic and English translations.

Do not reveal why a private code belongs to another student.

## 8.3 Numerical acceptance examples

Verify these scenarios against the API.

### Example A

```text
Original price:       1,000 EGP
Discount:             20%
Maximum discount:       300 EGP
Savings:                200 EGP
Final amount:           800 EGP
```

### Example B

```text
Original price:       2,000 EGP
Discount:             20%
Maximum discount:       300 EGP
Savings:                300 EGP
Final amount:         1,700 EGP
```

The frontend must display the returned values accurately.

---

# 9. Enrollment request submission

Use:

```http
POST /api/v1/me/enrollment-requests
```

Example:

```json
{
  "cohortId": "33333333-3333-4333-8333-333333333333",
  "planId": "44444444-4444-4444-8444-444444444444",
  "packageId": null,
  "couponCodes": ["ELEVEN20"],
  "additionalCohortIds": [],
  "quoteReference": "REFERENCE_RETURNED_BY_PREVIEW",
  "studentNotes": "I prefer the morning group.",
  "joinWaitlistIfFull": true,
  "clientRequestId": "UNIQUE_LOGICAL_OPERATION_ID"
}
```

### Requirements

- Use the latest accepted preview reference.
- Never send a client-calculated price.
- Never send a student ID on behalf of the authenticated student.
- Allow optional student notes.
- Validate maximum lengths using the backend contract.
- Provide an explicit waitlist opt-in.
- Show a final review before submission.
- Prevent double submission.
- Handle network interruptions safely.
- Handle duplicate enrollment requests.
- Handle already-enrolled students.
- Handle pricing changes.
- Handle seats becoming unavailable during submission.

### Idempotency

Generate a unique `clientRequestId` for every new logical operation.

Use `crypto.randomUUID()` or an equivalent existing project utility when available.

Reuse the same ID when retrying the identical operation after:

- Network timeout.
- Request interruption.
- Ambiguous server response.
- Safe retry.

Generate a new ID when the actual operation or payload changes.

Do not automatically retry financial operations with a newly generated ID.

### Submission success

Display:

- Request number.
- Selected course or package.
- Selected cohort.
- Current request status.
- Submitted date.
- A meaningful explanation of the next step.
- A link to the request detail.
- A link to the student's enrollment requests.

Submission alone must never be presented as confirmed enrollment.

---

# 10. Student enrollment requests section

Add a dedicated student portal section for enrollment requests.

Suggested navigation:

```text
Student Dashboard
├── My Courses
├── Enrollment Requests
├── Payments
└── Notifications
```

Adapt the placement and terminology to the existing navigation.

Suggested frontend routes:

```text
/me/enrollment-requests
/me/enrollment-requests/:id
```

Follow existing frontend routing conventions if they differ.

## 10.1 Request list

Use:

```http
GET /api/v1/me/enrollment-requests
```

Support:

- Server-side pagination.
- Status filtering.
- Request number.
- Course or package identification.
- Request type.
- Submission date.
- Current status.
- Total amount.
- Payment deadline when applicable.
- Pricing reconfirmation indicator.
- View details action.
- Eligible cancellation action.

Use a responsive table or mobile-friendly list consistent with the existing student portal.

Implement loading, empty, error and retry states.

## 10.2 Request detail

Use:

```http
GET /api/v1/me/enrollment-requests/{id}
```

Display:

### Program information

- Request number.
- Course or package.
- Selected cohort or cohorts.
- Instructor names.
- Enrollment type.
- Student notes.

### Financial information

- Accepted pricing snapshot.
- Original amount.
- Applied discounts.
- Promo codes.
- Total amount.
- Installment schedule.
- Activation amount.
- Received payments.
- Amount due.
- Cash return due when applicable.

### Status information

- Current status.
- Submission date.
- Review date.
- Approval date.
- Cancellation date.
- Payment deadline.
- Student-visible decision reason.
- Public status history.
- Required next action.

### Available actions

Use the backend-provided action flags.

Support:

- Cancel request.
- Review changed pricing.
- Reconfirm enrollment.
- View activated enrollment.
- View installment schedule.
- Open enrolled course.

Never display private administrator notes or private history.

---

# 11. Enrollment request states and visual treatment

Implement consistent status badges, icons, explanatory messages and available actions.

| Status | Suggested appearance | Student experience |
|---|---|---|
| Pending | Neutral or blue | Awaiting review |
| Approved | Amber | Awaiting required payment |
| Rejected | Red | Show rejection reason |
| Waitlisted | Purple or amber | Waiting for availability |
| Cancelled | Gray | Request cancelled |
| Expired | Gray or red | Reservation expired |
| Enrolled | Green | Enrollment activated |

Use the existing design-system color tokens.

Do not rely exclusively on color to communicate status.

## 11.1 Allowed transitions

```text
Pending
  ├── Approved
  ├── Rejected
  ├── Waitlisted
  └── Cancelled

Waitlisted
  ├── Approved
  ├── Rejected
  └── Cancelled

Approved
  ├── Enrolled
  ├── Cancelled
  └── Expired
```

Terminal states:

- Rejected.
- Cancelled.
- Expired.
- Enrolled.

Do not expose unsupported transitions.

Always respect the backend response and available action flags.

## 11.2 Payment deadline

For approved requests:

- Display the exact payment deadline.
- Show a clear countdown where appropriate.
- Use UTC timestamps from the server.
- Display local time in Africa/Cairo.
- Show approaching-deadline warnings.
- Refresh the request when the deadline passes.
- Prevent payment-related actions when the backend reports expiration.

The default payment reservation duration is 48 hours.

Do not calculate an assumed deadline from the approval date when the backend already supplies the deadline.

Do not implement frontend-driven expiration mutations.

---

# 12. Changed pricing and student reconfirmation

The backend can detect changes between submission and approval.

Support:

```text
Admission.QuoteChanged
```

And the response property:

```typescript
needsConfirmation
```

When pricing requires reconfirmation:

1. Show a prominent action-required indicator.
2. Preserve the previous accepted quote for comparison.
3. Request a new preview.
4. Display the previous and current pricing.
5. Highlight changes to discounts, totals and installments.
6. Allow the student to remove or replace invalid promotions.
7. Require explicit acceptance of the updated quote.
8. Submit reconfirmation through the correct endpoint.
9. Refresh the request detail and request list.

Use:

```http
PATCH /api/v1/me/enrollment-requests/{id}/reconfirm
```

Send the exact `Submission` contract with the updated `quoteReference` and a fresh `clientRequestId`.

Retain the originally selected cohort IDs as required by the backend.

Never silently accept a higher price.

---

# 13. Student request cancellation

Use:

```http
PATCH /api/v1/me/enrollment-requests/{id}/cancel
```

Display the cancellation action only when:

```typescript
canCancel === true
```

Provide a confirmation dialog explaining applicable consequences:

- The request will be cancelled.
- A reserved seat may be released.
- Reserved promotion usage may be released.
- Previously received cash may require administrative reconciliation.

Support the optional cancellation reason according to the backend schema.

Refresh affected data after cancellation.

For cancelled, expired or rejected requests, allow a fresh request when the backend permits it.

---

# 14. Free trial and bootcamp booking

Implement a dedicated short booking flow for eligible trial cohorts.

The backend identifies eligible cohorts using:

```typescript
isTrial
```

## 14.1 Public experience

Display:

- Free trial badge.
- Trial date.
- Session schedule.
- Instructor.
- Location.
- Availability.
- Book free trial action.

## 14.2 Booking experience

A trial booking should avoid unnecessary steps.

Example:

```json
{
  "cohortId": "33333333-3333-4333-8333-333333333333",
  "clientRequestId": "UNIQUE_OPERATION_ID"
}
```

Support additional fields only when accepted by the actual contract.

Do not require:

- Paid pricing plans.
- Promo codes.
- Payment methods.
- Installment selections.
- Billing information.

Support:

- Capacity handling.
- Waitlist opt-in.
- Duplicate prevention.
- Request tracking.
- Approval.
- Rejection.
- Cancellation.
- Notifications.

An approved trial activates without payment.

Never imply trial access includes the full paid course.

## 14.3 Admin trial management

Integrate the trial designation into the existing cohort administration experience.

Use:

```http
PATCH /api/v1/admin/cohorts/{cohortId}/trial
```

Example:

```json
{
  "isTrial": true
}
```

Show:

- Current trial designation.
- Clear enable and disable actions.
- Confirmation where appropriate.
- Backend conflict messages when existing requests or enrollments prevent changing the designation.

Require the correct permission.

---

# 15. Package enrollment

Support actual multi-course package enrollment.

Fetch published packages through:

```http
GET /api/v1/packages
```

For each package, display:

- Localized package name.
- Description.
- Included courses.
- Package price.
- Currency.
- Included program details.
- Eligible cohorts for each included course.

Allow the student to select exactly one eligible cohort for each required course.

Use the primary cohort and compatible pricing plan together with additional cohort IDs.

Example selection:

```json
{
  "cohortId": "PRIMARY_COHORT_ID",
  "planId": "PRIMARY_PRICING_PLAN_ID",
  "packageId": "PACKAGE_ID",
  "additionalCohortIds": [
    "SECOND_COHORT_ID",
    "THIRD_COHORT_ID"
  ],
  "couponCodes": ["ELEVEN20"]
}
```

### Requirements

- Validate that every required course has a selected cohort.
- Prevent duplicate cohort selections.
- Prevent incompatible selections.
- Display availability for every selected cohort.
- Request a server preview for the complete package.
- Display package-level savings.
- Display individual allocations when supplied.
- Submit the package as one purchase.
- Display linked enrollments after activation.
- Identify the primary billing enrollment.
- Avoid duplicating totals across linked enrollments.

The backend applies a promotion's monetary cap once per purchase.

Never apply the cap independently to every course in the frontend.

---

# 16. Admin admissions management

Add an admissions section to the existing admin navigation.

Suggested structure:

```text
Administration
├── Admissions
│   ├── Overview
│   ├── Enrollment Requests
│   └── Waiting List
├── Enrollments
├── Pricing
│   ├── Pricing Plans
│   ├── Packages
│   └── Discounts & Promo Codes
└── Payments
```

Adapt this to the existing navigation and permission model.

## 16.1 Admissions overview

Use:

```http
GET /api/v1/admin/enrollment-requests/statistics
```

Display meaningful metrics:

- Total requests.
- Pending requests.
- Approved requests awaiting payment.
- Waitlisted requests.
- Rejected requests.
- Cancelled requests.
- Expired requests.
- Activated enrollments.
- Conversion rate.

Support the available date filters.

Use the backend-provided conversion rate.

Provide drill-down actions from statistics to filtered request lists where appropriate.

Use existing dashboard components rather than creating a separate dashboard framework.

## 16.2 Enrollment request management table

Use:

```http
GET /api/v1/admin/enrollment-requests
```

Implement server-side:

- Pagination.
- Sorting.
- Student name search.
- Email search.
- Request number search.
- Status filtering.
- Course filtering.
- Cohort filtering.
- Promo code filtering.
- Date range filtering.
- Clear filters.
- Refresh.

Use the exact supported query parameter names.

Supported sorting values include:

```text
newest
oldest
name
fifo
```

Verify them against the integration guide.

### Suggested columns

- Request number.
- Student.
- Course or package.
- Cohort.
- Request type.
- Status.
- Total amount.
- Submission date.
- Payment deadline.
- Waitlist position when applicable.
- Required pricing reconfirmation.
- Actions.

Keep the table readable on common desktop and laptop widths.

Use an accessible responsive alternative on smaller screens.

Avoid issuing an individual detail request for every table row.

Persist filters and pagination in route query parameters when consistent with the existing application.

---

# 17. Admin request details and review

Use:

```http
GET /api/v1/admin/enrollment-requests/{id}
```

Build a complete admissions review page or drawer.

Include the following sections.

## 17.1 Student information

- Student name.
- Email.
- Student ID.
- Link to the existing student profile where authorized.

## 17.2 Program selection

- Course.
- Package.
- Cohort or cohorts.
- Instructor.
- Selected plan.
- Request type.
- Student notes.

## 17.3 Pricing snapshot

- Original amount.
- Eligible subtotal.
- Applied discounts.
- Coupon codes.
- Savings.
- Final amount.
- Installments.
- Activation amount.
- Pricing reconfirmation requirement.

## 17.4 Reservations and payments

- Seat reservation status.
- Approval timestamp.
- Payment deadline.
- Coupon usage reservations.
- Amount received.
- Amount due.
- Payment receipts.
- Linked payment IDs.
- Cash return requirement.
- Linked enrollment IDs.

## 17.5 History

Display an ordered timeline containing available information:

- Submission.
- Waitlisting.
- Approval.
- Rejection.
- Cancellation.
- Expiration.
- Enrollment activation.
- Reviewer.
- Actor.
- Timestamp.
- Reason.
- Private notes.
- Reconfirmation events.

Clearly distinguish private administrator information from student-visible information.

---

# 18. Admin decision actions

Implement all supported administrative actions using the documented DTOs.

## 18.1 Approve

```http
PATCH /api/v1/admin/enrollment-requests/{id}/approve
```

Example:

```json
{
  "clientRequestId": "UNIQUE_OPERATION_ID",
  "adminNotes": "Documents reviewed.",
  "version": "CURRENT_REQUEST_VERSION"
}
```

Before approval, show a confirmation summary containing:

- Student.
- Selected course.
- Selected cohort.
- Pricing.
- Applied discounts.
- Activation amount.
- Reservation consequences.

After approval:

- Refresh request details.
- Refresh the request list.
- Refresh statistics.
- Refresh affected cohort availability.
- Refresh promotion statistics where relevant.

Handle all possible outcomes:

- Approved and awaiting payment.
- Immediately enrolled due to zero balance.
- Immediately enrolled free trial.
- Price change conflict.
- Seat availability conflict.
- Waitlist priority conflict.
- Stale version.
- Invalid transition.

Do not assume every successful approval requires payment.

## 18.2 Reject

```http
PATCH /api/v1/admin/enrollment-requests/{id}/reject
```

Require a student-visible rejection reason.

Provide separate fields for:

- Student-visible reason.
- Private administrator notes.

Clearly label who can see each field.

Prevent submission with an empty or whitespace-only reason.

## 18.3 Waitlist

```http
PATCH /api/v1/admin/enrollment-requests/{id}/waitlist
```

Provide an appropriate confirmation flow.

Display the resulting waitlist position returned by the backend.

## 18.4 Cancel

```http
PATCH /api/v1/admin/enrollment-requests/{id}/cancel
```

Explain relevant consequences before confirmation:

- Release of held seats.
- Release of reserved promotional usage.
- Potential cash-return requirements.

Refresh all affected information.

## 18.5 Concurrency

Use the backend-provided request version when submitting decisions from a review screen.

When another administrator has already changed the request:

- Display a clear stale-data message.
- Refresh the current record.
- Require the user to review the updated state.
- Avoid silently retrying the previous decision.

---

# 19. Waiting list management

Implement a dedicated waiting-list view or an equivalent filtered admissions view.

Use the supported filters:

```text
status=3
sort=fifo
```

Display:

- Waitlist position.
- Request number.
- Student.
- Selected cohort.
- Current availability.
- Request status.
- Relevant dates.
- Available administrative actions.

Respect server-enforced FIFO ordering.

Do not implement manual reordering unless the backend explicitly supports it.

When capacity becomes available:

- Update the waiting-list view.
- Surface relevant notifications.
- Allow authorized administrators to review eligible requests.
- Handle priority conflicts gracefully.

Do not automatically approve a student from the frontend.

---

# 20. Payment recording and activation

Integrate the pending-payment stage into admissions.

## 20.1 Record cash against an approved request

Use:

```http
POST /api/v1/admin/enrollment-requests/{id}/payments
```

Example:

```json
{
  "amount": 400,
  "clientRequestId": "UNIQUE_OPERATION_ID",
  "notes": "Cash received at reception."
}
```

Display:

- Student.
- Request number.
- Total amount.
- Amount already received.
- Outstanding balance.
- Required activation amount.
- Remaining activation amount.
- Payment deadline.
- Installment schedule.
- Payment history.

Provide a clear payment-recording form consistent with the existing cash payment UI.

### Validation

- Amount must be positive.
- Maximum two decimal places.
- Prevent invalid numeric input.
- Prevent amounts exceeding the actual outstanding balance.
- Allow partial payments where supported.
- Allow payment toward the remaining purchase balance when supported.
- Require confirmation before recording money.
- Prevent duplicate submissions.

The backend controls payment allocation and activation.

## 20.2 Activation rules

| Scenario | Expected behavior |
|---|---|
| Full payment plan | Activate after the required full amount is received |
| Installment plan | Activate after the required first installment is received |
| Partial payment below threshold | Remain Approved |
| Fully discounted enrollment | Activate on approval |
| Free program | Activate on approval |
| Free trial | Activate on approval |

After successful activation:

- Display the Enrolled status.
- Display linked enrollment IDs.
- Provide navigation to the enrollment.
- Refresh balances and installment schedules.
- Refresh cohort availability.
- Refresh relevant student data.
- Refresh notification state.

## 20.3 Additional payments after activation

Use the existing payment endpoint:

```http
POST /api/v1/admin/enrollments/{id}/payments
```

Do not continue recording ordinary installment payments against the enrollment request after activation.

Use the primary billing enrollment for package payments.

Preserve existing payment behavior and refund functionality.

## 20.4 Existing cash payment refunds

Continue using:

```http
POST /api/v1/admin/payments/{id}/refund
```

Preserve payment history.

A refund does not automatically restore redeemed promotional quota.

Refresh affected financial information after a successful refund.

---

# 21. Partial cash reconciliation

An approved request may expire or be cancelled after receiving a partial payment.

The backend preserves the receipt and identifies cash that must be returned.

Implement the necessary administrative experience.

Display prominently:

- Original received amount.
- Cash requiring return.
- Relevant receipts.
- Request status.
- Previous return information.
- Return timestamp.
- Recorded administrator when available.

Use:

```http
POST /api/v1/admin/enrollment-requests/{id}/cash-return
```

Example:

```json
{
  "clientRequestId": "UNIQUE_OPERATION_ID"
}
```

Require the appropriate refund permission.

Use a strong confirmation dialog explaining that the administrator is recording a completed physical cash return.

Do not represent this endpoint as an automatic bank transfer or electronic refund.

Prevent duplicate cash-return submissions.

Distinguish pre-activation cash returns from refunds of activated enrollment payments.

---

# 22. Advanced promo code management

Extend the existing discounts management feature into a complete promotional pricing administration experience.

Preserve support for existing automatic discounts without codes.

## 22.1 Discounts and promo codes list

Use:

```http
GET /api/v1/admin/pricing/discounts
```

Implement:

- Server-side pagination.
- Search by code or name.
- Filter by scope.
- Filter by discount type.
- Filter by manual active status.
- Filter by effective availability.
- Date range filtering.
- Clear filters.
- Refresh.
- Create promotion.
- View details.
- Edit promotion.
- Enable or disable promotion.
- View statistics.
- View redemption history.
- Existing authorized deletion functionality.

Suggested columns:

- Promotion name.
- Promo code.
- Discount type.
- Value.
- Maximum discount.
- Scope.
- Audience.
- Validity period.
- Redeemed usage.
- Reserved usage.
- Global limit.
- Effective availability.
- Manual status.
- Actions.

For automatic discounts, display a localized automatic-discount label instead of an empty code.

### Distinguish availability from activation

A manually enabled promotion can still be unavailable because of:

- A future start date.
- Expiration.
- Exhausted global quota.
- Other eligibility conditions.

Display the backend-provided `isAvailable` and `isActive` separately.

Do not imply that enabling a promotion overrides its limits or validity period.

---

# 23. Promo code creation and editing form

Build a complete, accessible creation and editing experience.

Use the existing form architecture.

Group fields into logical sections.

## 23.1 Basic information

Fields:

- Promotion name.
- Promotion mode.
  - Automatic discount.
  - Promo code.
- Promo code.
- Discount type.
  - Percentage.
  - Fixed amount.
- Discount value.
- Maximum discount amount.
- Active status.

### Validation rules

- Promotion name is required.
- Promo code is required for code-based promotions.
- Promo code must be nonblank.
- Trim surrounding whitespace.
- Respect backend maximum lengths.
- Percentage must be greater than zero and at most 100.
- Fixed amount must be positive.
- Maximum monetary discount must be positive when supplied.
- Monetary values must respect the supported precision.

For percentage discounts, show a percent suffix.

For monetary amounts, display EGP.

A value of `20` represents `20%`.

## 23.2 Validity period

Fields:

- Optional start date and time.
- Optional end date and time.
- No start restriction option.
- No end restriction option.

Rules:

- End must follow start.
- Send timestamps with explicit offsets or UTC.
- Display values in Africa/Cairo.
- Correctly handle daylight saving transitions.
- Start is inclusive.
- End is exclusive.

Do not hardcode Cairo as a permanent UTC+2 offset.

## 23.3 Usage restrictions

Fields:

- Unlimited global usage toggle.
- Global usage limit.
- Unlimited per-student usage toggle.
- Per-student usage limit.

Support:

- One use per student.
- Multiple uses per student.
- Global usage limits.
- Unlimited usage.

Use `null` for unlimited optional limits.

Do not send zero to represent unlimited.

When editing an existing promotion, display its existing redeemed and reserved usage.

Handle backend rejection when an administrator attempts to lower a limit below committed usage.

## 23.4 Promotion scope

Provide a scope selector using the correct numeric values.

| Scope | Required selection |
|---|---|
| All | No target selection |
| Course | One or more courses |
| Plan | One or more pricing plans |
| Cohort | One or more cohorts |
| Package | One or more packages |

Use dynamic form controls and searchable selection components.

Use the existing backend endpoints for selecting eligible targets.

Support paginated search where available.

Display meaningful labels instead of raw UUIDs.

Send the correct target arrays:

```typescript
courseIds
planIds
cohortIds
packageIds
```

Clear incompatible target fields when the administrator changes the scope.

Prevent submission with missing or inconsistent targets.

Preserve compatibility with existing single-target discounts using `scopeEntityId`.

## 23.5 Student targeting

Provide an independent audience section.

Options:

- All eligible students.
- Specific students only.

When specific students are selected:

- Display a searchable student selector.
- Support selecting one or multiple students.
- Display available authorized identifying information.
- Allow removing selected students.
- Preserve selections across pagination and search results.
- Submit stable student IDs.

Use:

```typescript
eligibleStudentIds
```

Never infer eligibility from a student name.

A restricted audience with no selected students must fail validation.

An unrestricted audience should use the documented omitted or null representation.

### Sibling promotions

The backend supports administrator-verified eligibility through explicit student targeting.

Allow administrators to select verified student accounts.

Do not create automatic sibling detection, guardian matching or name-based eligibility logic.

## 23.6 Stacking policy

Provide:

- Exclusive.
- Stackable.

Include a concise localized explanation of each option.

Explain that the backend determines the eligible combination and final savings.

Preserve the supplied stacking policy when editing existing discounts.

## 23.7 Example creation payload

Use the actual backend contract.

```json
{
  "code": "ELEVEN20",
  "name": "20% off the selected course",
  "type": 1,
  "value": 20,
  "scope": 2,
  "courseIds": [
    "11111111-1111-4111-8111-111111111111"
  ],
  "eligibleStudentIds": [
    "22222222-2222-4222-8222-222222222222"
  ],
  "startsAt": "2027-01-01T00:00:00Z",
  "endsAt": "2027-02-01T00:00:00Z",
  "globalLimit": 100,
  "perStudentLimit": 1,
  "maxDiscountAmount": 300,
  "isActive": true,
  "stacking": 1
}
```

## 23.8 Editing promotions

Use:

```http
PATCH /api/v1/admin/pricing/discounts/{id}
```

Use the current base64 version returned by the backend.

Respect the backend's partial-update semantics.

The PATCH contract supports explicit clearing options:

```typescript
clearAudience
clearLimits
clearDates
clearCap
```

Omitted or null PATCH fields may retain existing values.

Implement deliberate clearing of values using the documented flags.

When changing scope, send the complete intended replacement target list.

For conversion between automatic and code-based discounts, use the existing full replacement operation where required by the backend guide.

Handle stale-version conflicts by reloading the current promotion and informing the administrator.

Never overwrite another administrator's changes silently.

---

# 24. Enable and disable promo codes

Use:

```http
PATCH /api/v1/admin/pricing/discounts/{id}/status
```

Example:

```json
{
  "isActive": false,
  "version": "CURRENT_PROMOTION_VERSION"
}
```

Requirements:

- Explicit enable and disable actions.
- Confirmation before disabling when appropriate.
- A pending state while submitting.
- Updated returned rowversion.
- Updated effective availability.
- Error recovery.
- Preservation of redemption history.
- Preservation of existing usage.
- Preservation of approved reservations.

Reactivation must respect existing dates and limits.

Use disabling as the principal way to stop future promotion usage while retaining history.

---

# 25. Promotion details, statistics and history

Implement a promotion details experience with appropriate tabs or sections.

## 25.1 Overview

Display:

- Code.
- Promotion name.
- Type.
- Value.
- Maximum discount.
- Scope.
- Eligible targets.
- Eligible student audience.
- Validity dates.
- Global limit.
- Per-student limit.
- Stacking policy.
- Active status.
- Effective availability.
- Created and updated timestamps.

## 25.2 Statistics

Use:

```http
GET /api/v1/admin/pricing/discounts/{id}/statistics
```

Display:

- Lifetime redeemed uses.
- Current reservations.
- Remaining quota.
- Unique students.
- Period redemptions.
- Total discount granted.
- Associated net sales.
- Refunds.
- Currency.

Support date filtering.

Clearly distinguish lifetime quota information from date-filtered activity.

Use the server's financial figures directly.

Do not sum payment allocations or stacked promotion totals again.

## 25.3 Redemption history

Use:

```http
GET /api/v1/admin/pricing/discounts/{id}/redemptions
```

Implement:

- Pagination.
- Status filtering.
- Date filters.
- Student identifier.
- Request link when authorized.
- Enrollment link when authorized.
- Applied code.
- Savings.
- Application timestamp.
- Redemption timestamp.
- Reservation expiration.
- Release timestamp.

Display status badges for:

- Reserved.
- Redeemed.
- Released.
- Reversed.

Respect reporting permissions.

Never expose redemption history to unauthorized students.

---

# 26. Existing admin pricing calculator

Extend:

```http
POST /api/v1/admin/pricing/calculate
```

Support the actual extended request contract, including:

- Plan ID.
- Coupon codes.
- Student context.
- Cohort context.
- Package context.
- Additional package cohorts.

Maintain compatibility with existing calls that supply only `planId` and optional `couponCodes`.

Allow administrators to preview restricted promotions for the selected student.

Display:

- Base price.
- Applied promotions.
- Rejected promotions and reasons.
- Discount amounts.
- Final amount.
- Installments.
- Due dates.
- Activation amount.

The existing administrative calculator may return a successful HTTP response containing rejected promotions.

Inspect the `rejected` collection.

Do not display rejected codes as successfully applied.

Do not expose administrative simulation overrides in the student enrollment flow.

---

# 27. Existing direct admin enrollment

Preserve direct administrative enrollment through:

```http
POST /api/v1/admin/enrollments
```

Existing administrators must still be able to enroll a student without an enrollment request.

Preserve the existing fields:

```typescript
studentId
cohortId
planId
couponCodes
firstDueDate
notes
```

Enhance the experience with:

- Student selection.
- Cohort selection.
- Compatible plan selection.
- Promo code application.
- Student-aware server preview.
- Updated price breakdown.
- Installment schedule.
- Availability information.
- Coupon eligibility errors.
- Reservation and waitlist conflict handling.

Do not convert direct enrollment into an admission request automatically.

Do not remove existing direct enrollment capabilities.

---

# 28. Permissions and authorization

Integrate all new routes, navigation items and actions with the existing authorization system.

Use the exact permission codes.

| Feature | Required permission |
|---|---|
| View admissions | `admissions.read` |
| Approve requests | `admissions.approve` |
| Reject requests | `admissions.reject` |
| Manage waitlist | `admissions.waitlist` |
| Cancel requests | `admissions.cancel` |
| Admissions statistics | `admissions.reports` |
| View pricing | `pricing.read` |
| Create and edit promotions | `pricing.write` |
| Enable and disable promotions | `pricing.write` |
| Delete promotions | `pricing.delete` |
| Promotion reporting | `pricing.reports` |
| Manage trial cohorts | `cohorts.write` |
| Record payments | `payments.write` |
| Record cash returns and refunds | `payments.refund` |
| Direct enrollment | `enrollments.write` |

Some backend operations require multiple permissions simultaneously.

For example:

```text
Approve request
admissions.read + admissions.approve

Record request payment
admissions.read + payments.write

Record cash return
admissions.read + payments.refund
```

Verify all combinations against the updated API specification.

### Requirements

- Register permission constants centrally.
- Protect frontend routes.
- Restrict navigation items.
- Restrict action buttons.
- Preserve existing SuperAdmin behavior.
- Preserve existing role assignments.
- Handle permission changes after authentication refresh.
- Handle unauthorized API responses gracefully.
- Never grant administrative access through frontend-only role assumptions.

Frontend visibility controls improve the user experience. Backend authorization remains authoritative.

---

# 29. Notifications integration

Extend the existing notification UI.

Support:

```typescript
NotificationType.Admission = 6
```

Use the provided `relatedEntityId` to navigate to the correct request.

## 29.1 Student notifications

Support:

- Request submitted.
- Request approved.
- Request rejected.
- Request waitlisted.
- Pricing changed.
- Payment deadline approaching.
- Reservation expired.
- Request cancelled.
- Enrollment activated.

## 29.2 Administrator notifications

Support:

- New enrollment request.
- Student cancellation.
- Newly available seat for waitlisted students.

## 29.3 Navigation

When a student opens an admission notification, navigate to the student's own request details.

When an authorized administrator opens a relevant admission notification, navigate to the admin request detail.

Handle users with multiple roles carefully using the existing application context and permissions.

Preserve existing:

- Unread counts.
- Mark as read.
- Mark all as read.
- Notification pagination.
- Existing notification types.
- Refresh behavior.

Do not manufacture notifications locally when the backend already creates them.

---

# 30. Error handling

Use the existing centralized HTTP error mechanism.

Support RFC 7807 ProblemDetails and ValidationProblemDetails.

Example:

```json
{
  "title": "Coupon.Invalid",
  "status": 400,
  "detail": "This code is unavailable.",
  "errors": {
    "couponCodes": [
      "This code is unavailable."
    ]
  }
}
```

Handle:

| Status | Expected behavior |
|---|---|
| 400 | Field validation or business validation |
| 401 | Existing authentication recovery flow |
| 403 | Permission denied |
| 404 | Resource unavailable or inaccessible |
| 409 | Conflict, stale state, changed quote or unavailable capacity |
| 429 | Rate limiting and safe retry guidance |
| 500+ | Friendly error and safe recovery |
| Network failure | Preserve user input and operation identity |

Support at least the documented error codes.

### Admissions

```text
Admission.Invalid
Admission.Student
Admission.Trial
Admission.NotFound
Admission.Duplicate
Admission.Queue
Admission.Reason
Admission.Transition
Admission.Occupied
Admission.Stale
Admission.Payment
Admission.Expired
Admission.Billing
Admission.Busy
Admission.Idempotency
Admission.QuoteChanged
```

### Cohorts and pricing

```text
Cohort.NotOpen
Cohort.AtCapacity
PricingPlan.Mismatch
PricingPlan.Inactive
Package.Mismatch
Package.CohortsRequired
Enrollment.AlreadyEnrolled
```

### Discounts

```text
Discount.Invalid
Discount.NotFound
Discount.Target
Discount.Audience
Discount.CodeConflict
Discount.Stale
Discount.Committed
```

### Coupons

Use the coupon error codes documented earlier.

Display field-specific errors next to the relevant form controls.

Do not show raw exception messages, stack traces, internal database errors or `[object Object]`.

---

# 31. Localization and bilingual support

Every new user-facing feature must support:

- English.
- Arabic.
- LTR.
- RTL.

Use the existing localization infrastructure.

Do not hardcode visible text in components.

Add translations for:

- Navigation.
- Page titles.
- Form labels.
- Placeholders.
- Buttons.
- Tooltips.
- Table headers.
- Statuses.
- Validation errors.
- Confirmation dialogs.
- Success messages.
- Empty states.
- Payment instructions.
- Pricing descriptions.
- Deadline messages.
- Promo code errors.
- Notifications.
- Accessibility labels.

Suggested terminology:

| English | Arabic |
|---|---|
| Enrollment Requests | طلبات الالتحاق |
| Admissions | القبول والتسجيل |
| Pending Review | قيد المراجعة |
| Approved | تمت الموافقة |
| Awaiting Payment | بانتظار الدفع |
| Rejected | مرفوض |
| Waiting List | قائمة الانتظار |
| Cancelled | ملغي |
| Expired | انتهت المهلة |
| Enrolled | تم التسجيل |
| Free Trial | تجربة مجانية |
| Book Free Trial | احجز تجربة مجانية |
| Promo Code | كود الخصم |
| Apply Code | تطبيق الكود |
| Remove Code | إزالة الكود |
| Maximum Discount | الحد الأقصى للخصم |
| Usage Limit | حد الاستخدام |
| Remaining Seats | المقاعد المتاحة |
| Payment Deadline | آخر موعد للدفع |
| Amount Due | المبلغ المستحق |
| Confirm Updated Price | تأكيد السعر الجديد |
| Record Payment | تسجيل دفعة |
| Return Cash | تسجيل رد المبلغ |
| Private Admin Notes | ملاحظات إدارية خاصة |

Ensure:

- Correct RTL layout.
- Natural Arabic typography.
- Correct icon direction.
- Correct positioning of form controls.
- Correct number and currency formatting.
- Correct date and time formatting.
- Proper handling of Latin promo codes within Arabic interfaces.
- Proper display of long Arabic text.

Use direction isolation for identifiers, codes and mixed-language content where needed.

---

# 32. Currency, amounts and timezone

The platform uses EGP.

Use the existing currency formatting utilities or `Intl.NumberFormat`.

Support two decimal places where appropriate.

Do not use floating-point frontend calculations as the financial source of truth.

For time handling:

- Backend timestamps are stored in UTC.
- Display timestamps using `Africa/Cairo`.
- Respect daylight saving.
- Send explicit offsets or UTC.
- Preserve date-only values without unintended timezone conversion.
- Use the server-provided payment deadlines.
- Treat promotional end timestamps as exclusive.

Test date handling around midnight and timezone transitions.

---

# 33. UI/UX and visual quality

Deliver a polished, production-ready experience consistent with the existing Eleven Academy identity.

The new features should feel like a natural extension of the application.

## 33.1 Student experience

Prioritize:

- Clear course selection.
- Simple enrollment steps.
- Transparent pricing.
- Visible savings.
- Clear payment requirements.
- Understandable admission statuses.
- Obvious next actions.
- Minimal unnecessary form fields.
- Excellent mobile usability.

## 33.2 Administrator experience

Prioritize:

- Efficient scanning.
- Fast searching and filtering.
- Clear status indicators.
- Accurate financial information.
- Safe destructive or financial actions.
- Easy comparison of requests.
- Low-friction data entry.
- Readable dense information.
- Accessible confirmation dialogs.

## 33.3 Shared components

Reuse or create reusable components where justified, such as:

- Enrollment request status badge.
- Enrollment request timeline.
- Cohort selector.
- Pricing plan selector.
- Promo code input.
- Applied discount list.
- Price breakdown.
- Installment schedule.
- Payment deadline indicator.
- Student search selector.
- Promotion scope selector.
- Promotion availability badge.
- Usage progress indicator.
- Cash payment dialog.
- Confirmation dialog.
- Empty state.
- Error state.
- Loading skeleton.

Avoid excessive abstraction.

## 33.4 Responsive design

Verify layouts at representative widths:

- 360px.
- 390px.
- 768px.
- 1024px.
- 1280px.
- 1440px and above.

Ensure:

- No unintended horizontal scrolling.
- No overlapping labels.
- No clipped buttons.
- No inaccessible modal content.
- No broken RTL layouts.
- No unreadable financial summaries.
- No desktop-only critical actions.

---

# 34. Accessibility

Follow WCAG 2.2 AA practices where applicable.

Implement:

- Semantic HTML.
- Proper form labels.
- Keyboard navigation.
- Visible focus indicators.
- Accessible dialogs.
- Focus trapping and restoration.
- Appropriate dialog announcements.
- Accessible error descriptions.
- Screen-reader feedback for dynamic pricing changes.
- Sufficient color contrast.
- Status indicators with text and icons.
- Accessible loading states.
- Appropriate touch targets.
- Reduced-motion support where relevant.

Do not communicate financial or admission status solely through color.

---

# 35. State management and performance

Use the existing state-management pattern.

Ensure:

- A single authoritative frontend representation of each request.
- No conflicting cached pricing snapshots.
- Correct invalidation after mutations.
- Cancellation of obsolete preview requests.
- Debounced search inputs.
- Server-side pagination.
- Server-side filtering.
- Efficient student and target selectors.
- Proper subscription and timer cleanup.
- Lazy-loaded feature routes where consistent.
- No repeated unnecessary API calls.
- No N+1 detail requests from list pages.
- Safe handling of rapid interaction.
- No sensitive financial or personal information in browser logs.

Refresh the appropriate dependencies after:

- Request submission.
- Approval.
- Rejection.
- Waitlisting.
- Cancellation.
- Reconfirmation.
- Payment recording.
- Cash reconciliation.
- Promotion creation.
- Promotion editing.
- Promotion activation changes.
- Enrollment activation.
- Refunds.

Avoid aggressive polling.

Reuse existing data-refresh mechanisms where available.

---

# 36. Testing requirements

Implement and run relevant frontend tests using the project's existing tools.

## 36.1 Unit tests

Cover:

- Enum mappings.
- Status presentation.
- Allowed actions.
- Permission combinations.
- Form validation.
- Promo code normalization.
- Duplicate code prevention.
- Percentage validation.
- Fixed discount validation.
- Monetary cap validation.
- Usage limits.
- Date window validation.
- Student audience validation.
- Scope selection.
- Clearing PATCH fields.
- Currency formatting.
- Cairo timezone formatting.
- Idempotency key lifecycle.
- API error mapping.
- Pricing preview race handling.
- Request version handling.

## 36.2 Component and integration tests

Cover:

- Public cohort selection.
- Plan selection.
- Applying a promo code.
- Removing a promo code.
- Replacing a promo code.
- Multiple promo codes.
- Invalid coupon errors.
- Pricing summary updates.
- Installment schedule updates.
- Request submission.
- Duplicate submission prevention.
- Request cancellation.
- Request approval.
- Request rejection.
- Waitlist management.
- Pricing reconfirmation.
- Partial payments.
- Enrollment activation.
- Partial cash returns.
- Promotion creation.
- Promotion editing.
- Enable and disable promotion.
- Promotion statistics.
- Redemption history.
- Arabic and English rendering.

## 36.3 End-to-end acceptance journeys

Use an isolated development or test backend with authorized test accounts and data.

Do not create test data in production or a live public catalog.

### Journey 1 — Create and manage ELEVEN20

1. Authenticate as an authorized administrator.
2. Open promo code management.
3. Create `ELEVEN20`.
4. Select percentage discount.
5. Set the value to 20%.
6. Set the maximum monetary discount to 300 EGP.
7. Select a course.
8. Restrict eligibility to a selected student.
9. Set global usage to 100.
10. Set per-student usage to one.
11. Configure dates.
12. Save.
13. Verify persisted details.
14. Edit the promotion.
15. Disable it.
16. Reactivate it.
17. Verify statistics and usage history.

### Journey 2 — Student applies a promotion

1. Authenticate as an eligible student.
2. Select a course.
3. Select a cohort.
4. Select a pricing plan.
5. Preview without a code.
6. Apply ELEVEN20.
7. Verify the updated price.
8. Remove it.
9. Verify the original price returns.
10. Apply an invalid code.
11. Verify localized error feedback.
12. Reapply the valid code.
13. Submit the request.
14. Verify the request appears in the student portal.
15. Verify no quota was consumed before approval.

### Journey 3 — Ineligible student

1. Authenticate as a different student.
2. Select the same program.
3. Apply the restricted code.
4. Verify the generic eligibility error.
5. Confirm private eligibility information is never exposed.

### Journey 4 — Approval and payment activation

1. Open the submitted request as an administrator.
2. Review the accepted quote.
3. Approve the request.
4. Verify the payment deadline.
5. Verify the seat reservation.
6. Verify promo usage is reserved.
7. Record a partial payment.
8. Verify the request remains approved when below the threshold.
9. Record the remaining activation amount.
10. Verify the request becomes enrolled.
11. Verify the linked enrollment.
12. Verify the installment schedule.
13. Verify the student notification.
14. Verify course access.

### Journey 5 — Expiry and waiting list

1. Reserve the last available seat.
2. Submit another eligible student's waitlist request.
3. Verify the waiting-list status.
4. Allow the first reservation to expire using the isolated test environment.
5. Refresh the request.
6. Verify the expired state.
7. Verify promo usage is released.
8. Verify seat availability returns.
9. Verify the next waiting-list request can be reviewed.

### Journey 6 — Changed price

1. Submit a request with an accepted quote.
2. Change the relevant pricing or promotion before approval.
3. Attempt approval.
4. Verify the pricing conflict.
5. Verify the student receives an action-required indicator.
6. Review the original and updated prices.
7. Reconfirm the updated terms.
8. Approve successfully.

### Journey 7 — Free trial

1. Mark an eligible empty cohort as a trial.
2. Open the course details as a student.
3. Select the trial.
4. Submit the short booking form.
5. Approve the request.
6. Verify immediate enrollment.
7. Verify no payment or unnecessary installment is required.
8. Verify access is limited to the relevant trial cohort.

### Journey 8 — Multi-course package

1. Select a published package.
2. Select a compatible cohort for every included course.
3. Select the primary pricing plan.
4. Apply a package promotion.
5. Verify the total savings.
6. Verify the monetary cap is applied once.
7. Submit the request.
8. Approve it.
9. Record the activation payment.
10. Verify all linked enrollments.
11. Verify the primary billing enrollment.

### Journey 9 — Existing direct enrollment

1. Authenticate as an authorized administrator.
2. Open the existing direct enrollment screen.
3. Select a student.
4. Select a cohort.
5. Select a plan.
6. Apply a valid promotion.
7. Verify the server-calculated price.
8. Create the enrollment directly.
9. Record a payment.
10. Verify the existing refund flow still works.

### Journey 10 — Concurrency and duplicate protection

Verify:

- Rapid repeated clicking.
- Repeated submission.
- Network timeout and retry.
- Duplicate payment protection.
- Stale promotion edits.
- Stale admission decisions.
- Last-seat conflicts.
- Exhausted coupon quota.
- Payment deadline expiration while a page is open.

## 36.4 Browser verification

Run the application and visually inspect the implemented pages using available browser automation or browser-testing tools.

Verify:

- Actual API requests.
- Correct request bodies.
- Correct responses.
- Loading states.
- Error states.
- Empty states.
- Successful states.
- Responsive layouts.
- Arabic RTL.
- English LTR.
- Browser console errors.
- Unhandled promise rejections.
- Broken navigation.
- Form accessibility.

Fix issues discovered during verification.

If a particular end-to-end journey cannot be executed because a test backend or account is unavailable, document the precise blocker and complete every independently verifiable part.

---

# 37. Documentation deliverables

Create a frontend documentation file following the project's conventions, preferably:

```text
docs/ENROLLMENT_REQUESTS_IMPLEMENTATION.md
```

Include:

1. Implemented features.
2. Frontend architecture and feature locations.
3. Added or modified routes.
4. Added or modified API services.
5. DTOs and enum mappings.
6. Permissions and navigation visibility.
7. Enrollment request state transitions.
8. Pricing preview behavior.
9. Promo code management.
10. Reservation and activation behavior.
11. Package enrollment.
12. Free trial booking.
13. Cash reconciliation.
14. Notification integration.
15. Localization changes.
16. Error handling.
17. Idempotency behavior.
18. Testing instructions.
19. Manual verification checklist.
20. Known limitations or backend dependencies.

Document any discrepancies discovered between the original frontend and the updated backend contract.

---

# 38. Implementation order

Execute the work in the following order, adapting to the repository when necessary.

### Phase 1 — Discovery and contract alignment

- Read repository instructions.
- Read the three backend reference files.
- Inspect existing frontend architecture.
- Inventory current functionality.
- Resolve DTO and enum discrepancies.
- Identify reusable components.

### Phase 2 — API and shared models

- Integrate TypeScript interfaces.
- Correct enum mappings.
- Implement API service methods.
- Register permissions.
- Implement error mappings.
- Implement shared pricing and status presentation.
- Implement idempotency utilities.

### Phase 3 — Advanced promotion administration

- Extend discount management.
- Implement creation and editing.
- Implement audience targeting.
- Implement scope targeting.
- Implement usage restrictions.
- Implement activation controls.
- Implement statistics and history.
- Extend the admin pricing calculator.

### Phase 4 — Public catalog and enrollment

- Integrate available cohorts.
- Integrate pricing plans.
- Integrate packages.
- Implement the enrollment flow.
- Implement promo code previews.
- Implement submission.
- Implement trial booking.

### Phase 5 — Student portal

- Implement request list.
- Implement request detail.
- Implement status history.
- Implement cancellations.
- Implement pricing reconfirmation.
- Implement payment deadline presentation.

### Phase 6 — Admissions administration

- Implement admissions overview.
- Implement request management.
- Implement filtering and sorting.
- Implement request review.
- Implement approval and rejection.
- Implement waiting-list management.
- Implement cancellation.

### Phase 7 — Payments and activation

- Implement pre-activation cash recording.
- Implement partial payment handling.
- Implement enrollment activation navigation.
- Implement cash reconciliation.
- Verify existing payments and refunds.
- Verify direct administrative enrollment.

### Phase 8 — Notifications and localization

- Integrate admission notifications.
- Complete Arabic and English translations.
- Verify RTL and LTR layouts.
- Verify permissions and navigation.

### Phase 9 — Quality assurance

- Run builds.
- Run linting.
- Run type checking.
- Run unit tests.
- Run integration tests.
- Run available end-to-end tests.
- Perform browser verification.
- Resolve regressions.
- Complete documentation.

Continue through all phases without waiting for approval between routine implementation steps.

---

# 39. Definition of done

The task is complete only when:

- [ ] The existing frontend architecture is preserved.
- [ ] Updated backend contracts are integrated.
- [ ] All enum mappings are correct.
- [ ] Public cohort availability works.
- [ ] Public pricing plans work.
- [ ] Package selection works.
- [ ] Student enrollment previews work.
- [ ] Promo code application and removal work.
- [ ] Server-calculated pricing is displayed accurately.
- [ ] Enrollment request submission works.
- [ ] Student request tracking works.
- [ ] Request cancellation works.
- [ ] Changed pricing reconfirmation works.
- [ ] Free trial booking works.
- [ ] Admissions statistics work.
- [ ] Admin request review works.
- [ ] Approval, rejection and waitlisting work.
- [ ] Payment recording works.
- [ ] Partial payment handling works.
- [ ] Enrollment activation works.
- [ ] Cash-return reconciliation works.
- [ ] Promo code creation and editing work.
- [ ] Student and program targeting work.
- [ ] Usage limits and monetary caps are supported.
- [ ] Promotion activation and deactivation work.
- [ ] Promotion statistics work.
- [ ] Redemption history works.
- [ ] Existing direct enrollment still works.
- [ ] Existing payments and refunds still work.
- [ ] Notifications navigate correctly.
- [ ] All required permissions are enforced in the UI.
- [ ] Arabic and English translations are complete.
- [ ] RTL and LTR layouts are verified.
- [ ] Responsive layouts are verified.
- [ ] Accessibility requirements are addressed.
- [ ] Loading, error and empty states are implemented.
- [ ] No production functionality uses mocked data.
- [ ] No new TypeScript errors are introduced.
- [ ] No new build or lint regressions are introduced.
- [ ] Relevant tests are implemented and executed.
- [ ] Frontend documentation is updated.
- [ ] The backend repository remains unchanged.

---

# 40. Required final response

When implementation is complete, provide a structured report containing:

## Implementation summary

Summarize what was implemented and how the student and administrator workflows operate.

## Files changed

Group changed files by:

- Models and DTOs.
- API services.
- Shared components.
- Student features.
- Admin features.
- Routing and permissions.
- Localization.
- Tests.
- Documentation.

## API coverage

Provide a table showing each required endpoint, its frontend integration location and its verification status.

## Compatibility

Document:

- Corrected enum mappings.
- Existing routes preserved.
- Existing functionality preserved.
- Any behavior changes.
- Any backend contract discrepancies.

## Testing results

Report actual commands executed and results.

Include:

- Build results.
- Type-check results.
- Lint results.
- Unit test counts.
- Integration test counts.
- End-to-end test results.
- Browser verification results.
- Unverified scenarios.

Never claim that a test passed unless it was actually executed successfully.

## Remaining issues

List any genuine unresolved dependencies, backend limitations or unavailable testing resources.

Distinguish completed functionality from anything that remains unverified.

---

**Final instruction:** Implement this entire feature set end to end in the existing frontend repository. Use the updated OpenAPI specification and integration guide throughout implementation. Preserve existing functionality, maintain production-quality UI and code, and verify the result against the actual backend. Do not stop at analysis, scaffolding, placeholder screens or partial API integration.
