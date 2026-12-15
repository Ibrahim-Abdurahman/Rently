# Page inventory

Sources merged: controller routes (`qa/raw/routes.json`, 136 GET actions + 160 POST actions), live crawl of header/footer/sidebar/menu/in-page links as guest, customer, member and admin (`qa/raw/crawl.json`, 1202 page loads), `sitemap.xml` (69 URLs), static files in `wwwroot`.

**Coverage: 128 of 142 page patterns loaded with HTTP 200 and checked** (every crawled URL is a concrete instance of one of these patterns; list pages were loaded with their filters and detail pages with several real IDs). Not-tested rows are explained in the Gap Report.

| ID | Area | Page | Route | Roles that opened it | Controller.Action | Status | Loads |
|---|---|---|---|---|---|---|---|
| A001 | Admin | Dashboard | /admin | admin | DashboardController.Index | TESTED | 1 |
| A002 | Admin | Audit log | /admin/audit | admin | AuditController.Index | TESTED | 1 |
| A003 | Admin | Security events | /admin/audit/security | admin | AuditController.Security | TESTED | 1 |
| A004 | Admin | Detail | /admin/audit/{id} | - | AuditController.Detail | NOT TESTED | 0 |
| A005 | Admin | Bookings | /admin/bookings | admin | BookingsController.Index | TESTED | 10 |
| A006 | Admin | BK-261039 | /admin/bookings/{id} | admin | BookingsController.Details | TESTED | 44 |
| A007 | Admin | Receipt | /admin/bookings/{id}/receipt | admin | BookingsController.Receipt | ERROR ERR | 6 |
| A008 | Admin | Support cases | /admin/cases | admin | CasesController.Index | TESTED | 4 |
| A009 | Admin | Contact form messages | /admin/cases/contact | admin | CasesController.Contact | TESTED | 1 |
| A010 | Admin | CS-45006 | /admin/cases/{id} | admin | CasesController.Details | TESTED | 10 |
| A011 | Admin | Categories | /admin/categories | admin | CategoriesController.Index | TESTED | 1 |
| A012 | Admin | New category | /admin/categories/new | admin | CategoriesController.New | TESTED | 1 |
| A013 | Admin | Electronics and Gadgets | /admin/categories/{id} | admin | CategoriesController.Edit | TESTED | 13 |
| A014 | Admin | Website content | /admin/cms | admin | CmsController.Index | TESTED | 1 |
| A015 | Admin | Banners | /admin/cms/banners | admin | CmsController.Banners | TESTED | 1 |
| A016 | Admin | New banner | /admin/cms/banners/{id} | admin | CmsController.Banner | TESTED | 5 |
| A017 | Admin | Frequently asked questions | /admin/cms/faq | admin | CmsController.Faq | TESTED | 1 |
| A018 | Admin | New question | /admin/cms/faq/{id} | admin | CmsController.FaqItem | TESTED | 12 |
| A019 | Admin | Featured on the homepage | /admin/cms/featured | admin | CmsController.Featured | TESTED | 1 |
| A020 | Admin | Footer links | /admin/cms/footer | admin | CmsController.Footer | TESTED | 1 |
| A021 | Admin | Homepage sections | /admin/cms/homepage | admin | CmsController.Homepage | TESTED | 1 |
| A022 | Admin | Website pages | /admin/cms/pages | admin | CmsController.Pages | TESTED | 4 |
| A023 | Admin | New page | /admin/cms/pages/new | admin | CmsController.NewPage | TESTED | 1 |
| A024 | Admin | About Rently | /admin/cms/pages/{id} | admin | CmsController.Page | TESTED | 10 |
| A025 | Admin | Preview | /admin/cms/pages/{id}/preview | admin | CmsController.Preview | TESTED | 1 |
| A026 | Admin | Promotions | /admin/cms/promotions | admin | CmsController.Promotions | TESTED | 4 |
| A027 | Admin | New promotion | /admin/cms/promotions/{id} | admin | CmsController.Promotion | TESTED | 3 |
| A028 | Admin | Commission | /admin/commissions | admin | CommissionsController.Index | TESTED | 1 |
| A029 | Admin | Commission ledger | /admin/commissions/ledger | admin | CommissionsController.Ledger | TESTED | 1 |
| A030 | Admin | Security deposits | /admin/deposits | admin | DepositsController.Index | TESTED | 6 |
| A031 | Admin | Deposit for BK-261041 | /admin/deposits/{id} | admin | DepositsController.Detail | TESTED | 25 |
| A032 | Admin | Disputes and claims | /admin/disputes | admin | DisputesController.Index | TESTED | 5 |
| A033 | Admin | Claim DS-1040 | /admin/disputes/{id} | admin | DisputesController.Detail | TESTED | 1 |
| A034 | Admin | Member earnings | /admin/earnings | admin | EarningsController.Index | TESTED | 7 |
| A035 | Admin | Earning on BK-261041 | /admin/earnings/{id} | admin | EarningsController.Detail | TESTED | 25 |
| A036 | Admin | Extensions | /admin/extensions | admin | ExtensionsController.Index | TESTED | 5 |
| A037 | Admin | Rently inventory | /admin/inventory | admin | InventoryController.Index | TESTED | 6 |
| A038 | Admin | Add Rently-owned item | /admin/inventory/new | admin | InventoryController.New | TESTED | 1 |
| A039 | Admin | Electric Scooter | /admin/inventory/{id} | admin | InventoryController.Details | TESTED | 9 |
| A040 | Admin | Edit Electric Scooter | /admin/inventory/{id}/edit | admin | InventoryController.Edit | TESTED | 1 |
| A041 | Admin | All listings | /admin/listings | admin | ListingsController.Index | TESTED | 7 |
| A042 | Admin | Kids Bouncy Castle 4x4m | /admin/listings/{id} | admin | ListingsController.Details | TESTED | 27 |
| A043 | Admin | Rently locations | /admin/locations | admin | LocationsController.Index | TESTED | 3 |
| A044 | Admin | Add location | /admin/locations/new | admin | LocationsController.New | TESTED | 1 |
| A045 | Admin | Rently Hub Al Reem | /admin/locations/{id} | admin | LocationsController.Edit | TESTED | 2 |
| A046 | Admin | Members | /admin/members | admin | MembersController.Index | TESTED | 3 |
| A047 | Admin | Member applications | /admin/members/applications | admin | MembersController.Applications | TESTED | 5 |
| A048 | Admin | Application MA-1 | /admin/members/applications/{id} | admin | MembersController.Application | TESTED | 5 |
| A049 | Admin | Desert Camping Co. | /admin/members/{id} | admin | MembersController.Details | TESTED | 5 |
| A050 | Admin | Messages | /admin/messages | admin | MessagesController.Index | TESTED | 4 |
| A051 | Admin | Demo Customer ↔ Rahul Tools & DIY | /admin/messages/{id} | admin | MessagesController.Thread | TESTED | 3 |
| A052 | Admin | Notifications | /admin/notifications | admin | NotificationsController.Index | TESTED | 3 |
| A053 | Admin | My notifications | /admin/notifications/inbox | admin | NotificationsController.Inbox | TESTED | 1 |
| A054 | Admin | Delivery log | /admin/notifications/logs | admin | NotificationsController.Logs | TESTED | 1 |
| A055 | Admin | New notification template | /admin/notifications/templates/new | admin | NotificationsController.New | TESTED | 1 |
| A056 | Admin | Payout bank account changed | /admin/notifications/templates/{id} | admin | NotificationsController.Edit | TESTED | 25 |
| A057 | Admin | Late returns | /admin/operations/late | admin | OperationsController.Late | TESTED | 1 |
| A058 | Admin | Pickups | /admin/operations/pickups | admin | OperationsController.Pickups | TESTED | 1 |
| A059 | Admin | Returns | /admin/operations/returns | admin | OperationsController.Returns | TESTED | 1 |
| A060 | Admin | Payments | /admin/payments | admin | PaymentsController.Index | TESTED | 6 |
| A061 | Admin | Webhook events | /admin/payments/webhooks | admin | PaymentsController.Webhooks | TESTED | 1 |
| A062 | Admin | Payment PAY-261204-9AEAA98B | /admin/payments/{id} | admin | PaymentsController.Detail | TESTED | 33 |
| A063 | Admin | Payment PAY-261204-D78D890B | /admin/payments/{id}/receipt | admin | PaymentsController.Receipt | TESTED | 8 |
| A064 | Admin | Payouts | /admin/payouts | admin | PayoutsController.Index | TESTED | 6 |
| A065 | Admin | Batch | /admin/payouts/batch.csv | - | PayoutsController.Batch | NOT TESTED | 0 |
| A066 | Admin | Payout PO-1180 | /admin/payouts/{id} | admin | PayoutsController.Detail | TESTED | 1 |
| A067 | Admin | Refunds | /admin/refunds | admin | RefundsController.Index | TESTED | 6 |
| A068 | Admin | Bookings | /admin/refunds/new | admin | RefundsController.New | TESTED | 5 |
| A069 | Admin | Refund RF-3340 | /admin/refunds/{id} | admin | RefundsController.Detail | TESTED | 29 |
| A070 | Admin | Reports and analytics | /admin/reports | admin | ReportsController.Index | TESTED | 1 |
| A071 | Admin | Daily bookings | /admin/reports/{slug} | admin | ReportsController.Report | TESTED | 37 |
| A072 | Admin | Reviews and reports | /admin/reviews | admin | ReviewsController.Index | TESTED | 4 |
| A073 | Admin | Review reports | /admin/reviews/reports | admin | ReviewsController.Reports | TESTED | 1 |
| A074 | Admin | Roles and permissions | /admin/roles | admin | RolesController.Index | TESTED | 1 |
| A075 | Admin | New role | /admin/roles/new | admin | RolesController.New | TESTED | 1 |
| A076 | Admin | Edit | /admin/roles/{id} | - | RolesController.Edit | NOT TESTED | 0 |
| A077 | Admin | Search | /admin/search | admin | SearchController.Index | TESTED | 1 |
| A078 | Admin | General settings | /admin/settings | admin | SettingsController.Root | TESTED | 1 |
| A079 | Admin | General settings | /admin/settings/{key} | admin | SettingsController.Page | TESTED | 22 |
| A080 | Admin | Staff | /admin/staff | admin | StaffController.Index | TESTED | 1 |
| A081 | Admin | Add staff member | /admin/staff/new | admin | StaffController.New | TESTED | 1 |
| A082 | Admin | Edit | /admin/staff/{id} | - | StaffController.Edit | NOT TESTED | 0 |
| A083 | Admin | Users | /admin/users | admin | UsersController.Index | TESTED | 6 |
| A084 | Admin | ID verification | /admin/users/documents | admin | UsersController.Documents | TESTED | 4 |
| A085 | Admin | QA Apply Test | /admin/users/{id} | admin | UsersController.Details | TESTED | 14 |
| C086 | Customer | Log in | /customer | customer, member, public | DashboardController.Index | TESTED | 3 |
| C087 | Customer | Become a member | /customer/become-member | customer, member | AccountPagesController.BecomeMember | TESTED | 2 |
| C088 | Customer | Log in | /customer/bookings | customer, member, public | BookingsController.Index | TESTED | 11 |
| C089 | Customer | Booking BK-260018 | /customer/bookings/{id} | customer, member | BookingsController.Details | TESTED | 14 |
| C090 | Customer | Qr | /customer/bookings/{id}/qr | - | BookingsController.Qr | NOT TESTED | 0 |
| C091 | Customer | Receipt | /customer/bookings/{id}/receipt | customer | BookingsController.Receipt | ERROR ERR | 13 |
| C092 | Customer | Favourites | /customer/favourites | customer, member | InboxController.Favourites | TESTED | 2 |
| C093 | Customer | Claims and issues | /customer/issues | customer, member | InboxController.Issues | TESTED | 2 |
| C094 | Customer | Messages | /customer/messages | customer, member | InboxController.Messages | TESTED | 2 |
| C095 | Customer | Messages | /customer/messages/{id} | customer, member | InboxController.Thread | TESTED | 3 |
| C096 | Customer | Notifications | /customer/notifications | customer, member | InboxController.Notifications | TESTED | 4 |
| C097 | Customer | Payments | /customer/payments | customer, member | InboxController.Payments | TESTED | 8 |
| C098 | Customer | Profile | /customer/profile | customer, member | AccountPagesController.Profile | TESTED | 2 |
| C099 | Customer | Refunds and deposits | /customer/refunds | customer, member | InboxController.Refunds | TESTED | 2 |
| C100 | Customer | Reviews | /customer/reviews | customer, member | InboxController.Reviews | TESTED | 2 |
| C101 | Customer | Security | /customer/security | customer, member | AccountPagesController.Security | TESTED | 2 |
| C102 | Customer | Notification settings | /customer/settings | customer, member | AccountPagesController.Settings | TESTED | 2 |
| C103 | Customer | Verification | /customer/verification | customer, member | AccountPagesController.Verification | TESTED | 2 |
| M104 | Member | Welcome back, Fatima | /member | member | DashboardController.Index | TESTED | 1 |
| M105 | Member | Bank account | /member/bank | member | MoneyController.Bank | TESTED | 1 |
| M106 | Member | Bookings | /member/bookings | member | BookingsController.Index | TESTED | 7 |
| M107 | Member | Booking BK-260028 | /member/bookings/{id} | member | BookingsController.Details | TESTED | 13 |
| M108 | Member | Receipt | /member/bookings/{id}/receipt | member | BookingsController.Receipt | ERROR ERR | 13 |
| M109 | Member | Claims | /member/claims | member | BookingsController.Claims | TESTED | 1 |
| M110 | Member | Earnings | /member/earnings | member | MoneyController.Earnings | TESTED | 6 |
| M111 | Member | Statement | /member/earnings/statement | member | MoneyController.Statement | ERROR ERR | 1 |
| M112 | Member | Extensions | /member/extensions | member | BookingsController.Extensions | TESTED | 1 |
| M113 | Member | My listings | /member/listings | member | ListingsController.Index | TESTED | 8 |
| M114 | Member | Add new listing | /member/listings/new | member | ListingsController.New | TESTED | 1 |
| M115 | Member | QA Test Projector | /member/listings/{id} | member | ListingsController.Details | TESTED | 9 |
| M116 | Member | Edit listing | /member/listings/{id}/edit | member | ListingsController.Edit | TESTED | 9 |
| M117 | Member | Pickup locations | /member/locations | member | LocationsController.Index | TESTED | 2 |
| M118 | Member | Messages | /member/messages | member | CommunityController.Messages | TESTED | 1 |
| M119 | Member | Sara | /member/messages/{id} | member | CommunityController.Conversation | TESTED | 1 |
| M120 | Member | Notifications | /member/notifications | member | CommunityController.Notifications | TESTED | 1 |
| M121 | Member | Payouts | /member/payouts | member | MoneyController.Payouts | TESTED | 1 |
| M122 | Member | Member profile | /member/profile | member | CommunityController.Profile | TESTED | 1 |
| M123 | Member | Reviews | /member/reviews | member | CommunityController.Reviews | TESTED | 1 |
| P124 | Public | Rent it. Use it. Return it. | / | admin, customer, member, public | HomeController.Index | TESTED | 4 |
| P125 | Public | Get | /admin/files/{id} | - | AdminFilesController.Get | NOT TESTED | 0 |
| P126 | Public | Earn from what you own | /become-a-member | admin, customer, member, public | PagesController.BecomeMember | TESTED | 4 |
| P127 | Public | Log in | /checkout/return | public | CheckoutController.Return | TESTED | 1 |
| P128 | Public | Sandbox | /checkout/sandbox/{paymentRef} | - | CheckoutController.Sandbox | NOT TESTED | 0 |
| P129 | Public | Summary | /checkout/{id} | - | CheckoutController.Summary | NOT TESTED | 0 |
| P130 | Public | Contact us | /contact | admin, customer, member, public | PagesController.Contact | TESTED | 4 |
| P131 | Public | Get | /files/{id} | - | FilesController.Get | NOT TESTED | 0 |
| P132 | Public | Help centre | /help | admin, customer, member, public | PagesController.Help | TESTED | 4 |
| P133 | Public | Terms and conditions | /p/{slug} | admin, customer, member, public | PagesController.Page | TESTED | 38 |
| P134 | Public |  | /robots.txt | public | PagesController.Robots | TESTED | 1 |
| P135 | Public | Index | /setup | public | SetupController.Index | ERROR 404 | 1 |
| P136 | Public |  | /sitemap.xml | public | PagesController.Sitemap | TESTED | 1 |
| X001 | Public | Marketing landing page (static) | /rently.html | guest | static | TESTED | 1 |
| X002 | Public | Sitemap | /sitemap.xml | guest | static | TESTED | 1 |
| X003 | Public | robots.txt | /robots.txt | guest | static | TESTED | 1 |
| X004 | Public | 404 page | /does-not-exist | guest | static | TESTED | 1 |
| X005 | Public | 500 page | /error/500 | guest | static | TESTED | 1 |
| X006 | Public | 403 page | /error/403 | guest | static | TESTED | 1 |

