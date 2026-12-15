# Enrollment requests, cash admissions and promotions

Use [the exported v1 contract](openapi-updated.json) for the HTTP schema. [TypeScript interfaces](admissions.ts) cover the feature. Complete example bodies and responses below come from HTTP integration tests with disposable SQL Server data. Substitute IDs, dates, versions and quote references from your own environment.

## What to implement first

1. Load public cohorts and plans in parallel. A package requires one cohort per included course. Show the remaining seat count and allow a waitlist opt-in when full. An unlimited cohort has null capacity and null available seats.
2. Authenticate the student. Send the complete selection for each preview, including after adding, replacing or clearing a coupon. Ignore late responses from earlier previews. Render server amounts and dates. Do not calculate discounts in the browser.
3. Submit the selection, the last accepted quoteReference and a new clientRequestId. Use a fresh UUID for each logical action. Reuse it only for a retry of the same payload. Refresh the detail after a retry because the original success can be older than the current state.
4. Reviewers approve, reject, waitlist or cancel from the admin detail. Record cash against an approved request until it activates. Then use the existing enrollment payment API. Do not create a second enrollment for that student.
5. Read notifications through `GET /me/notifications`. Type 6 means Admission. The relatedEntityId is the request ID. Route reviewers to the admin detail and students to their own detail.

### Wire conventions

All routes below use `/api/v1`. Use JSON and bearer JWTs except for the public GETs. Send either `Accept-Language: ar` or `Accept-Language: en`. The deployed middleware also accepts `?lang=`, gives the query precedence and defaults to Arabic. Send one language preference to avoid ambiguity. Notification language comes from the recipient's profile.

IDs are UUID strings except the displayed request number (for example EA-10001) and opaque operation IDs. Date-only strings use YYYY-MM-DD. Send timestamps with Z or an explicit UTC offset. Convert the selected local wall time using Africa/Cairo including daylight saving, then send the resulting ISO timestamp. For example January 1 at midnight in Cairo with offset +02:00 is December 31 at 22:00Z. Display UTC instants in Africa/Cairo. Ranges include the start and exclude the end.

Paged lists accept `page` and `pageSize` starting at 1, default 1 and 10, maximum size 100. The response includes items, totalCount, page, pageSize, totalPages, hasPreviousPage and hasNextPage. Existing portal endpoints retain their previous wrappers.

### Enum mapping

| Enum | Numeric contract |
|---|---|
| EnrollmentStatus | Active 0, Suspended 1, Completed 2, Cancelled 3 |
| EnrollmentRequestStatus | Pending 0, Approved 1, Rejected 2, Waitlisted 3, Cancelled 4, Expired 5, Enrolled 6 |
| RequestKind | Course 0, Package 1, Trial 2 |
| PricingPlanType | Full 1, Monthly 2 (the installment option) |
| DiscountScope | All 1 (global), Course 2, **Plan 3**, Package 4, **Cohort 5** |
| DiscountType | Percentage 1, FixedAmount 2 |
| StackingPolicy | Exclusive 1, Stackable 2 |
| DiscountRejectionReason | Inactive 1, CouponRequired 2, CodeMismatch 3, NotStarted 4, Expired 5, GlobalLimitReached 6, UserLimitReached 7, NotStackable 8 |
| RedemptionStatus | Redeemed 0, Reserved 1, Released 2, Reversed 3 (reserved for a future reversal policy) |
| InstallmentStatus | Pending 0, Paid 1, Overdue 2, Waived 3 |
| PaymentStatus / PaymentMethod | Completed 0, Refunded 1 / Cash 0, Gateway 1 |
| CohortStatus | Draft 0, Open 1, InProgress 2, Completed 3, Cancelled 4 |

## Routes and permissions

### Catalog and student

| Method and route | Request and response | Access |
|---|---|---|
| GET /courses/{courseId}/available-cohorts | Page of AvailableCohort with session times and rooms. Private links are omitted. | Public |
| GET /courses/{courseId}/pricing-plans | Page of PublicPlan. The preview resolves automatic discounts. | Public |
| GET /packages | Page of PublicPackage with courseIds | Public |
| POST /me/enrollment-requests/preview | Selection → Quote | Student |
| POST /me/enrollment-requests | Submission → RequestDetail | Student |
| GET /me/enrollment-requests | Optional status → page of RequestSummary | Student |
| GET /me/enrollment-requests/{id} | RequestDetail | Owner |
| PATCH /me/enrollment-requests/{id}/cancel | Cancellation → RequestDetail | Owner |
| PATCH /me/enrollment-requests/{id}/reconfirm | Submission → RequestDetail | Owner |

The quote refresh operation is another preview. For reconfirmation retain the original cohort IDs and send the new plan, package or codes, quoteReference and a fresh clientRequestId. Show the quote for explicit student acceptance. Use a new request when changing cohorts. On a trial cohort a student may submit just cohortId and clientRequestId. A trial or bootcamp must use a dedicated cohort containing only its activities. All access is scoped to that cohort.

### Review and cash

| Method and route | Input → result | Permission |
|---|---|---|
| GET /admin/enrollment-requests | AdmissionsFilter → page of AdminRow | admissions.read |
| GET /admin/enrollment-requests/{id} | AdminDetail | admissions.read |
| GET /admin/enrollment-requests/statistics | from, to → AdmissionsStats | admissions.reports |
| PATCH /admin/enrollment-requests/{id}/approve | Decision → AdminDetail | admissions.read + admissions.approve |
| PATCH /admin/enrollment-requests/{id}/reject | Decision with reason → AdminDetail | admissions.read + admissions.reject |
| PATCH /admin/enrollment-requests/{id}/waitlist | Decision → AdminDetail | admissions.read + admissions.waitlist |
| PATCH /admin/enrollment-requests/{id}/cancel | Decision → AdminDetail | admissions.read + admissions.cancel |
| POST /admin/enrollment-requests/{id}/payments | AdmissionPayment → AdminDetail | admissions.read + payments.write |
| POST /admin/enrollment-requests/{id}/cash-return | CashReturn → AdminDetail | admissions.read + payments.refund |
| PATCH /admin/cohorts/{cohortId}/trial | TrialSetting → TrialSetting | cohorts.write |
| GET /admin/cohorts and /admin/cohorts/{id} | Existing cohort DTO plus isTrial, reservedSeats and hold-adjusted availableSeats | cohorts.read |
| POST /admin/enrollments | Existing direct single-course enrollment → EnrollmentDetailDto, HTTP 201 | enrollments.write |
| PATCH /admin/enrollments/{id}/status | Existing status action. Change a package through the primary enrollment. | enrollments.write |
| POST /admin/enrollments/{id}/payments | Existing cash payment, 201 or 200 on replay | payments.write |
| POST /admin/payments/{id}/refund | Existing full receipt refund with reason | payments.refund |

List filters are studentName, email, requestNumber, status, courseId, cohortId, promoCode, from, to, sort, page and pageSize. Sort values are newest (default), oldest, name and fifo. Use status=3 with sort=fifo. Waitlist positions count earlier requests sharing a cohort, ordered by waitlistedAt then request number. Stats filter by creation time. ConversionRate is 100 × Enrolled / all requests created during the interval, rounded to two places, or zero for no requests.

The optional version on a decision is the base64 rowversion from detail. Always include it when working from a review screen. Only reason is student-visible. Never put internal notes there. The user ID comes from the student token, course from the cohort, and approval terms from the accepted server snapshot.

| Current state | Next states |
|---|---|
| Pending | Approved, Rejected, Waitlisted, Cancelled |
| Waitlisted | Approved, Rejected, Cancelled |
| Approved | Enrolled, Cancelled, Expired |
| Enrolled, Rejected, Cancelled, Expired | Terminal |

A full cohort requires joinWaitlistIfFull=true to submit. Pending and waitlisted requests have no seat or coupon hold. Approvals reserve all requested seats and promo uses for 48 hours by default. FIFO review takes priority over pending requests and direct admission. A late worker does not extend the payment window. Students can cancel while canCancel is true. After rejection, cancellation or expiry, submit again with a new key. An enrolled student manages the resulting enrollment separately.

For Full, collect the total. For Monthly, collect at least the first positive installment. Before activation, amountDue is the remaining activation threshold while approved. Partial cash is a RequestReceipt. On activation all receipts become normal payments through the existing FIFO allocator with the recorded time and cashier. The enrollment, schedule, redemptions and access are created together. After activation amountDue is the outstanding non-waived balance. A free program or 100% discount activates at approval, without installments. Check status before displaying a historical deadline.

After cancellation or expiry any unallocated receipt shows returnDue. The cashier returns the amount and then confirms the entire outstanding cash return through cash-return. This action records the operator and time. It does not move money externally. Activated receipts follow the existing payment refund operation. Pre-activation receipts stay outside enrollment revenue reports until allocated. Use admin detail for cash awaiting allocation or return.

### Promotions

| Method and route | Input → result | Permission |
|---|---|---|
| GET /admin/pricing/discounts | Page of AdminDiscountDto | pricing.read |
| POST /admin/pricing/discounts | CreateDiscountRequest → AdminDiscountDto, HTTP 201 | pricing.write |
| GET /admin/pricing/discounts/{id} | AdminDiscountDto | pricing.read |
| PUT /admin/pricing/discounts/{id} | Legacy replacement, optional version | pricing.write |
| PATCH /admin/pricing/discounts/{id} | DiscountPatch with version → AdminDiscountDto | pricing.write |
| PATCH /admin/pricing/discounts/{id}/status | Explicit isActive and version → AdminDiscountDto | pricing.write |
| DELETE /admin/pricing/discounts/{id} | Legacy soft delete, 204 | pricing.delete |
| GET /admin/pricing/discounts/{id}/statistics | from, to → PromotionStatistics | pricing.reports |
| GET /admin/pricing/discounts/{id}/redemptions | status, from, to → page of RedemptionDto | pricing.reports |
| POST /admin/pricing/calculate | CalculatePriceRequest → PriceBreakdown | pricing.read |

Search with search (or legacy code) across name and code. Filter by scope, type, isActive, available and creation timestamps from/to. available means manually active, within the UTC window and under global quota. It is independent of a particular student's eligibility. Supply only the chosen scope's ID list. Legacy scopeEntityId still selects one target. Missing or null code means automatic. Whitespace-only strings are invalid. Codes are trimmed and uppercased. Omit eligibleStudentIds for an unrestricted audience. An empty explicit list fails validation. For a sibling offer an administrator verifies the relationship outside the portal, then explicitly approves the stable student IDs in this list. The server requires membership. It accepts no student-supplied relationship claims. There is no guardian graph.

Both perStudentLimit and legacy perUserLimit represent the same positive integer. If both are supplied they must agree. Null limits are unlimited. PATCH retains omitted or null values. Use clearLimits, clearDates, clearCap and clearAudience to remove restrictions. Send the complete replacement target list when changing scope. Always read back the returned version. To convert between coded and automatic discounts use the replacement PUT with every desired field. Disable instead of deleting when planning a later reactivation.

