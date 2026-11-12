# M4 – Pricing Engine & Discounts Documentation

This document describes the design, implementation, and operational semantics of the Eleven Academy Milestone 4 (M4) Pricing Engine, covering calculation rules, rounding, snapshot contracts, endpoints, and handoff notes for Milestone 5 (Enrollment & Payments).

---

## 1. Pure Pricing Calculation Architecture

All pricing calculation logic is implemented as a **pure, stateless domain service** in `Eleven.Domain/Pricing`:
- Zero dependencies on EF Core, databases, clocks, DI, or file systems.
- Time is explicitly passed in as `DateTimeOffset AsOf`.
- Located in: `Eleven.Domain.Pricing.PricingCalculationService`.

### 1.1 Calculation Rule Order

The engine executes in strict deterministic stages:

1. **Eligibility Evaluation (`DiscountEligibility.Evaluate`)**:
   Every candidate discount is evaluated in strict order (first failure wins):
   - `!IsActive` $\rightarrow$ `Inactive`
   - Has `Code` $\neq$ `null`:
     - If `couponCodes` is empty $\rightarrow$ `CouponRequired`
     - If no case-insensitive, trimmed match in `couponCodes` $\rightarrow$ `CodeMismatch`
     - *(Discounts with no code are automatic and bypass coupon validation)*
   - `StartsAt != null` and `asOf < StartsAt` $\rightarrow$ `NotStarted`
   - `EndsAt != null` and `asOf > EndsAt` $\rightarrow$ `Expired` *(validity window is inclusive at both ends)*
   - `GlobalLimit != null` and `usage.GlobalUsed >= GlobalLimit` $\rightarrow$ `GlobalLimitReached`
   - `PerUserLimit != null` and `usage.UserUsed >= PerUserLimit` $\rightarrow$ `UserLimitReached`

2. **Stacking Selection Strategy**:
   - If there are **no** eligible `Exclusive` discounts: select **all** eligible `Stackable` discounts.
   - If there are eligible `Exclusive` discounts:
     - Compute the discount of the best single `Exclusive` discount (largest `AmountOff` on `Subtotal`).
     - Compute the combined discount of all `Stackable` discounts applied together.
     - Choose whichever set yields the larger discount.
     - If amounts are tied, **prefer the stackable set**.
     - Any discount not chosen is added to `Rejected` with reason `NotStackable`.

3. **Discount Application Order**:
   - **Percentage discounts apply first**, ordered by `Value` descending, then by `Id` ascending. Each percentage is calculated against the running total and rounded to 2 decimals using `MoneyMath.Round2`.
   - **Fixed amount discounts apply second**, subtracting their value from the running total.
   - The total is floored at `0.00m` (price cannot be negative).
   - If a discount causes the running total to drop to 0, its `AmountOff` is capped so that:
     $$\sum \text{AmountOff} = \text{Subtotal} - \text{Total}$$

4. **Installment Calculation**:
   - `PricingPlanType.Full`: `Installments = [Total]`.
   - `PricingPlanType.Monthly`: `Installments = InstallmentSplitter.Split(Total, Plan.InstallmentsCount)`.

---

## 2. Rounding Policy & Currency

- **Currency**: `EGP` (Egyptian Pound).
- **Rounding Strategy**: `MidpointRounding.AwayFromZero` rounded to 2 decimal places (`MoneyMath.Round2`).
- **Installment Splitting Policy (`InstallmentSplitter.Split`)**:
  - Base installment amount = $\lfloor Total / count \times 100 \rfloor / 100$ (truncated/floored to 2 decimals).
  - Remainder = $Total - (base \times count)$.
  - The remainder is added into the **final installment**.
  - **Invariant**: The exact sum of elements in `Installments` strictly equals `Total`.

---

## 3. SnapshotPriceData Model (M5 Contract)

At enrollment time in M5, the pricing calculation must be frozen into an immutable JSON document stored in `Enrollment.SnapshotPriceData`.

### Record Definition
```csharp
namespace Eleven.Domain.Pricing;

public record SnapshotPriceData(
    int SchemaVersion,
    PricingPlanType PlanType,
    decimal Subtotal,
    IReadOnlyList<AppliedDiscount> AppliedDiscounts,
    decimal Total,
    IReadOnlyList<decimal> Installments,
    string Currency,
    DateTimeOffset CalculatedAt);
```

### JSON Serialization Example
```json
{
  "schemaVersion": 1,
  "planType": "Monthly",
  "subtotal": 1200.00,
  "appliedDiscounts": [
    {
      "id": "e4f8d682-1234-4b56-789a-0123456789ab",
      "code": "WINTER10",
      "type": "Percentage",
      "value": 10.00,
      "amountOff": 120.00
    },
    {
      "id": "f5a9e793-5678-4c67-89ab-0123456789cd",
      "code": null,
      "type": "FixedAmount",
      "value": 100.00,
      "amountOff": 100.00
    }
  ],
  "total": 980.00,
  "installments": [
    245.00,
    245.00,
    245.00,
    245.00
  ],
  "currency": "EGP",
  "calculatedAt": "2026-11-12T08:00:00+00:00"
}
```

