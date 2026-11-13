# M5 Rules (read once per task)
Also read docs/m4/RULES.md and docs/m3/RULES.md: follow their ONE-WAY WORKFLOW and CONVENTIONS exactly. M5 changes:
- Commit `feat(m5-tN): <title>`; handoff file is docs/m5/CONTEXT.md.
- Interfaces in Application; implementations in Infrastructure under namespace Eleven.Infrastructure.Catalog.Enrollments or Eleven.Infrastructure.Catalog.Payments (so AddCatalogServices() auto-registers them; the name is only for the scan). Domain rules live in Eleven.Domain/Enrollments and are PURE (no EF, DI, IO, clock, DB).
- Permissions: existing enrollments.* and payments.* codes (read=GET, write=POST/PATCH, refund=refund). Student endpoints: [Authorize] only; ownership comes from ICurrentUserService.UserId, never from the request. Another student's resource returns 404.
- TIME: never use DateTime.Now/UtcNow or DateTimeOffset.UtcNow; use IDateTimeProvider. Due dates are DateOnly. "Today" = UtcNow converted to the academy time zone (config Academy:TimeZone, default Africa/Cairo; fail at startup if not found).
- MONEY: decimal, Round2 (AwayFromZero), no negative balances.
- CONCURRENCY: enrollment creation is ONE transaction at IsolationLevel.Serializable (seat reservation via ICohortSeatService, discount redemption, enrollment + installments). Installment and Enrollment have RowVersion; map DbUpdateConcurrencyException to 409.
- DEFAULT BUSINESS RULES (if docs/03-domain-model.md defines otherwise, follow the docs and list the differences in your final reply):
 1. One enrollment = one student + one cohort + one pricing plan of that cohort's course (or cohort, per the M4 schema). Package enrollment is out of scope: if the docs require it, STOP and tell me.
 2. Schedule: Full = 1 installment; Monthly = N installments from the PriceBreakdown amounts. First due date = FirstDueDate (optional request field) or today; next ones monthly on the original day-of-month, clamped to month end.
 3. Payments: cash only, amount > 0, partial allowed. Optional target installment, otherwise FIFO by due date. No overpayment. Installment is Paid when PaidAmount == Amount. Waived installments are skipped. Rejected for Cancelled enrollments.
 4. Refund: full refund of one payment, once, reason required; reverses that payment's allocations.
 5. Status: Active<->Suspended; Active->Completed; Active/Suspended->Cancelled. Completed and Cancelled are terminal. Cancel releases the seat (ICohortSeatService) and turns every unpaid installment into Waived (PaidAmount kept). Discount redemptions are never released.
 6. Overdue is derived: an unpaid installment with DueDate < today is Overdue at read time; the daily job only persists it.
 7. Access: allowed iff status is Active or Completed AND no unpaid installment has (today - DueDate).Days > GraceDays (equal to GraceDays is still allowed). GraceDays = SiteSetting key `GraceDays` (int, seeded default 3).
 8. Discount usage limits count DiscountRedemption rows (global per discount, per student per discount) inside the Serializable transaction.