A plan uses discountedPrice when configured, otherwise price. Package price replaces the plan base. The primary plan determines the schedule. Select exactly one open non-trial cohort per published course. The primary cohort comes first, then additional cohort UUIDs in deterministic order. Split the package base equally to cents with residue on the last course. Course and cohort restrictions apply to matching lines. Plan, package and global offers apply across the purchase. Each application has one cap and one quota use. Allocate savings proportionally across eligible remaining balances and carry rounding residue forward. The primary seat owns billing. Other seat enrollments have a null planId and inherit the billing enrollment's access restrictions.

Percentage 20 means 20%. Compute on the eligible running balance, round to two places away from zero, then cap at maxDiscountAmount and the eligible balance. For ELEVEN20 with a 300 EGP cap, 1,000 saves 200 and leaves 800. At 2,000 it saves 300 and leaves 1,700. Apply stackable percentages in descending value then fixed amounts in descending value, breaking ties by ID. Compare that group with the best exclusive offer. Ties favor the stackable group. An explicitly supplied losing code is an error for purchase flows. Legacy admin simulations still return rejected entries for recognized but inapplicable dates, inactive codes, limits or stacking. Check rejected before presenting a result. Only admin simulations allow asOf and usageOverrides. Admin preview references are for simulation. Students submit references returned by their own preview.

Monthly installments truncate equal parts to cents and put the remainder in the last installment. The first due date is the accepted Cairo calendar day, then monthly on that day or the last valid day. A new preview is needed if that first date changes before submission. Approval retains the accepted anchor. The existing direct route allows firstDueDate. Plan or promotion changes before approval can trigger a 409. Once approved, later code edits, expiry and disabling do not invalidate the reservation.

Quota uses the larger of legacy UsageCount and identifiable historical ledger rows, plus new redeemed uses and unexpired reservations. Aggregate-only historical counts cannot identify individual students. Remaining is null when unlimited. UniqueStudents and Redeemed are lifetime figures. PeriodRedemptions, DiscountGranted, NetSales and Refunds filter purchases by redemption time. History filters by initial application time. Sales use the sum of completed cash payments, refunds use refunded payments. For stacked codes apportion each purchase's net and refunded amounts by the original savings share in ID order, carrying residual cents to the last share. Do not add individual installment amounts to sales again. Money is EGP. Refunds never replenish quota.

## Error handling

Use HTTP status, ProblemDetails.title and errors[field] for validation. Display localized detail. HTTP 400 covers invalid fields, invalid selection and coupon issues. Authentication and permission failures use 401 and 403. Missing or foreign requests return 404. Conflicting state, duplicate submissions with a new ID, edited quotes, capacity and expired holds use 409. Body binding errors can use ASP.NET's standard validation title.

* Coupon input errors use Coupon.Invalid, Coupon.Duplicate, Coupon.Inactive, Coupon.NotStarted, Coupon.Expired, Coupon.ScopeMismatch, Coupon.Ineligible, Coupon.GlobalLimitReached, Coupon.UserLimitReached and Coupon.NotStackable. The ineligible message is intentionally generic. Coupon.StudentRequired asks staff to select a student.
* Selection and review errors include Cohort.NotOpen, Cohort.AtCapacity, PricingPlan.Mismatch, PricingPlan.Inactive, Package.Mismatch, Package.CohortsRequired, Enrollment.AlreadyEnrolled, Admission.Invalid, Admission.Student, Admission.Trial, Admission.NotFound, Admission.Duplicate, Admission.Queue, Admission.Reason, Admission.Transition, Admission.Occupied, Admission.Stale, Admission.Payment, Admission.Expired, Admission.Billing, Admission.Busy and Admission.Idempotency.
* Admission.QuoteChanged requires preview and reconfirmation. Keep the pending or waitlisted request visible. A conflicting key needs investigation before resubmitting money. Never automatically generate a new key after a timeout.
* Discount.Invalid, Discount.NotFound, Discount.Target, Discount.Audience, Discount.CodeConflict, Discount.Stale and Discount.Committed identify admin form issues. A limit below committed usage requires releasing applicable holds or choosing a higher limit.

English and Arabic coupon examples

```json
{"title":"Coupon.Invalid","status":400,"detail":"This code is unavailable.","errors":{"couponCodes":["This code is unavailable."]}}
```

```json
{"title":"Coupon.Invalid","status":400,"detail":"هذا الرمز غير متاح.","errors":{"couponCodes":["هذا الرمز غير متاح."]}}
```

## Deployment and recovery

1. Back up the target, pause conflicting writes and run [the read-only collision report](../scripts/admissions-preflight.sql). For each collision have the promotion owner assign distinct codes to the existing IDs. Resolve empty or control-character codes explicitly. Preserve counts, enrollments and audit records. Rerun the report until clean. The normalized unique index also stops a conflicting migration.
2. Generate and review scripts at the solution root. Run database update only against an explicitly selected disposable or development database. Deploy the reviewed forward script explicitly for production, then run [permission seeding](../scripts/admissions-permissions.sql) if startup seeding is disabled. Existing custom roles need explicit assignments. Refresh tokens after permission changes.
3. Admissions:HoldHours defaults to 48, Admissions:ReminderHours to 6 and Admissions:WorkerEnabled to true. SQL Server serializes admission and discount writes under one transaction-owned application lock. This favors correctness over write throughput. Monitor lock waits as volume grows. Every minute a worker processes up to 100 deadlines and 100 mail items. In-app notices and email jobs commit with the decision. SMTP delivery uses a retry lease and is at least once if the process dies after SMTP accepts a message. Configure SMTP before enabling production email.
4. For rollback before live admissions, run the reviewed reverse script. Once requests, holds, receipts, null-plan enrollments or new discount data exist, stop writers and reconcile and archive them first. A downgrade removes new tables and cannot represent all new rows. Prefer a forward fix or a coordinated restore from the backup. Never recreate the database.

```powershell
dotnet ef migrations script 20261125044614_AddAuditLogs 20261215024037_AddAdmissionsAndPromotions --project src/Eleven.Infrastructure --startup-project src/Eleven.Api --output admissions-up.sql
dotnet ef database update 20261215024037_AddAdmissionsAndPromotions --project src/Eleven.Infrastructure --startup-project src/Eleven.Api
dotnet ef migrations script 20261215024037_AddAdmissionsAndPromotions 20261125044614_AddAuditLogs --project src/Eleven.Infrastructure --startup-project src/Eleven.Api --output admissions-down.sql
dotnet ef database update 20261125044614_AddAuditLogs --project src/Eleven.Infrastructure --startup-project src/Eleven.Api
```


## Verification and regeneration

The isolated migration test upgrades from AddAuditLogs, rejects a legacy collision, resolves the fixture's conflicting code explicitly, verifies historical counts, rolls back before any new admissions and reapplies. The suite never needs a live catalog. Docker Desktop must be running. To refresh the export in PowerShell from the backend root, run the following commands. The admission tests also emit the four JSON example sets in the integration test output directory when ELEVEN_EXPORT is enabled.

```powershell
dotnet build --no-restore
dotnet build --no-restore -c Release
dotnet test tests/Eleven.Domain.Tests -c Release --no-build
dotnet test tests/Eleven.Application.Tests -c Release --no-build
dotnet test tests/Eleven.Api.IntegrationTests --no-restore
dotnet ef migrations has-pending-model-changes --project src/Eleven.Infrastructure --startup-project src/Eleven.Api --no-build
$env:ELEVEN_EXPORT = '1'
dotnet test tests/Eleven.Api.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~AdmissionsTests|FullyQualifiedName~AdminDiscountsIntegrationTests|FullyQualifiedName~AdminPaymentsIntegrationTests|FullyQualifiedName~EnrollmentCreationIntegrationTests"
if ($LASTEXITCODE -eq 0) {
    Copy-Item -LiteralPath tests/Eleven.Api.IntegrationTests/bin/Release/net10.0/openapi-updated.json -Destination docs/openapi-updated.json
}
Remove-Item Env:ELEVEN_EXPORT
```

## HTTP examples

Each expandable section shows complete exchanges in order. The body field is null for GET. The responses are JSON as received. Authorization headers are intentionally omitted. All identities and dates come from isolated fixtures. A replay repeats the original success.

### 1. Create and manage ELEVEN20

The example limits usage to one so approval consumes the last available use. The form can set globalLimit to 100 while retaining perStudentLimit 1. The second create checks normalization, and a second edit demonstrates stale-version handling.

