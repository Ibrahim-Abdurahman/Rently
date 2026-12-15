# Scenario matrix — support

Support: contact form, message threads, cases

Environment: LIVE https://rently.x1980.com, sandbox payments only, test data prefixed `QA_TEST_`/`QA-TEST-`.

**Totals: 8 scenarios — 6 PASS, 0 FAIL, 1 INFO (observation), 1 NOT TESTED.**

| ID | Scenario | Result | Evidence |
|---|---|---|---|
| S00 | Support flow | NOT TESTED | ion.py", line 636, in wrap_api_call     raise rewrite_error(error, f"{parsed_st['apiName']}: {error}") from None playwright._impl._errors.TimeoutError: Locator.get_attribute: Timeout 20000ms exceeded. Call log:   - waiting for locator("a[hr |
| S01 | Guest sends the contact form | PASS | url=/contact flash="Thanks, QA_TEST_. We've received your message (ref C-1005) and will reply to qa_test_visitor@rently.test." |
| S02 | Contact message appears in admin Contact inbox | PASS | ['QV \| QA_TEST_ Visitor \| qa_test_visitor@rently.test \| \tBooking question\t\tQA_TEST_ contact form message from the audit, please ignore.\t04 Dec 2026, 12:42\tOpen\tRe'] |
| S04 | Customer sends a message from the item thread (contact masking) | PASS | url=/customer/messages/8702 phone masked=True email masked=True |
| S05 | Owner sees the thread with the message | PASS | ['JBL PA Sound System 2kW — QA_TEST_ hello, is the system available with 2 mics? My phone is [contact details hidden until booking is confirmed] and email [contact details hidden until booking is confirmed]'] |
| S07 | Customer notified of the reply | INFO | ['Messages'] |
| S10 | Staff replies to a support case | PASS | Reply sent to the customer. |
| S11 | Customer sees the staff reply | PASS | ['QA_TEST_ support reply: we have contacted the owner.'] |
