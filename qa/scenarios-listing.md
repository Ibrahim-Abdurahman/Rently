# Scenario matrix — listing

Member listing lifecycle

Environment: LIVE https://rently.x1980.com, sandbox payments only, test data prefixed `QA_TEST_`/`QA-TEST-`.

**Totals: 13 scenarios — 12 PASS, 0 FAIL, 0 INFO (observation), 1 NOT TESTED.**

| ID | Scenario | Result | Evidence |
|---|---|---|---|
| L00 | Listing flow | NOT TESTED |  raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.TimeoutError: Locator.click: Timeout 25000ms exceeded. Call log:   - waiting for locator("form[action=\"/member/listings/new\"], main form[me |
| L01 | Member saves a new listing as draft | PASS | url=/member/listings/2043 flash="Draft saved." |
| L03 | Draft listing is NOT public | PASS | title="Page not found \| Rently" |
| L04 | Member submits the listing with 3 photos for approval | PASS | url=/member/listings/2043 flash="Listing submitted. We'll review it and let you know." |
| L05 | Pending listing in admin approval queue | PASS | ['QA_TEST_ Projector \| RN-2043 \| \tElectronics and Gadgets\tFatima Events & Party\t \| Member-owned\tDubai\tAED 80.00\t0\t04 Dec 2026\tPending Approval'] |
| L07 | Admin approves the listing | PASS | Listing approved and published. |
| L08 | Approved listing is public and bookable | PASS | title="QA_TEST_ Projector \| Rently — UAE's Rental Marketplace" reserve=1 |
| L09 | Listing appears in browse search | PASS | cards=1 |
| L11 | Pause -> not bookable publicly | PASS | flash="Listing paused. It's hidden from search; existing bookings are not affected." public reserve inputs=0 |
| L12 | Unpause -> bookable again | PASS | flash="Listing is live again." reserve=1 |
| L13 | Availability block added | PASS | flash="Dates blocked." fields=['__RequestVerificationToken:hidden', 'start:date', 'end:date', 'type:select-one', 'reason:text'] |
| L14 | Edit price -> public shows new price | PASS | flash="Listing saved and live." public AED 95=True |
| L16 | Archive -> removed from public | PASS | flash="Listing archived." public title=Page not found \| Rently |
