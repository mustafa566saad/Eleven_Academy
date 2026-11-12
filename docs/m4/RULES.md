# M4 Rules (read once per task)
Follow the ONE-WAY WORKFLOW and CONVENTIONS in docs/m3/RULES.md exactly (read it too), with these M4 changes:
- The workflow commit message is `feat(m4-tN): <title>` and the handoff file is docs/m4/CONTEXT.md.
- Services go under Eleven.Infrastructure/Catalog/Pricing/ (namespace Eleven.Infrastructure.Catalog.Pricing) so the existing AddCatalogServices() scan registers them. Do not edit DI.
- Permissions: pricing.read / pricing.write / pricing.delete for plans, packages, discounts and the preview endpoint.
- PURE DOMAIN: everything in Eleven.Domain/Pricing has zero dependencies on EF, DI, IO, clocks or the database. Time comes in as a parameter (asOf).
- MONEY: currency EGP; use the existing Money type if present, otherwise decimal. Round to 2 decimals with MidpointRounding.AwayFromZero. A total is never below 0. Money columns use the existing decimal precision convention.
- If docs/03-domain-model.md defines a rule differently from the defaults in a task card, follow the docs and list the differences in your final reply.