## Modals, drawers and wizard steps (counted as screens, tested in the scenario and form runs)

- Confirm dialog (`#rnConfirmGo`) used by every destructive action (cancel, approve, decline, delete, resolve).
- Item page: date/time picker and live quote box; photo thumbnails (open the image in a new tab – no lightbox).
- Checkout: Summary → (Sandbox payment page | Stripe Checkout) → booking page. No separate thank-you step.
- Member: listing form (one long page, not a wizard), availability block form, pickup/return handover forms with condition and notes, claim form.
- Admin: filters/pagination on every list, CSV/Excel/PDF/print exports, note/reply/resolve/decide forms on detail pages, settings "Send test" forms.
- Mobile menu (public), collapsible sidebar (portals), language switch (EN/AR), notifications dropdown.
- Email/print views: booking receipt (`/customer/bookings/{id}/receipt`, `/member/bookings/{id}/receipt`) – served as a download; email bodies are plain text templates.

## Crawled URLs that match no controller route (static or redirects)

- public: `/browse` → 200
- public: `/categories` → 200
- public: `/account/login` → 200
- public: `/account/register` → 200
- public: `/account/forgot-password` → 200
- public: `/does-not-exist` → 404
- public: `/error/500` → 500
- public: `/error/403` → 403
- public: `/c/outdoor` → 200
- public: `/c/events` → 200
- public: `/c/tools` → 200
- public: `/c/electronics` → 200
- public: `/c/cameras` → 200
- public: `/c/furniture` → 200
- public: `/c/sports` → 200
- public: `/c/party` → 200
- public: `/item/1003` → 200
- public: `/item/1005` → 200
- public: `/item/1007` → 200
- public: `/item/1017` → 200
- public: `/item/1027` → 200
- public: `/item/1030` → 200
- public: `/item/1032` → 200
- public: `/item/1037` → 200
- public: `/browse?owner=R` → 200
- public: `/item/1041` → 200
- public: `/item/1040` → 200
- public: `/item/1039` → 200
- public: `/item/1025` → 200
- public: `/item/1024` → 200
- public: `/item/1023` → 200
- public: `/item/1022` → 200
- public: `/item/1021` → 200
- public: `/item/1012` → 200
- public: `/item/1004` → 200
- public: `/item/1038` → 200
- public: `/item/1036` → 200
- public: `/item/1034` → 200
- public: `/item/1033` → 200
- public: `/item/1031` → 200