---

## 4. Endpoints Reference

All administrative pricing endpoints require authentication and permissions under the `pricing.*` scope.

| Method | Endpoint | Permission | Description |
|---|---|---|---|
| `GET` | `/api/v1/admin/pricing/plans` | `pricing.read` | Paginated list of plans (filtered by `courseId`, `type`, `isActive`). |
| `GET` | `/api/v1/admin/pricing/plans/{id}` | `pricing.read` | Get plan details by ID. |
| `POST` | `/api/v1/admin/pricing/plans` | `pricing.write` | Create a pricing plan (Full: `installmentsCount=1`; Monthly: `installmentsCount=2..36`). |
| `PUT` | `/api/v1/admin/pricing/plans/{id}` | `pricing.write` | Update a pricing plan. |
| `DELETE` | `/api/v1/admin/pricing/plans/{id}` | `pricing.delete` | Soft-delete a pricing plan. |
| `GET` | `/api/v1/admin/pricing/packages` | `pricing.read` | Paginated list of packages (`isActive` filter). |
| `GET` | `/api/v1/admin/pricing/packages/{id}` | `pricing.read` | Get package with translations (`ar` required, `en` fallback). |
| `POST` | `/api/v1/admin/pricing/packages` | `pricing.write` | Create a package. |
| `PUT` | `/api/v1/admin/pricing/packages/{id}` | `pricing.write` | Update a package and translations. |
| `DELETE` | `/api/v1/admin/pricing/packages/{id}` | `pricing.delete` | Soft-delete a package (runs `IDeletionGuard<Package>`). |
| `GET` | `/api/v1/admin/pricing/packages/{id}/courses` | `pricing.read` | Get ordered courses bundled in the package. |
| `PUT` | `/api/v1/admin/pricing/packages/{id}/courses` | `pricing.write` | Replace courses in package atomically (min 1, no duplicates). |
| `GET` | `/api/v1/admin/pricing/discounts` | `pricing.read` | Paginated discounts (filtered by `isActive`, `type`, `code`). |
| `GET` | `/api/v1/admin/pricing/discounts/{id}` | `pricing.read` | Get discount by ID. |
| `POST` | `/api/v1/admin/pricing/discounts` | `pricing.write` | Create discount with uppercase code and limit validation. |
| `PUT` | `/api/v1/admin/pricing/discounts/{id}` | `pricing.write` | Update discount. |
| `DELETE` | `/api/v1/admin/pricing/discounts/{id}` | `pricing.delete` | Soft-delete discount. |
| `POST` | `/api/v1/admin/pricing/calculate` | `pricing.read` | Preview breakdown with candidates, validity, and usage checks. |

---

## 5. Notes for M5 (Enrollment & Cash Payments)

1. **Discount Usage Tracking & Concurrency**:
   - M4 provides in-memory and override-driven discount usage checking (`usage.GlobalUsed` and `usage.UserUsed`).
   - In M5, concurrent enrollments could cause race conditions exceeding `GlobalLimit` or `PerUserLimit`.
   - **Recommendation**: M5 must introduce a dedicated `DiscountRedemption` entity and table (recording `DiscountId`, `UserId`, `EnrollmentId`, `RedeemedAt`) accompanied by atomic increment checks or pessimistic row locking during enrollment finalization.

2. **Installment Due Date Schedule**:
   - The M4 preview calculation determines exact installment values (`Installments` array).
   - In M5, `Installment` entities will be persisted with:
     - `Amount`: taken directly from `Installments[i]`.
     - `DueDate`: computed starting from the enrollment date, incrementing monthly using the plan's `DueDayOfMonth` (or enrollment anniversary).
     - `Status`: initialized to `Pending`.

---

## 6. Deviations & Decisions Log

- **PricingPlan Target**: Per `docs/03-domain-model.md` and T4 schema, `PricingPlan` attaches directly to `Course` (`CourseId` FK). It does not attach to `Package`.
- **Deletion Guards**:
  - `CourseHasPricingPlansGuard`: blocks course deletion while active pricing plans exist (`Course.HasPricingPlans`).
  - `CourseInPackageGuard`: blocks course deletion while it belongs to an active package (`Course.InPackage`).
  - `PackageHasPlansGuard`: omitted because plans attach to courses, not packages.
- **Money Representation**: Uses SQL Server `decimal(18,2)` in Egyptian Pounds (EGP) with `MidpointRounding.AwayFromZero`, matching solution conventions (no separate `Money` value object type).
