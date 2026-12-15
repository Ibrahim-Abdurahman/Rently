# Scenario matrix — admin

Admin: roles, staff, inventory, locations, refunds, promotions, exports, RBAC

Environment: LIVE https://rently.x1980.com, sandbox payments only, test data prefixed `QA_TEST_`/`QA-TEST-`.

**Totals: 16 scenarios — 10 PASS, 3 FAIL, 1 INFO (observation), 2 NOT TESTED.**

| ID | Scenario | Result | Evidence |
|---|---|---|---|
| M00 | Admin flows | NOT TESTED | ion.py", line 636, in wrap_api_call     raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.TimeoutError: Locator.get_attribute: Timeout 25000ms exceeded. Call log:   - waiting for locator("a[hr |
| M01 | Create a custom role with limited permissions | PASS | url=/admin/roles/8 flash="Role saved. Permission changes apply immediately." |
| M02 | Create staff account with the custom role (invitation) | PASS | url=/admin/staff/8 flash="Staff account created. An invitation to set a password has been emailed (valid 30 minutes; resend from their page if needed)." |
| M02b | Staff invitation email in delivery log | PASS | ['Staff', '04 Dec 2026, 12:43\tEmail\taccount.password_reset\tqa_test_staff_1796373808@rently.test\tReset your Rently admin password\tQueued\t0\t\t—\t'] |
| M05-Content | Content Editor: direct URL to payment settings / payouts / staff | FAIL | finance_role=False: payment-gateway->/admin/settings/payment-gateway; payouts->/admin/payouts; staff->/admin/staff; h1="Error 403  Access denied  You don't have permission to open " |
| M05-Finance | Finance Manager: direct URL to payment settings / payouts / staff | PASS | finance_role=True: payment-gateway->/admin/settings/payment-gateway; payouts->/admin/payouts; staff->/admin/staff; h1="Error 403  Access denied  You don't have permission to open " |
| M05-Support | Support Agent: direct URL to payment settings / payouts / staff | FAIL | finance_role=False: payment-gateway->/admin/settings/payment-gateway; payouts->/admin/payouts; staff->/admin/staff; h1="Error 403  Access denied  You don't have permission to open " |
| M06 | Admin creates a Rently inventory item (Draft) | PASS | url=/admin/inventory/2044 flash="Item saved." |
| M07 | Admin creates a hub location (Inactive) | PASS | url=/admin/locations/3 flash="Location saved." |
| M08 | Category add form | INFO | no inline save form on /admin/categories |
| M09a | Manual refund above amount paid refused | FAIL |  |
| M09b | Manual partial refund AED 10 recorded (sandbox) | PASS | url=/admin/refunds/5332 flash="Refund recorded. Refunds above the approval limit wait for a second staff member." |
| M09c | Customer sees the manual refund row | PASS | ['BK-261054\tElectric Scooter\tAED 500.00\tAED 0.00\tAED 0.00\tHeld\tAfter return'] |
| M10 | Promotion | NOT TESTED | g 20ms     2 × waiting for element to be visible, enabled and editable       - element is not visible     - retrying fill action       - waiting 100ms     39 × waiting for element to be visible, enabled and editable        - element is not  |
| M12 | Bookings CSV export downloads | PASS | status=200 type=text/csv bytes=8868 has BK-261055=True |
| M12b | Audit log CSV export downloads | PASS | status=200 type=text/csv bytes=146709 |