<details>
<summary>POST /api/v1/admin/pricing/discounts → 201</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/pricing/discounts",
  "body": {
    "code": " eleven20 ",
    "name": "20% off the selected course",
    "type": 1,
    "value": 20,
    "scope": 2,
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "globalLimit": 1,
    "perStudentLimit": 1,
    "maxDiscountAmount": 300,
    "isActive": true,
    "stacking": 1
  },
  "status": 201,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "20% off the selected course",
    "type": 1,
    "value": 20,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": true,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": null,
    "perStudentLimit": 1,
    "maxDiscountAmount": 300,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACE8=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/pricing/discounts → 409</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/pricing/discounts",
  "body": {
    "code": "ELEVEN20",
    "name": "Collision",
    "type": 1,
    "value": 10
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Discount.CodeConflict",
    "status": 409,
    "detail": "This code already exists.",
    "traceId": "00-ba15ca99d822e4df1b029afe98d06960-63b321400d243da3-00"
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a",
  "body": null,
  "status": 200,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "20% off the selected course",
    "type": 1,
    "value": 20.0,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": true,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": null,
    "perStudentLimit": 1,
    "maxDiscountAmount": 300.0,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACE8=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a",
  "body": {
    "version": "AAAAAAAACE8=",
    "name": "Updated offer"
  },
  "status": 200,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "Updated offer",
    "type": 1,
    "value": 20.0,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": true,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "perStudentLimit": 1,
    "maxDiscountAmount": 300.0,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACFA=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a → 409</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a",
  "body": {
    "version": "AAAAAAAACE8=",
    "name": "Updated offer"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Discount.Stale",
    "status": 409,
    "detail": "Reload the latest discount version.",
    "traceId": "00-ecb47ce92ad1907aec6be0328f71f23c-4087f65d265b8e75-00"
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status",
  "body": {
    "version": "AAAAAAAACFA=",
    "isActive": false
  },
  "status": 200,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "Updated offer",
    "type": 1,
    "value": 20.0,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": false,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "perStudentLimit": 1,
    "maxDiscountAmount": 300.0,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACFE=",
    "isAvailable": false,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status",
  "body": {
    "version": "AAAAAAAACFE=",
    "isActive": true
  },
  "status": 200,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "Updated offer",
    "type": 1,
    "value": 20.0,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": true,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "perStudentLimit": 1,
    "maxDiscountAmount": 300.0,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACFI=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts?available=true&amp;search=ELEVEN20 → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts?available=true&search=ELEVEN20",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "name": "Updated offer",
        "type": 1,
        "value": 20.0,
        "scope": 2,
        "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "globalLimit": 1,
        "usageCount": 0,
        "perUserLimit": 1,
        "startsAt": "2026-12-15T18:33:02.9626346+00:00",
        "endsAt": "2026-12-22T18:33:02.9626346+00:00",
        "isActive": true,
        "stacking": 1,
        "createdAt": "2026-12-15T18:33:14.9256782+00:00",
        "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
        "perStudentLimit": 1,
        "maxDiscountAmount": 300.0,
        "eligibleStudentIds": [
          "56cb3629-f2d0-4066-b559-80fabba19b6c"
        ],
        "courseIds": [
          "de4b0d24-e831-4700-a301-8995e442ba52"
        ],
        "cohortIds": null,
        "packageIds": null,
        "planIds": null,
        "version": "AAAAAAAACFI=",
        "isAvailable": true,
        "reserved": 0
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics",
  "body": null,
  "status": 200,
  "response": {
    "redeemed": 0,
    "reserved": 0,
    "remaining": 1,
    "uniqueStudents": 0,
    "periodRedemptions": 0,
    "discountGranted": 0,
    "netSales": 0,
    "refunds": 0,
    "currency": "EGP"
  }
}
```

</details>

### 2. Select, apply, remove, retry and submit

The Arabic preview uses a different student who is outside the audience. The original student then reapplies the code. A foreign detail request returns 404.

<details>
<summary>GET /api/v1/courses/de4b0d24-e831-4700-a301-8995e442ba52/available-cohorts → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/courses/de4b0d24-e831-4700-a301-8995e442ba52/available-cohorts",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "code": "abd421127f0d4b9696cc7fc577dd66ec",
        "startDate": "2026-12-15",
        "endDate": "2027-02-15",
        "location": "Online",
        "instructors": [],
        "schedule": [],
        "capacity": 1,
        "availableSeats": 1,
        "isFull": false,
        "canWaitlist": false,
        "isTrial": false
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>GET /api/v1/courses/de4b0d24-e831-4700-a301-8995e442ba52/pricing-plans → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/courses/de4b0d24-e831-4700-a301-8995e442ba52/pricing-plans",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "name": "Test",
        "type": 2,
        "price": 1000.0,
        "discountedPrice": null,
        "installmentsCount": 2,
        "installments": [
          500,
          500.0
        ],
        "currency": "EGP"
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e"
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
      "packageId": null,
      "couponCodes": [],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 0.0,
    "total": 1000.0,
    "currency": "EGP",
    "planType": 2,
    "applied": [],
    "installments": [
      500,
      500.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 500
      },
      {
        "sequence": 2,
        "dueDate": "2027-01-15",
        "amount": 500.0
      }
    ],
    "activationAmount": 500,
    "quoteReference": "C2254CE5596F84729EE0C75277DE2AD2FE57B53A3113A95F47B420B9FE03F09A",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ]
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
      "packageId": null,
      "couponCodes": [
        "ELEVEN20"
      ],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 200.0,
    "total": 800.0,
    "currency": "EGP",
    "planType": 2,
    "applied": [
      {
        "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "type": 1,
        "value": 20.0,
        "amountOff": 200.0,
        "allocations": {
          "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
        }
      }
    ],
    "installments": [
      400,
      400.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 400
      },
      {
        "sequence": 2,
        "dueDate": "2027-01-15",
        "amount": 400.0
      }
    ],
    "activationAmount": 400,
    "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e"
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
      "packageId": null,
      "couponCodes": [],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 0.0,
    "total": 1000.0,
    "currency": "EGP",
    "planType": 2,
    "applied": [],
    "installments": [
      500,
      500.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 500
      },
      {
        "sequence": 2,
        "dueDate": "2027-01-15",
        "amount": 500.0
      }
    ],
    "activationAmount": 500,
    "quoteReference": "C2254CE5596F84729EE0C75277DE2AD2FE57B53A3113A95F47B420B9FE03F09A",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview?lang=ar → 400</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview?lang=ar",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ]
  },
  "status": 400,
  "response": {
    "title": "Coupon.Ineligible",
    "status": 400,
    "detail": "هذا الرمز غير متاح.",
    "errors": {
      "couponCodes": [
        "هذا الرمز غير متاح."
      ]
    }
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ]
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
      "packageId": null,
      "couponCodes": [
        "ELEVEN20"
      ],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 200.0,
    "total": 800.0,
    "currency": "EGP",
    "planType": 2,
    "applied": [
      {
        "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "type": 1,
        "value": 20.0,
        "amountOff": 200.0,
        "allocations": {
          "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
        }
      }
    ],
    "installments": [
      400,
      400.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 400
      },
      {
        "sequence": 2,
        "dueDate": "2027-01-15",
        "amount": 400.0
      }
    ],
    "activationAmount": 400,
    "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ],
    "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
    "studentNotes": "Morning group",
    "joinWaitlistIfFull": false,
    "clientRequestId": "7b73f7778c2047639ca3fb003f548aa6"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
      "requestNumber": "EA-10006",
      "status": 0,
      "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 800.0
    },
    "quote": {
      "selection": {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
        "packageId": null,
        "couponCodes": [
          "ELEVEN20"
        ],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 200.0,
      "total": 800.0,
      "currency": "EGP",
      "planType": 2,
      "applied": [
        {
          "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
          "code": "ELEVEN20",
          "type": 1,
          "value": 20.0,
          "amountOff": 200.0,
          "allocations": {
            "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
          }
        }
      ],
      "installments": [
        400,
        400.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 400
        },
        {
          "sequence": 2,
          "dueDate": "2027-01-15",
          "amount": 400.0
        }
      ],
      "activationAmount": 400,
      "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "code": "abd421127f0d4b9696cc7fc577dd66ec",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": "Morning group",
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACFM="
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ],
    "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
    "studentNotes": "Morning group",
    "joinWaitlistIfFull": false,
    "clientRequestId": "7b73f7778c2047639ca3fb003f548aa6"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
      "requestNumber": "EA-10006",
      "status": 0,
      "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 800.0
    },
    "quote": {
      "selection": {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
        "packageId": null,
        "couponCodes": [
          "ELEVEN20"
        ],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 200.0,
      "total": 800.0,
      "currency": "EGP",
      "planType": 2,
      "applied": [
        {
          "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
          "code": "ELEVEN20",
          "type": 1,
          "value": 20.0,
          "amountOff": 200.0,
          "allocations": {
            "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
          }
        }
      ],
      "installments": [
        400,
        400.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 400
        },
        {
          "sequence": 2,
          "dueDate": "2027-01-15",
          "amount": 400.0
        }
      ],
      "activationAmount": 400,
      "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "code": "abd421127f0d4b9696cc7fc577dd66ec",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": "Morning group",
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACFM="
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 409</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
    "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
    "couponCodes": [
      "ELEVEN20"
    ],
    "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
    "clientRequestId": "30403ad922484e56bf857cdaf861b338"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Admission.Duplicate",
    "status": 409,
    "detail": "There is already an open request for this cohort.",
    "traceId": "00-e681db3397c34af4f202d698ef267d1c-a84376bcdbb0d9c3-00"
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f → 404</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f",
  "body": null,
  "status": 404,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
    "title": "Admission.NotFound",
    "status": 404,
    "detail": "Request not found.",
    "traceId": "00-ce9d5c8d5175ff8b7542f16ae82f2994-2898698d00db37cf-00"
  }
}
```

</details>

### 3. Approve the last seat and convert two cash receipts

Approving reserves one seat and one use. Disabling after approval leaves the hold intact. Two receipts reach the first installment. A later payment and a refund show the accounting effect.

<details>
<summary>GET /api/v1/admin/enrollment-requests?promoCode=ELEVEN20 → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/enrollment-requests?promoCode=ELEVEN20",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "request": {
          "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
          "requestNumber": "EA-10006",
          "status": 0,
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "kind": 0,
          "createdAt": "2026-12-15T18:33:02.9626346+00:00",
          "deadline": null,
          "needsConfirmation": false,
          "total": 800.0
        },
        "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "studentName": "Test Student",
        "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
        "waitlistPosition": null
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/approve",
  "body": {
    "clientRequestId": "df35fe1692574ea8b371ec05891934fa",
    "adminNotes": "Internal"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "requestNumber": "EA-10006",
        "status": 1,
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 800.0
      },
      "quote": {
        "selection": {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
          "packageId": null,
          "couponCodes": [
            "ELEVEN20"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 200.0,
        "total": 800.0,
        "currency": "EGP",
        "planType": 2,
        "applied": [
          {
            "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
            "code": "ELEVEN20",
            "type": 1,
            "value": 20.0,
            "amountOff": 200.0,
            "allocations": {
              "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
            }
          }
        ],
        "installments": [
          400,
          400.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 400
          },
          {
            "sequence": 2,
            "dueDate": "2027-01-15",
            "amount": 400.0
          }
        ],
        "activationAmount": 400,
        "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "code": "abd421127f0d4b9696cc7fc577dd66ec",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": "Morning group",
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 400,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACFQ="
    },
    "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
    "studentName": "Test Student",
    "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
    "adminNotes": "Internal",
    "reviewerId": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": "Internal"
      }
    ],
    "uses": [
      {
        "discountId": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "status": 1,
        "savings": 200.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": []
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/approve",
  "body": {
    "clientRequestId": "df35fe1692574ea8b371ec05891934fa",
    "adminNotes": "Internal"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "requestNumber": "EA-10006",
        "status": 1,
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 800.0
      },
      "quote": {
        "selection": {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
          "packageId": null,
          "couponCodes": [
            "ELEVEN20"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 200.0,
        "total": 800.0,
        "currency": "EGP",
        "planType": 2,
        "applied": [
          {
            "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
            "code": "ELEVEN20",
            "type": 1,
            "value": 20.0,
            "amountOff": 200.0,
            "allocations": {
              "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
            }
          }
        ],
        "installments": [
          400,
          400.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 400
          },
          {
            "sequence": 2,
            "dueDate": "2027-01-15",
            "amount": 400.0
          }
        ],
        "activationAmount": 400,
        "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "code": "abd421127f0d4b9696cc7fc577dd66ec",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": "Morning group",
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 400,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACFQ="
    },
    "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
    "studentName": "Test Student",
    "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
    "adminNotes": "Internal",
    "reviewerId": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": "Internal"
      }
    ],
    "uses": [
      {
        "discountId": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "status": 1,
        "savings": 200.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": []
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics",
  "body": null,
  "status": 200,
  "response": {
    "redeemed": 0,
    "reserved": 1,
    "remaining": 0,
    "uniqueStudents": 0,
    "periodRedemptions": 0,
    "discountGranted": 0,
    "netSales": 0,
    "refunds": 0,
    "currency": "EGP"
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/status",
  "body": {
    "version": "AAAAAAAACFI=",
    "isActive": false
  },
  "status": 200,
  "response": {
    "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
    "code": "ELEVEN20",
    "name": "Updated offer",
    "type": 1,
    "value": 20.0,
    "scope": 2,
    "scopeEntityId": "de4b0d24-e831-4700-a301-8995e442ba52",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": 1,
    "startsAt": "2026-12-15T18:33:02.9626346+00:00",
    "endsAt": "2026-12-22T18:33:02.9626346+00:00",
    "isActive": false,
    "stacking": 1,
    "createdAt": "2026-12-15T18:33:14.9256782+00:00",
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "perStudentLimit": 1,
    "maxDiscountAmount": 300.0,
    "eligibleStudentIds": [
      "56cb3629-f2d0-4066-b559-80fabba19b6c"
    ],
    "courseIds": [
      "de4b0d24-e831-4700-a301-8995e442ba52"
    ],
    "cohortIds": null,
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACFU=",
    "isAvailable": false,
    "reserved": 1
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f",
  "body": null,
  "status": 200,
  "response": {
    "request": {
      "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
      "requestNumber": "EA-10006",
      "status": 1,
      "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": "2026-12-17T18:33:02.9626346+00:00",
      "needsConfirmation": false,
      "total": 800.0
    },
    "quote": {
      "selection": {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
        "packageId": null,
        "couponCodes": [
          "ELEVEN20"
        ],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 200.0,
      "total": 800.0,
      "currency": "EGP",
      "planType": 2,
      "applied": [
        {
          "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
          "code": "ELEVEN20",
          "type": 1,
          "value": 20.0,
          "amountOff": 200.0,
          "allocations": {
            "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
          }
        }
      ],
      "installments": [
        400,
        400.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 400
        },
        {
          "sequence": 2,
          "dueDate": "2027-01-15",
          "amount": 400.0
        }
      ],
      "activationAmount": 400,
      "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "code": "abd421127f0d4b9696cc7fc577dd66ec",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": "Morning group",
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
    "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
    "cancelledAt": null,
    "received": 0,
    "amountDue": 400,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": false,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 1,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACFQ="
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/cohorts/5c16be23-9fdb-4c44-831d-0dc9891fe88c/sessions → 403</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/cohorts/5c16be23-9fdb-4c44-831d-0dc9891fe88c/sessions",
  "body": null,
  "status": 403,
  "response": {
    "type": "https://httpstatuses.com/403",
    "title": "Access.NotEnrolled",
    "status": 403,
    "detail": "Student is not enrolled in this cohort.",
    "traceId": "00-6cc8d46f49b9bf135dd3e66e4a5ac64a-cc03ed6939d8248e-00"
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments",
  "body": {
    "amount": 100,
    "clientRequestId": "b0d83474968d4d329d908c2604d724dd"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "requestNumber": "EA-10006",
        "status": 1,
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 800.0
      },
      "quote": {
        "selection": {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
          "packageId": null,
          "couponCodes": [
            "ELEVEN20"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 200.0,
        "total": 800.0,
        "currency": "EGP",
        "planType": 2,
        "applied": [
          {
            "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
            "code": "ELEVEN20",
            "type": 1,
            "value": 20.0,
            "amountOff": 200.0,
            "allocations": {
              "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
            }
          }
        ],
        "installments": [
          400,
          400.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 400
          },
          {
            "sequence": 2,
            "dueDate": "2027-01-15",
            "amount": 400.0
          }
        ],
        "activationAmount": 400,
        "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "code": "abd421127f0d4b9696cc7fc577dd66ec",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": "Morning group",
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 100,
      "amountDue": 300,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACFQ="
    },
    "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
    "studentName": "Test Student",
    "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
    "adminNotes": "Internal",
    "reviewerId": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": "Internal"
      }
    ],
    "uses": [
      {
        "discountId": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "status": 1,
        "savings": 200.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "0ff9f0fc-42b9-41aa-6e55-08df5ad9e315",
        "amount": 100,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "notes": null,
        "paymentId": null,
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments",
  "body": {
    "amount": 300,
    "clientRequestId": "2196bc02981045389278122287c76810"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "requestNumber": "EA-10006",
        "status": 6,
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 800.0
      },
      "quote": {
        "selection": {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
          "packageId": null,
          "couponCodes": [
            "ELEVEN20"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 200.0,
        "total": 800.0,
        "currency": "EGP",
        "planType": 2,
        "applied": [
          {
            "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
            "code": "ELEVEN20",
            "type": 1,
            "value": 20.0,
            "amountOff": 200.0,
            "allocations": {
              "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
            }
          }
        ],
        "installments": [
          400,
          400.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 400
          },
          {
            "sequence": 2,
            "dueDate": "2027-01-15",
            "amount": 400.0
          }
        ],
        "activationAmount": 400,
        "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "code": "abd421127f0d4b9696cc7fc577dd66ec",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2"
        }
      ],
      "studentNotes": "Morning group",
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 400.0,
      "amountDue": 400.0,
      "returnDue": 0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACFY="
    },
    "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
    "studentName": "Test Student",
    "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
    "adminNotes": "Internal",
    "reviewerId": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": "Internal"
      },
      {
        "event": {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "status": 0,
        "savings": 200.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "0ff9f0fc-42b9-41aa-6e55-08df5ad9e315",
        "amount": 100.0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "notes": null,
        "paymentId": "cda07635-4c86-4c66-b2fa-ba42f8ff60b0",
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      },
      {
        "id": "9e81ed76-329a-4ede-6e56-08df5ad9e315",
        "amount": 300,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "notes": null,
        "paymentId": "7f90e08e-2ea9-4d68-bf5e-4fefafb717a5",
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments",
  "body": {
    "amount": 300,
    "clientRequestId": "2196bc02981045389278122287c76810"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "requestNumber": "EA-10006",
        "status": 6,
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 800.0
      },
      "quote": {
        "selection": {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
          "packageId": null,
          "couponCodes": [
            "ELEVEN20"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 200.0,
        "total": 800.0,
        "currency": "EGP",
        "planType": 2,
        "applied": [
          {
            "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
            "code": "ELEVEN20",
            "type": 1,
            "value": 20.0,
            "amountOff": 200.0,
            "allocations": {
              "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
            }
          }
        ],
        "installments": [
          400,
          400.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 400
          },
          {
            "sequence": 2,
            "dueDate": "2027-01-15",
            "amount": 400.0
          }
        ],
        "activationAmount": 400,
        "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
          "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
          "code": "abd421127f0d4b9696cc7fc577dd66ec",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2"
        }
      ],
      "studentNotes": "Morning group",
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 400.0,
      "amountDue": 400.0,
      "returnDue": 0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACFY="
    },
    "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
    "studentName": "Test Student",
    "email": "96e87e15b7894ad6bc6176fb4374defc@example.test",
    "adminNotes": "Internal",
    "reviewerId": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": "Internal"
      },
      {
        "event": {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
        "code": "ELEVEN20",
        "status": 0,
        "savings": 200.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "0ff9f0fc-42b9-41aa-6e55-08df5ad9e315",
        "amount": 100.0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "notes": null,
        "paymentId": "cda07635-4c86-4c66-b2fa-ba42f8ff60b0",
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      },
      {
        "id": "9e81ed76-329a-4ede-6e56-08df5ad9e315",
        "amount": 300,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
        "notes": null,
        "paymentId": "7f90e08e-2ea9-4d68-bf5e-4fefafb717a5",
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments → 409</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f/payments",
  "body": {
    "amount": 301,
    "clientRequestId": "2196bc02981045389278122287c76810"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Admission.Idempotency",
    "status": 409,
    "detail": "This operation ID has already been used for different details.",
    "traceId": "00-a6263cfbc7883467c14794765ebca3dd-c23ee8aae6d69a42-00"
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/enrollment-requests/cfe4d707-2020-4b5d-9fa4-cea9e821670f",
  "body": null,
  "status": 200,
  "response": {
    "request": {
      "id": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
      "requestNumber": "EA-10006",
      "status": 6,
      "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
      "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": "2026-12-17T18:33:02.9626346+00:00",
      "needsConfirmation": false,
      "total": 800.0
    },
    "quote": {
      "selection": {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "planId": "f9fdb6ad-3aa4-49b0-9c34-e3e5f1c6b08e",
        "packageId": null,
        "couponCodes": [
          "ELEVEN20"
        ],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 200.0,
      "total": 800.0,
      "currency": "EGP",
      "planType": 2,
      "applied": [
        {
          "id": "cccd040b-11f9-4ca1-92f0-b14e500eea8a",
          "code": "ELEVEN20",
          "type": 1,
          "value": 20.0,
          "amountOff": 200.0,
          "allocations": {
            "5c16be23-9fdb-4c44-831d-0dc9891fe88c": 200.0
          }
        }
      ],
      "installments": [
        400,
        400.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 400
        },
        {
          "sequence": 2,
          "dueDate": "2027-01-15",
          "amount": 400.0
        }
      ],
      "activationAmount": 400,
      "quoteReference": "C309EB5A0A616BBDF7F80A98DE3E3CEDF0A1CE6B31BDE5402D7F85F6D6C57439",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "5c16be23-9fdb-4c44-831d-0dc9891fe88c",
        "courseId": "de4b0d24-e831-4700-a301-8995e442ba52",
        "code": "abd421127f0d4b9696cc7fc577dd66ec",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2"
      }
    ],
    "studentNotes": "Morning group",
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
    "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
    "cancelledAt": null,
    "received": 400.0,
    "amountDue": 400.0,
    "returnDue": 0,
    "canCancel": false,
    "canReconfirm": false,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 1,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 1,
        "status": 6,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACFY="
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/cohorts/5c16be23-9fdb-4c44-831d-0dc9891fe88c/sessions → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/cohorts/5c16be23-9fdb-4c44-831d-0dc9891fe88c/sessions",
  "body": null,
  "status": 200,
  "response": []
}
```

</details>

<details>
<summary>GET /api/v1/me/enrollments/b522ce0b-5f08-49d1-b743-be11882a19b2/installments → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/enrollments/b522ce0b-5f08-49d1-b743-be11882a19b2/installments",
  "body": null,
  "status": 200,
  "response": {
    "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2",
    "balance": {
      "totalAmount": 800.0,
      "paidAmount": 400.0,
      "outstanding": 400.0,
      "overdueAmount": 0,
      "overdueCount": 0
    },
    "installments": [
      {
        "id": "bf0f8f1e-9607-4b79-a59a-08df5ad9d10d",
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 400.0,
        "paidAmount": 400.0,
        "remaining": 0,
        "status": 1,
        "effectiveStatus": 1
      },
      {
        "id": "f3e58c47-5924-4d3a-a59b-08df5ad9d10d",
        "sequence": 2,
        "dueDate": "2027-01-15",
        "amount": 400.0,
        "paidAmount": 0.0,
        "remaining": 400.0,
        "status": 0,
        "effectiveStatus": 0
      }
    ]
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/notifications → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/notifications",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "e9fcbbf4-c02b-46b5-8a96-383773966306",
        "title": "طلب الالتحاق",
        "message": "تمت الموافقة على طلبك. راجع الطلب لمعرفة تفاصيل الدفع.",
        "type": 6,
        "relatedEntityId": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "isRead": false,
        "readAt": null,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00"
      },
      {
        "id": "2e87dd4c-dbad-4d0a-b21d-4a699e929730",
        "title": "طلب الالتحاق",
        "message": "تم إرسال طلبك.",
        "type": 6,
        "relatedEntityId": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "isRead": false,
        "readAt": null,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00"
      },
      {
        "id": "83c90a56-8ac3-4a3b-87eb-4bad1254fd73",
        "title": "طلب الالتحاق",
        "message": "تم تفعيل تسجيلك.",
        "type": 6,
        "relatedEntityId": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "isRead": false,
        "readAt": null,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00"
      }
    ],
    "page": 1,
    "pageSize": 20,
    "totalCount": 3,
    "totalPages": 1,
    "unreadCount": 3
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollments/b522ce0b-5f08-49d1-b743-be11882a19b2/payments → 201</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollments/b522ce0b-5f08-49d1-b743-be11882a19b2/payments",
  "body": {
    "amount": 400,
    "clientRequestId": "34b1f4113f294940a61a887d2a913d20"
  },
  "status": 201,
  "response": {
    "payment": {
      "id": "91b1e6c3-b025-4515-8bd6-ef146c7cc3b6",
      "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2",
      "amount": 400,
      "method": 0,
      "status": 0,
      "receivedAt": "2026-12-15T18:33:02.9626346+00:00",
      "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
      "notes": null,
      "clientRequestId": "34b1f4113f294940a61a887d2a913d20",
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "allocations": [
        {
          "id": "86eddfb6-c9ec-48be-b77c-f52faa32ed54",
          "installmentId": "f3e58c47-5924-4d3a-a59b-08df5ad9d10d",
          "amount": 400.0
        }
      ]
    },
    "balance": {
      "totalAmount": 800.0,
      "paidAmount": 800.0,
      "outstanding": 0,
      "overdueAmount": 0,
      "overdueCount": 0
    }
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/payments/cda07635-4c86-4c66-b2fa-ba42f8ff60b0/refund → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/payments/cda07635-4c86-4c66-b2fa-ba42f8ff60b0/refund",
  "body": {
    "reason": "Test refund"
  },
  "status": 200,
  "response": {
    "payment": {
      "id": "cda07635-4c86-4c66-b2fa-ba42f8ff60b0",
      "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2",
      "amount": 100.0,
      "method": 0,
      "status": 1,
      "receivedAt": "2026-12-15T18:33:02.9626346+00:00",
      "receivedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
      "notes": null,
      "clientRequestId": "b0d83474968d4d329d908c2604d724dd",
      "refundedAt": "2026-12-15T18:33:02.9626346+00:00",
      "refundedBy": "6076127c-97fd-4ebb-baf3-e364ffa6e72f",
      "refundReason": "Test refund",
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "allocations": [
        {
          "id": "7004b2fd-9288-4fd0-9494-a04d7684db3b",
          "installmentId": "bf0f8f1e-9607-4b79-a59a-08df5ad9d10d",
          "amount": 100.0
        }
      ]
    },
    "balance": {
      "totalAmount": 800.0,
      "paidAmount": 700.0,
      "outstanding": 100.0,
      "overdueAmount": 0,
      "overdueCount": 0
    }
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/statistics",
  "body": null,
  "status": 200,
  "response": {
    "redeemed": 1,
    "reserved": 0,
    "remaining": 0,
    "uniqueStudents": 1,
    "periodRedemptions": 1,
    "discountGranted": 200.0,
    "netSales": 700.0,
    "refunds": 100.0,
    "currency": "EGP"
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/redemptions → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/cccd040b-11f9-4ca1-92f0-b14e500eea8a/redemptions",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "8cf42ef4-b17b-4a10-7e24-08df5ad9d88d",
        "studentId": "56cb3629-f2d0-4066-b559-80fabba19b6c",
        "requestId": "cfe4d707-2020-4b5d-9fa4-cea9e821670f",
        "enrollmentId": "b522ce0b-5f08-49d1-b743-be11882a19b2",
        "status": 0,
        "code": "ELEVEN20",
        "savings": 200.0,
        "appliedAt": "2026-12-15T18:33:02.9626346+00:00",
        "redeemedAt": "2026-12-15T18:33:02.9626346+00:00",
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00",
        "releasedAt": null
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

### 4. Expire a hold and review the waiting list

One student pays only part of the required total. Another joins the waiting list. After the deadline the catalog immediately shows a seat. The worker then expires the request and flags cash for return. The cashier records the return and a reviewer approves the next student.

<details>
<summary>POST /api/v1/admin/pricing/discounts → 201</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/pricing/discounts",
  "body": {
    "code": "f062505fdf1b41eaa9632770eb527a05",
    "name": "Limited",
    "type": 2,
    "value": 100,
    "globalLimit": 1,
    "scope": 5,
    "cohortIds": [
      "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a"
    ]
  },
  "status": 201,
  "response": {
    "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
    "code": "F062505FDF1B41EAA9632770EB527A05",
    "name": "Limited",
    "type": 2,
    "value": 100,
    "scope": 5,
    "scopeEntityId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": null,
    "startsAt": null,
    "endsAt": null,
    "isActive": true,
    "stacking": 2,
    "createdAt": "2026-12-15T18:33:38.0524117+00:00",
    "updatedAt": null,
    "perStudentLimit": null,
    "maxDiscountAmount": null,
    "eligibleStudentIds": null,
    "courseIds": null,
    "cohortIds": [
      "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a"
    ],
    "packageIds": null,
    "planIds": null,
    "version": "AAAAAAAACK4=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
    "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
    "couponCodes": [
      "f062505fdf1b41eaa9632770eb527a05"
    ]
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
      "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
      "packageId": null,
      "couponCodes": [
        "F062505FDF1B41EAA9632770EB527A05"
      ],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 100.0,
    "total": 900.0,
    "currency": "EGP",
    "planType": 1,
    "applied": [
      {
        "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
        "code": "F062505FDF1B41EAA9632770EB527A05",
        "type": 2,
        "value": 100.0,
        "amountOff": 100.0,
        "allocations": {
          "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
        }
      }
    ],
    "installments": [
      900.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 900.0
      }
    ],
    "activationAmount": 900.0,
    "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
    "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
    "couponCodes": [
      "f062505fdf1b41eaa9632770eb527a05"
    ],
    "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
    "clientRequestId": "f59799e41e0d4d5eb58ede5147448a09",
    "joinWaitlistIfFull": false
  },
  "status": 200,
  "response": {
    "request": {
      "id": "e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
      "requestNumber": "EA-10015",
      "status": 0,
      "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
      "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 900.0
    },
    "quote": {
      "selection": {
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
        "packageId": null,
        "couponCodes": [
          "F062505FDF1B41EAA9632770EB527A05"
        ],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 100.0,
      "total": 900.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [
        {
          "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
          "code": "F062505FDF1B41EAA9632770EB527A05",
          "type": 2,
          "value": 100.0,
          "amountOff": 100.0,
          "allocations": {
            "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
          }
        }
      ],
      "installments": [
        900.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 900.0
        }
      ],
      "activationAmount": 900.0,
      "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "code": "174072a990294113ad2a91a6c2748072",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACK8="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/approve",
  "body": {
    "clientRequestId": "53dcb68fe5f64d7dac2cd48ced2ad4bf"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
        "requestNumber": "EA-10015",
        "status": 1,
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 900.0
      },
      "quote": {
        "selection": {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
          "packageId": null,
          "couponCodes": [
            "F062505FDF1B41EAA9632770EB527A05"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 100.0,
        "total": 900.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
            "code": "F062505FDF1B41EAA9632770EB527A05",
            "type": 2,
            "value": 100.0,
            "amountOff": 100.0,
            "allocations": {
              "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
            }
          }
        ],
        "installments": [
          900.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 900.0
          }
        ],
        "activationAmount": 900.0,
        "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "code": "174072a990294113ad2a91a6c2748072",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 900.0,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACLA="
    },
    "studentId": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
    "studentName": "Test Student",
    "email": "0a33e82f6c274d9f83a6b26aa4171b92@example.test",
    "adminNotes": null,
    "reviewerId": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
        "code": "F062505FDF1B41EAA9632770EB527A05",
        "status": 1,
        "savings": 100.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": []
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/payments → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/payments",
  "body": {
    "amount": 20,
    "clientRequestId": "d49f737db18e48c9a0767558e512d9b3"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
        "requestNumber": "EA-10015",
        "status": 1,
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 900.0
      },
      "quote": {
        "selection": {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
          "packageId": null,
          "couponCodes": [
            "F062505FDF1B41EAA9632770EB527A05"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 100.0,
        "total": 900.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
            "code": "F062505FDF1B41EAA9632770EB527A05",
            "type": 2,
            "value": 100.0,
            "amountOff": 100.0,
            "allocations": {
              "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
            }
          }
        ],
        "installments": [
          900.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 900.0
          }
        ],
        "activationAmount": 900.0,
        "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "code": "174072a990294113ad2a91a6c2748072",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 20,
      "amountDue": 880.0,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACLA="
    },
    "studentId": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
    "studentName": "Test Student",
    "email": "0a33e82f6c274d9f83a6b26aa4171b92@example.test",
    "adminNotes": null,
    "reviewerId": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
        "code": "F062505FDF1B41EAA9632770EB527A05",
        "status": 1,
        "savings": 100.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "7df495a5-c277-4bac-6e5b-08df5ad9e315",
        "amount": 20,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "notes": null,
        "paymentId": null,
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
    "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
    "couponCodes": []
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
      "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
      "packageId": null,
      "couponCodes": [],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 0.0,
    "total": 1000.0,
    "currency": "EGP",
    "planType": 1,
    "applied": [],
    "installments": [
      1000.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 1000.0
      }
    ],
    "activationAmount": 1000.0,
    "quoteReference": "71F1D4F1960E64ECF13FD1DDB44A1940A6B6CCAF7945F0FEFABC9C382C8BDF1B",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
    "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
    "couponCodes": [],
    "quoteReference": "71F1D4F1960E64ECF13FD1DDB44A1940A6B6CCAF7945F0FEFABC9C382C8BDF1B",
    "clientRequestId": "3307c457aef94047ad94c4e06e49b1d0",
    "joinWaitlistIfFull": true
  },
  "status": 200,
  "response": {
    "request": {
      "id": "166e2ae2-072f-48f1-9762-0ab463516f69",
      "requestNumber": "EA-10016",
      "status": 3,
      "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
      "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 1000.0
    },
    "quote": {
      "selection": {
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
        "packageId": null,
        "couponCodes": [],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 0.0,
      "total": 1000.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [],
      "installments": [
        1000.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1000.0
        }
      ],
      "activationAmount": 1000.0,
      "quoteReference": "71F1D4F1960E64ECF13FD1DDB44A1940A6B6CCAF7945F0FEFABC9C382C8BDF1B",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "code": "174072a990294113ad2a91a6c2748072",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 3,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACLc="
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/enrollment-requests?status=3&amp;sort=fifo → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/enrollment-requests?status=3&sort=fifo",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "request": {
          "id": "166e2ae2-072f-48f1-9762-0ab463516f69",
          "requestNumber": "EA-10016",
          "status": 3,
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "kind": 0,
          "createdAt": "2026-12-15T18:33:02.9626346+00:00",
          "deadline": null,
          "needsConfirmation": false,
          "total": 1000.0
        },
        "studentId": "0c7a9600-46ca-48b6-ae4d-15256ba4398c",
        "studentName": "Test Student",
        "email": "9a79394b0e4b4ec796b6afe8484b2faa@example.test",
        "waitlistPosition": 1
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>GET /api/v1/courses/780fc4d1-70ce-46a0-bae4-7fda1788c9bb/available-cohorts → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/courses/780fc4d1-70ce-46a0-bae4-7fda1788c9bb/available-cohorts",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "code": "174072a990294113ad2a91a6c2748072",
        "startDate": "2026-12-15",
        "endDate": "2027-02-15",
        "location": "Online",
        "instructors": [],
        "schedule": [],
        "capacity": 1,
        "availableSeats": 1,
        "isFull": false,
        "canWaitlist": false,
        "isTrial": false
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/payments → 409</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/payments",
  "body": {
    "amount": 880,
    "clientRequestId": "18f30f8c72cb4accafe164051c51b51b"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Admission.Expired",
    "status": 409,
    "detail": "The payment deadline has passed.",
    "traceId": "00-1681fc95768a356abc8a5cad3256f1f1-d13b5ef78733e12a-00"
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2 → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
  "body": null,
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
        "requestNumber": "EA-10015",
        "status": 5,
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 900.0
      },
      "quote": {
        "selection": {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
          "packageId": null,
          "couponCodes": [
            "F062505FDF1B41EAA9632770EB527A05"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 100.0,
        "total": 900.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
            "code": "F062505FDF1B41EAA9632770EB527A05",
            "type": 2,
            "value": 100.0,
            "amountOff": 100.0,
            "allocations": {
              "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
            }
          }
        ],
        "installments": [
          900.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 900.0
          }
        ],
        "activationAmount": 900.0,
        "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "code": "174072a990294113ad2a91a6c2748072",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-17T19:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 20.0,
      "amountDue": 0,
      "returnDue": 20.0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 5,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACLk="
    },
    "studentId": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
    "studentName": "Test Student",
    "email": "0a33e82f6c274d9f83a6b26aa4171b92@example.test",
    "adminNotes": null,
    "reviewerId": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 1,
          "status": 5,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        },
        "actor": null,
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
        "code": "F062505FDF1B41EAA9632770EB527A05",
        "status": 2,
        "savings": 100.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "7df495a5-c277-4bac-6e5b-08df5ad9e315",
        "amount": 20.0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "notes": null,
        "paymentId": null,
        "returnDue": true,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/cash-return → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2/cash-return",
  "body": {
    "clientRequestId": "51741e28e54e4843a7d302eda7f93ed5"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "e5c6a9ca-9927-48b6-9d7f-41ff55a8d9d2",
        "requestNumber": "EA-10015",
        "status": 5,
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 900.0
      },
      "quote": {
        "selection": {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
          "packageId": null,
          "couponCodes": [
            "F062505FDF1B41EAA9632770EB527A05"
          ],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 100.0,
        "total": 900.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
            "code": "F062505FDF1B41EAA9632770EB527A05",
            "type": 2,
            "value": 100.0,
            "amountOff": 100.0,
            "allocations": {
              "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a": 100.0
            }
          }
        ],
        "installments": [
          900.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 900.0
          }
        ],
        "activationAmount": 900.0,
        "quoteReference": "4D7A84ACFFFB775E2581783BB58FF7CC58EE704558B40EC61761CA94CB02D819",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "code": "174072a990294113ad2a91a6c2748072",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-17T19:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 0,
      "returnDue": 0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 5,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACLk="
    },
    "studentId": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
    "studentName": "Test Student",
    "email": "0a33e82f6c274d9f83a6b26aa4171b92@example.test",
    "adminNotes": null,
    "reviewerId": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "00aa9b89-3adc-4626-b043-2ef5f625e8ab",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 1,
          "status": 5,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        },
        "actor": null,
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "c59c5dea-4a82-446f-b274-a3e36e546fc8",
        "code": "F062505FDF1B41EAA9632770EB527A05",
        "status": 2,
        "savings": 100.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "7df495a5-c277-4bac-6e5b-08df5ad9e315",
        "amount": 20.0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "notes": null,
        "paymentId": null,
        "returnDue": false,
        "returnedAt": "2026-12-17T19:33:02.9626346+00:00",
        "returnedBy": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d"
      }
    ]
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/c59c5dea-4a82-446f-b274-a3e36e546fc8/statistics → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/c59c5dea-4a82-446f-b274-a3e36e546fc8/statistics",
  "body": null,
  "status": 200,
  "response": {
    "redeemed": 0,
    "reserved": 0,
    "remaining": 1,
    "uniqueStudents": 0,
    "periodRedemptions": 0,
    "discountGranted": 0,
    "netSales": 0,
    "refunds": 0,
    "currency": "EGP"
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/166e2ae2-072f-48f1-9762-0ab463516f69/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/166e2ae2-072f-48f1-9762-0ab463516f69/approve",
  "body": {
    "clientRequestId": "9c2f3fd0817a4b26931ed02907bed9f3"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "166e2ae2-072f-48f1-9762-0ab463516f69",
        "requestNumber": "EA-10016",
        "status": 1,
        "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
        "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-19T19:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 1000.0
      },
      "quote": {
        "selection": {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "planId": "6e5c4827-ef7d-44b4-961a-24ead56f50f5",
          "packageId": null,
          "couponCodes": [],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1000.0,
        "subtotal": 1000.0,
        "discountTotal": 0.0,
        "total": 1000.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [],
        "installments": [
          1000.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 1000.0
          }
        ],
        "activationAmount": 1000.0,
        "quoteReference": "71F1D4F1960E64ECF13FD1DDB44A1940A6B6CCAF7945F0FEFABC9C382C8BDF1B",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "d35a26b5-1fc6-404f-b7e6-84cf49a1cf2a",
          "courseId": "780fc4d1-70ce-46a0-bae4-7fda1788c9bb",
          "code": "174072a990294113ad2a91a6c2748072",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-17T19:33:02.9626346+00:00",
      "reviewedAt": "2026-12-17T19:33:02.9626346+00:00",
      "approvedAt": "2026-12-17T19:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 1000.0,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": 0,
          "status": 3,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 3,
          "status": 1,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACLo="
    },
    "studentId": "0c7a9600-46ca-48b6-ae4d-15256ba4398c",
    "studentName": "Test Student",
    "email": "9a79394b0e4b4ec796b6afe8484b2faa@example.test",
    "adminNotes": null,
    "reviewerId": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": 0,
          "status": 3,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "0c7a9600-46ca-48b6-ae4d-15256ba4398c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "0c7a9600-46ca-48b6-ae4d-15256ba4398c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 3,
          "status": 1,
          "at": "2026-12-17T19:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2a59cf7e-d23c-4dac-b3c5-ef498025d81d",
        "adminNotes": null
      }
    ],
    "uses": [],
    "receipts": []
  }
}
```

</details>

### 5. Refresh the price and reconfirm

The plan price changes between submission and review. The student previews and accepts the revised terms, then later cancels the approval.

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
    "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
    "couponCodes": []
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
      "packageId": null,
      "couponCodes": [],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1000.0,
    "subtotal": 1000.0,
    "discountTotal": 0.0,
    "total": 1000.0,
    "currency": "EGP",
    "planType": 1,
    "applied": [],
    "installments": [
      1000.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 1000.0
      }
    ],
    "activationAmount": 1000.0,
    "quoteReference": "FB99FCC4381926F094DFC307250AF37878FA724857AD0C82C6CF05549B6F093C",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
    "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
    "couponCodes": [],
    "quoteReference": "FB99FCC4381926F094DFC307250AF37878FA724857AD0C82C6CF05549B6F093C",
    "clientRequestId": "506a25307d614d6ca1ad9d2ee6ece261",
    "joinWaitlistIfFull": false
  },
  "status": 200,
  "response": {
    "request": {
      "id": "3fb79307-90ad-48a8-9c39-8fbe7429be4a",
      "requestNumber": "EA-10010",
      "status": 0,
      "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 1000.0
    },
    "quote": {
      "selection": {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
        "packageId": null,
        "couponCodes": [],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 0.0,
      "total": 1000.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [],
      "installments": [
        1000.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1000.0
        }
      ],
      "activationAmount": 1000.0,
      "quoteReference": "FB99FCC4381926F094DFC307250AF37878FA724857AD0C82C6CF05549B6F093C",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "code": "e654ac92315a4a05bcbd97bfedc9964b",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACI4="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve → 409</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve",
  "body": {
    "clientRequestId": "94333b326c9641828ab1a4800b2847cd"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Admission.QuoteChanged",
    "status": 409,
    "detail": "Preview the current price and confirm it again.",
    "traceId": "00-741c9d8d73d51e5b0a9f4209c0b11990-b55a023c8257645f-00"
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a",
  "body": null,
  "status": 200,
  "response": {
    "request": {
      "id": "3fb79307-90ad-48a8-9c39-8fbe7429be4a",
      "requestNumber": "EA-10010",
      "status": 0,
      "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": true,
      "total": 1000.0
    },
    "quote": {
      "selection": {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
        "packageId": null,
        "couponCodes": [],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1000.0,
      "subtotal": 1000.0,
      "discountTotal": 0.0,
      "total": 1000.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [],
      "installments": [
        1000.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1000.0
        }
      ],
      "activationAmount": 1000.0,
      "quoteReference": "FB99FCC4381926F094DFC307250AF37878FA724857AD0C82C6CF05549B6F093C",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "code": "e654ac92315a4a05bcbd97bfedc9964b",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACI8="
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
    "planId": "eac28a26-2481-4a68-a602-8ab2f2905009"
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
      "packageId": null,
      "couponCodes": [],
      "additionalCohortIds": []
    },
    "kind": 0,
    "originalAmount": 1100.0,
    "subtotal": 1100.0,
    "discountTotal": 0.0,
    "total": 1100.0,
    "currency": "EGP",
    "planType": 1,
    "applied": [],
    "installments": [
      1100.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 1100.0
      }
    ],
    "activationAmount": 1100.0,
    "quoteReference": "05F80BC9352AFD68BF4711EB422AA0AE667774489A815E1EC572CE2E877FF13B",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/reconfirm → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/reconfirm",
  "body": {
    "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
    "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
    "quoteReference": "05F80BC9352AFD68BF4711EB422AA0AE667774489A815E1EC572CE2E877FF13B",
    "clientRequestId": "7e20b9bf95ea4dfd8959ffd62c0ad929"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "3fb79307-90ad-48a8-9c39-8fbe7429be4a",
      "requestNumber": "EA-10010",
      "status": 0,
      "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 1100.0
    },
    "quote": {
      "selection": {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
        "packageId": null,
        "couponCodes": [],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1100.0,
      "subtotal": 1100.0,
      "discountTotal": 0.0,
      "total": 1100.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [],
      "installments": [
        1100.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1100.0
        }
      ],
      "activationAmount": 1100.0,
      "quoteReference": "05F80BC9352AFD68BF4711EB422AA0AE667774489A815E1EC572CE2E877FF13B",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "code": "e654ac92315a4a05bcbd97bfedc9964b",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACJA="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve",
  "body": {
    "clientRequestId": "5b01b6252424489aa6b1784e7aa620c7"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "3fb79307-90ad-48a8-9c39-8fbe7429be4a",
        "requestNumber": "EA-10010",
        "status": 1,
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "kind": 0,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 1100.0
      },
      "quote": {
        "selection": {
          "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
          "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
          "packageId": null,
          "couponCodes": [],
          "additionalCohortIds": []
        },
        "kind": 0,
        "originalAmount": 1100.0,
        "subtotal": 1100.0,
        "discountTotal": 0.0,
        "total": 1100.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [],
        "installments": [
          1100.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 1100.0
          }
        ],
        "activationAmount": 1100.0,
        "quoteReference": "05F80BC9352AFD68BF4711EB422AA0AE667774489A815E1EC572CE2E877FF13B",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
          "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
          "code": "e654ac92315a4a05bcbd97bfedc9964b",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 1100.0,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACJE="
    },
    "studentId": "c748c1b6-2ac6-462a-a864-3be3776711e4",
    "studentName": "Test Student",
    "email": "1a88c7a31da148d6999cf4e78ad83137@example.test",
    "adminNotes": null,
    "reviewerId": "d1b25407-fb93-4d65-bd3d-76e7976f6875",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "c748c1b6-2ac6-462a-a864-3be3776711e4",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "c748c1b6-2ac6-462a-a864-3be3776711e4",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "d1b25407-fb93-4d65-bd3d-76e7976f6875",
        "adminNotes": null
      }
    ],
    "uses": [],
    "receipts": []
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/cancel → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/me/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/cancel",
  "body": {
    "clientRequestId": "2bf4a010c8894523a1df1e2086fde943"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "3fb79307-90ad-48a8-9c39-8fbe7429be4a",
      "requestNumber": "EA-10010",
      "status": 4,
      "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "kind": 0,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": "2026-12-17T18:33:02.9626346+00:00",
      "needsConfirmation": false,
      "total": 1100.0
    },
    "quote": {
      "selection": {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "planId": "eac28a26-2481-4a68-a602-8ab2f2905009",
        "packageId": null,
        "couponCodes": [],
        "additionalCohortIds": []
      },
      "kind": 0,
      "originalAmount": 1100.0,
      "subtotal": 1100.0,
      "discountTotal": 0.0,
      "total": 1100.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [],
      "installments": [
        1100.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1100.0
        }
      ],
      "activationAmount": 1100.0,
      "quoteReference": "05F80BC9352AFD68BF4711EB422AA0AE667774489A815E1EC572CE2E877FF13B",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "code": "e654ac92315a4a05bcbd97bfedc9964b",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
    "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
    "cancelledAt": "2026-12-15T18:33:02.9626346+00:00",
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": false,
    "canReconfirm": false,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 0,
        "status": 1,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      },
      {
        "previous": 1,
        "status": 4,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACJI="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve → 409</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/3fb79307-90ad-48a8-9c39-8fbe7429be4a/approve",
  "body": {
    "clientRequestId": "5852a45f54714659867fdaef36cab9a1"
  },
  "status": 409,
  "response": {
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
    "title": "Admission.Transition",
    "status": 409,
    "detail": "This action is unavailable in the current state.",
    "traceId": "00-e817157abdaa63149a31660a364fe5d6-6820185ed286575f-00"
  }
}
```

</details>

### 6. Book a dedicated trial cohort

After the previous hold is released, the administrator marks the empty cohort as trial-only. Approval activates the booking immediately.

<details>
<summary>PATCH /api/v1/admin/cohorts/307b3e5d-80b4-45d6-afde-8ab8db376558/trial → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/cohorts/307b3e5d-80b4-45d6-afde-8ab8db376558/trial",
  "body": {
    "isTrial": true
  },
  "status": 200,
  "response": {
    "isTrial": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
    "clientRequestId": "e0af0383dfea4f599ca921808cbd4536"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "53957734-9234-4777-8598-02f3cde19e31",
      "requestNumber": "EA-10011",
      "status": 0,
      "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
      "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
      "kind": 2,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 0
    },
    "quote": {
      "selection": {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "planId": null,
        "packageId": null,
        "couponCodes": null,
        "additionalCohortIds": null
      },
      "kind": 2,
      "originalAmount": 0,
      "subtotal": 0,
      "discountTotal": 0,
      "total": 0,
      "currency": "EGP",
      "planType": null,
      "applied": [],
      "installments": [],
      "schedule": [],
      "activationAmount": 0,
      "quoteReference": "C9AC95696C6B51EB1CB1FEC31FAAA49C0ED811C86DEDE24CA3993DABB8DA675F",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "code": "e654ac92315a4a05bcbd97bfedc9964b",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACJM="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/53957734-9234-4777-8598-02f3cde19e31/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/53957734-9234-4777-8598-02f3cde19e31/approve",
  "body": {
    "clientRequestId": "25782cd853ff47c08fc45d088574c16b"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "53957734-9234-4777-8598-02f3cde19e31",
        "requestNumber": "EA-10011",
        "status": 6,
        "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
        "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
        "kind": 2,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 0
      },
      "quote": {
        "selection": {
          "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
          "planId": null,
          "packageId": null,
          "couponCodes": null,
          "additionalCohortIds": null
        },
        "kind": 2,
        "originalAmount": 0,
        "subtotal": 0,
        "discountTotal": 0,
        "total": 0,
        "currency": "EGP",
        "planType": null,
        "applied": [],
        "installments": [],
        "schedule": [],
        "activationAmount": 0,
        "quoteReference": "C9AC95696C6B51EB1CB1FEC31FAAA49C0ED811C86DEDE24CA3993DABB8DA675F",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "307b3e5d-80b4-45d6-afde-8ab8db376558",
          "courseId": "35e45a66-8f14-4103-93ed-ecb843231bb3",
          "code": "e654ac92315a4a05bcbd97bfedc9964b",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": "0b7fdc5c-164a-42ed-a701-403ba1d4b4e2"
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0.0,
      "amountDue": 0.0,
      "returnDue": 0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACJU="
    },
    "studentId": "c748c1b6-2ac6-462a-a864-3be3776711e4",
    "studentName": "Test Student",
    "email": "1a88c7a31da148d6999cf4e78ad83137@example.test",
    "adminNotes": null,
    "reviewerId": "d1b25407-fb93-4d65-bd3d-76e7976f6875",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "c748c1b6-2ac6-462a-a864-3be3776711e4",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "d1b25407-fb93-4d65-bd3d-76e7976f6875",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "d1b25407-fb93-4d65-bd3d-76e7976f6875",
        "adminNotes": null
      }
    ],
    "uses": [],
    "receipts": []
  }
}
```

</details>

### 7. Purchase a two-course package

The incomplete selection fails. The complete purchase applies one 300 EGP cap and returns two linked enrollments.

<details>
<summary>POST /api/v1/admin/pricing/discounts → 201</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/pricing/discounts",
  "body": {
    "code": "f96fc3880e75415aa5960bd1dd70cbfb",
    "name": "Package",
    "type": 1,
    "value": 20,
    "scope": 4,
    "packageIds": [
      "a3e7bae3-35c0-4721-b013-f7ab9b63ad23"
    ],
    "maxDiscountAmount": 300,
    "globalLimit": 1
  },
  "status": 201,
  "response": {
    "id": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
    "code": "F96FC3880E75415AA5960BD1DD70CBFB",
    "name": "Package",
    "type": 1,
    "value": 20,
    "scope": 4,
    "scopeEntityId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
    "globalLimit": 1,
    "usageCount": 0,
    "perUserLimit": null,
    "startsAt": null,
    "endsAt": null,
    "isActive": true,
    "stacking": 2,
    "createdAt": "2026-12-15T18:33:19.3635225+00:00",
    "updatedAt": null,
    "perStudentLimit": null,
    "maxDiscountAmount": 300,
    "eligibleStudentIds": null,
    "courseIds": null,
    "cohortIds": null,
    "packageIds": [
      "a3e7bae3-35c0-4721-b013-f7ab9b63ad23"
    ],
    "planIds": null,
    "version": "AAAAAAAACGI=",
    "isAvailable": true,
    "reserved": 0
  }
}
```

</details>

<details>
<summary>GET /api/v1/packages → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/packages",
  "body": null,
  "status": 200,
  "response": {
    "items": [
      {
        "id": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
        "name": "1ef99d65287649e0878d5819394b4373",
        "description": "",
        "price": 2000.0,
        "currency": "EGP",
        "courseIds": [
          "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
          "42b79352-5e5f-4830-8041-faed1a381b66"
        ]
      }
    ],
    "page": 1,
    "pageSize": 10,
    "totalCount": 1,
    "totalPages": 1,
    "hasPreviousPage": false,
    "hasNextPage": false
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 400</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
    "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
    "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23"
  },
  "status": 400,
  "response": {
    "title": "Package.Mismatch",
    "status": 400,
    "detail": "Select one eligible cohort for every course in the package.",
    "errors": {
      "": [
        "Select one eligible cohort for every course in the package."
      ]
    }
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests/preview → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests/preview",
  "body": {
    "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
    "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
    "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
    "additionalCohortIds": [
      "f7b99011-5a1a-494f-bc69-8460265bd390"
    ],
    "couponCodes": [
      "f96fc3880e75415aa5960bd1dd70cbfb"
    ]
  },
  "status": 200,
  "response": {
    "selection": {
      "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
      "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
      "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
      "couponCodes": [
        "F96FC3880E75415AA5960BD1DD70CBFB"
      ],
      "additionalCohortIds": [
        "f7b99011-5a1a-494f-bc69-8460265bd390"
      ]
    },
    "kind": 1,
    "originalAmount": 2000.0,
    "subtotal": 2000.0,
    "discountTotal": 300.0,
    "total": 1700.0,
    "currency": "EGP",
    "planType": 1,
    "applied": [
      {
        "id": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
        "code": "F96FC3880E75415AA5960BD1DD70CBFB",
        "type": 1,
        "value": 20.0,
        "amountOff": 300.0,
        "allocations": {
          "46c4f853-fb64-406d-b52b-8e5b548f3422": 150.0,
          "f7b99011-5a1a-494f-bc69-8460265bd390": 150.0
        }
      }
    ],
    "installments": [
      1700.0
    ],
    "schedule": [
      {
        "sequence": 1,
        "dueDate": "2026-12-15",
        "amount": 1700.0
      }
    ],
    "activationAmount": 1700.0,
    "quoteReference": "7A0BD05E762E6C67FEDA9F4C6A8D37E7DA40AB7E7624DD813FFED42149D2B620",
    "recheckAtApproval": true
  }
}
```

</details>

<details>
<summary>POST /api/v1/me/enrollment-requests → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/me/enrollment-requests",
  "body": {
    "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
    "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
    "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
    "additionalCohortIds": [
      "f7b99011-5a1a-494f-bc69-8460265bd390"
    ],
    "couponCodes": [
      "f96fc3880e75415aa5960bd1dd70cbfb"
    ],
    "clientRequestId": "5937cfd9e6e94146a58143f863415ce8",
    "quoteReference": "7A0BD05E762E6C67FEDA9F4C6A8D37E7DA40AB7E7624DD813FFED42149D2B620"
  },
  "status": 200,
  "response": {
    "request": {
      "id": "7219299f-b351-4329-a0e8-8d59c78d69d6",
      "requestNumber": "EA-10007",
      "status": 0,
      "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
      "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
      "kind": 1,
      "createdAt": "2026-12-15T18:33:02.9626346+00:00",
      "deadline": null,
      "needsConfirmation": false,
      "total": 1700.0
    },
    "quote": {
      "selection": {
        "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
        "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
        "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
        "couponCodes": [
          "F96FC3880E75415AA5960BD1DD70CBFB"
        ],
        "additionalCohortIds": [
          "f7b99011-5a1a-494f-bc69-8460265bd390"
        ]
      },
      "kind": 1,
      "originalAmount": 2000.0,
      "subtotal": 2000.0,
      "discountTotal": 300.0,
      "total": 1700.0,
      "currency": "EGP",
      "planType": 1,
      "applied": [
        {
          "id": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
          "code": "F96FC3880E75415AA5960BD1DD70CBFB",
          "type": 1,
          "value": 20.0,
          "amountOff": 300.0,
          "allocations": {
            "46c4f853-fb64-406d-b52b-8e5b548f3422": 150.0,
            "f7b99011-5a1a-494f-bc69-8460265bd390": 150.0
          }
        }
      ],
      "installments": [
        1700.0
      ],
      "schedule": [
        {
          "sequence": 1,
          "dueDate": "2026-12-15",
          "amount": 1700.0
        }
      ],
      "activationAmount": 1700.0,
      "quoteReference": "7A0BD05E762E6C67FEDA9F4C6A8D37E7DA40AB7E7624DD813FFED42149D2B620",
      "recheckAtApproval": true
    },
    "seats": [
      {
        "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
        "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
        "code": "be6edfb5756b4ec9909185b9b5110190",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      },
      {
        "cohortId": "f7b99011-5a1a-494f-bc69-8460265bd390",
        "courseId": "42b79352-5e5f-4830-8041-faed1a381b66",
        "code": "859198a207c54ca7b149af0cad7e1019",
        "title": "Test Course",
        "instructors": [],
        "enrollmentId": null
      }
    ],
    "studentNotes": null,
    "reason": null,
    "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
    "reviewedAt": null,
    "approvedAt": null,
    "cancelledAt": null,
    "received": 0,
    "amountDue": 0,
    "returnDue": 0,
    "canCancel": true,
    "canReconfirm": true,
    "history": [
      {
        "previous": null,
        "status": 0,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "reason": null
      }
    ],
    "version": "AAAAAAAACGY="
  }
}
```

</details>

<details>
<summary>PATCH /api/v1/admin/enrollment-requests/7219299f-b351-4329-a0e8-8d59c78d69d6/approve → 200</summary>

```json
{
  "method": "PATCH",
  "path": "/api/v1/admin/enrollment-requests/7219299f-b351-4329-a0e8-8d59c78d69d6/approve",
  "body": {
    "clientRequestId": "207fab10469e40fba6d08bbbce0907cb"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "7219299f-b351-4329-a0e8-8d59c78d69d6",
        "requestNumber": "EA-10007",
        "status": 1,
        "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
        "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
        "kind": 1,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 1700.0
      },
      "quote": {
        "selection": {
          "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
          "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
          "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
          "couponCodes": [
            "F96FC3880E75415AA5960BD1DD70CBFB"
          ],
          "additionalCohortIds": [
            "f7b99011-5a1a-494f-bc69-8460265bd390"
          ]
        },
        "kind": 1,
        "originalAmount": 2000.0,
        "subtotal": 2000.0,
        "discountTotal": 300.0,
        "total": 1700.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
            "code": "F96FC3880E75415AA5960BD1DD70CBFB",
            "type": 1,
            "value": 20.0,
            "amountOff": 300.0,
            "allocations": {
              "46c4f853-fb64-406d-b52b-8e5b548f3422": 150.0,
              "f7b99011-5a1a-494f-bc69-8460265bd390": 150.0
            }
          }
        ],
        "installments": [
          1700.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 1700.0
          }
        ],
        "activationAmount": 1700.0,
        "quoteReference": "7A0BD05E762E6C67FEDA9F4C6A8D37E7DA40AB7E7624DD813FFED42149D2B620",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
          "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
          "code": "be6edfb5756b4ec9909185b9b5110190",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        },
        {
          "cohortId": "f7b99011-5a1a-494f-bc69-8460265bd390",
          "courseId": "42b79352-5e5f-4830-8041-faed1a381b66",
          "code": "859198a207c54ca7b149af0cad7e1019",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": null
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 0,
      "amountDue": 1700.0,
      "returnDue": 0,
      "canCancel": true,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACGc="
    },
    "studentId": "2099d6b5-37b2-426a-a9d8-cadb35bc642c",
    "studentName": "Test Student",
    "email": "a5552dc10f3f4c2c9875fc0ecf08e685@example.test",
    "adminNotes": null,
    "reviewerId": "acf254ce-47e5-4da7-9d53-299980bb83ea",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2099d6b5-37b2-426a-a9d8-cadb35bc642c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "acf254ce-47e5-4da7-9d53-299980bb83ea",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
        "code": "F96FC3880E75415AA5960BD1DD70CBFB",
        "status": 1,
        "savings": 300.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": []
  }
}
```

</details>

<details>
<summary>POST /api/v1/admin/enrollment-requests/7219299f-b351-4329-a0e8-8d59c78d69d6/payments → 200</summary>

```json
{
  "method": "POST",
  "path": "/api/v1/admin/enrollment-requests/7219299f-b351-4329-a0e8-8d59c78d69d6/payments",
  "body": {
    "amount": 1700,
    "clientRequestId": "f5ec132506d946b6bf378a5a38055b92"
  },
  "status": 200,
  "response": {
    "detail": {
      "request": {
        "id": "7219299f-b351-4329-a0e8-8d59c78d69d6",
        "requestNumber": "EA-10007",
        "status": 6,
        "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
        "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
        "kind": 1,
        "createdAt": "2026-12-15T18:33:02.9626346+00:00",
        "deadline": "2026-12-17T18:33:02.9626346+00:00",
        "needsConfirmation": false,
        "total": 1700.0
      },
      "quote": {
        "selection": {
          "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
          "planId": "60d6896d-4e6e-4c6c-829c-4498f55ae31e",
          "packageId": "a3e7bae3-35c0-4721-b013-f7ab9b63ad23",
          "couponCodes": [
            "F96FC3880E75415AA5960BD1DD70CBFB"
          ],
          "additionalCohortIds": [
            "f7b99011-5a1a-494f-bc69-8460265bd390"
          ]
        },
        "kind": 1,
        "originalAmount": 2000.0,
        "subtotal": 2000.0,
        "discountTotal": 300.0,
        "total": 1700.0,
        "currency": "EGP",
        "planType": 1,
        "applied": [
          {
            "id": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
            "code": "F96FC3880E75415AA5960BD1DD70CBFB",
            "type": 1,
            "value": 20.0,
            "amountOff": 300.0,
            "allocations": {
              "46c4f853-fb64-406d-b52b-8e5b548f3422": 150.0,
              "f7b99011-5a1a-494f-bc69-8460265bd390": 150.0
            }
          }
        ],
        "installments": [
          1700.0
        ],
        "schedule": [
          {
            "sequence": 1,
            "dueDate": "2026-12-15",
            "amount": 1700.0
          }
        ],
        "activationAmount": 1700.0,
        "quoteReference": "7A0BD05E762E6C67FEDA9F4C6A8D37E7DA40AB7E7624DD813FFED42149D2B620",
        "recheckAtApproval": true
      },
      "seats": [
        {
          "cohortId": "46c4f853-fb64-406d-b52b-8e5b548f3422",
          "courseId": "4f22d7f8-92de-4a07-ac92-d6b48660dcf2",
          "code": "be6edfb5756b4ec9909185b9b5110190",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": "776d6071-e7b6-4360-a50f-8dccf69b4943"
        },
        {
          "cohortId": "f7b99011-5a1a-494f-bc69-8460265bd390",
          "courseId": "42b79352-5e5f-4830-8041-faed1a381b66",
          "code": "859198a207c54ca7b149af0cad7e1019",
          "title": "Test Course",
          "instructors": [],
          "enrollmentId": "5001f0df-d528-46a0-990a-14174d2dc695"
        }
      ],
      "studentNotes": null,
      "reason": null,
      "updatedAt": "2026-12-15T18:33:02.9626346+00:00",
      "reviewedAt": "2026-12-15T18:33:02.9626346+00:00",
      "approvedAt": "2026-12-15T18:33:02.9626346+00:00",
      "cancelledAt": null,
      "received": 1700.0,
      "amountDue": 0.0,
      "returnDue": 0,
      "canCancel": false,
      "canReconfirm": false,
      "history": [
        {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        }
      ],
      "version": "AAAAAAAACGg="
    },
    "studentId": "2099d6b5-37b2-426a-a9d8-cadb35bc642c",
    "studentName": "Test Student",
    "email": "a5552dc10f3f4c2c9875fc0ecf08e685@example.test",
    "adminNotes": null,
    "reviewerId": "acf254ce-47e5-4da7-9d53-299980bb83ea",
    "waitlistPosition": null,
    "history": [
      {
        "event": {
          "previous": null,
          "status": 0,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "2099d6b5-37b2-426a-a9d8-cadb35bc642c",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 0,
          "status": 1,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "acf254ce-47e5-4da7-9d53-299980bb83ea",
        "adminNotes": null
      },
      {
        "event": {
          "previous": 1,
          "status": 6,
          "at": "2026-12-15T18:33:02.9626346+00:00",
          "reason": null
        },
        "actor": "acf254ce-47e5-4da7-9d53-299980bb83ea",
        "adminNotes": null
      }
    ],
    "uses": [
      {
        "discountId": "1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b",
        "code": "F96FC3880E75415AA5960BD1DD70CBFB",
        "status": 0,
        "savings": 300.0,
        "reservedUntil": "2026-12-17T18:33:02.9626346+00:00"
      }
    ],
    "receipts": [
      {
        "id": "fa4f859b-da0b-404d-6e57-08df5ad9e315",
        "amount": 1700,
        "at": "2026-12-15T18:33:02.9626346+00:00",
        "receivedBy": "acf254ce-47e5-4da7-9d53-299980bb83ea",
        "notes": null,
        "paymentId": "273435c0-0955-4207-888b-727635d2ae96",
        "returnDue": false,
        "returnedAt": null,
        "returnedBy": null
      }
    ]
  }
}
```

</details>

<details>
<summary>GET /api/v1/admin/pricing/discounts/1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b/statistics → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/admin/pricing/discounts/1ce494d1-2025-4e5a-9fc5-88fcf13f0b4b/statistics",
  "body": null,
  "status": 200,
  "response": {
    "redeemed": 1,
    "reserved": 0,
    "remaining": 0,
    "uniqueStudents": 1,
    "periodRedemptions": 1,
    "discountGranted": 300.0,
    "netSales": 1700.0,
    "refunds": 0.0,
    "currency": "EGP"
  }
}
```

</details>

<details>
<summary>GET /api/v1/me/cohorts/f7b99011-5a1a-494f-bc69-8460265bd390/sessions → 200</summary>

```json
{
  "method": "GET",
  "path": "/api/v1/me/cohorts/f7b99011-5a1a-494f-bc69-8460265bd390/sessions",
  "body": null,
  "status": 200,
  "response": []
}
```

</details>
