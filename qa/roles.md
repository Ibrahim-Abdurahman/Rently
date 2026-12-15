# Roles inventory

Source: `Rently/Security/Auth.cs` (policies), `Rently/Security/Permissions.cs` (26 modules × View/Create/Edit/Delete/Approve/Export), `Database/Seed/01-Seed.sql` (roles), live `/admin/roles`.

Two separate sign-in systems share one site:

| Role | Who | Signs in at | Auth scheme / policy | Should access | Should NOT access |
|---|---|---|---|---|---|
| Guest | anyone | – | none | public site: home, browse, categories, item pages, CMS pages, help, contact, register, login, forgot password, landing page `/rently.html` | `/customer/*`, `/member/*`, `/admin/*`, `/checkout/*` (redirect to login with returnUrl) |
| Customer | registered user (`dbo.Users`, `IsMember = 0`) | `/account/login` | cookie `User` scheme, policy `Customer` | everything a guest can, plus `/customer/*` (dashboard, bookings, checkout, favourites, payments, refunds, messages, reviews, claims and issues, profile, verification, security, notification settings, become-member application) | `/member/*` (redirected to `/customer`), `/admin/*` |
| Member | registered user with an approved member application (`IsMember = 1`) – **the same login as a customer** | `/account/login` | policy `Member` (requires IsMember claim) | everything a customer can (they may rent) plus `/member/*` (dashboard, listings, pickup locations, bookings/requests/handovers, extensions, earnings, payouts, bank, reviews, messages, profile) | `/admin/*` |
| Member – suspended | member whose profile status is not Approved | – | – | member portal in read-only mode: can save drafts, cannot submit listings | publishing listings |
| Staff (admin) | `dbo.StaffAccounts` with a role | `/admin/login` | cookie `Staff` scheme, policy `Staff`; per-page permission checks `Module.Action` | `/admin/*` pages allowed by their role's permission matrix | customer/member portals (staff are not users); modules without permission → 403 |

## Staff roles seeded on live

| Role | Description (from seed) | Notes |
|---|---|---|
| Super Admin | Full access to every module. Cannot be deleted. | admin@rently.test |
| Operations Manager | Bookings, pickups, returns, inventory, listings and disputes. | ops@rently.test |
| Finance Manager | Payments, refunds, deposits, commission, earnings and payouts. | finance@rently.test |
| Listing Manager | Member applications, listing approvals and categories. | listings@rently.test |
| Support Agent | View bookings and users, handle messages and issues. | support@rently.test |
| Content Editor | Website content, banners, FAQ and promotions. | content@rently.test |
| Weekend Supervisor | custom role created during UAT | weekend@rently.test |

Permission modules (26): Dashboard, Users, Members, Staff, Roles, Categories, Listings, Inventory, Locations, Bookings, Operations, Extensions, Disputes, Payments, Refunds, Deposits, Commissions, Earnings, Payouts, Reviews, Messages, Notifications, Cms, Reports, Settings, AuditLogs. Actions: View, Create, Edit, Delete, Approve, Export. Financial and sensitive modules are flagged for the second-approver rule on refunds above the configured amount.

## Access rules verified in Phase 1

See `qa/access-matrix.csv` (every GET route × guest/customer/member/admin) and the Gap Report section 5 for failures.
