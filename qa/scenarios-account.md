# Scenario matrix — account

Account: register, login, password, profile, sessions

Environment: LIVE https://rently.x1980.com, sandbox payments only, test data prefixed `QA_TEST_`/`QA-TEST-`.

**Totals: 17 scenarios — 11 PASS, 4 FAIL, 1 INFO (observation), 1 NOT TESTED.**

| ID | Scenario | Result | Evidence |
|---|---|---|---|
| A00 | Account flow | NOT TESTED | ing 20ms     2 × waiting for element to be visible, enabled and stable       - element is not visible     - retrying click action       - waiting 100ms     47 × waiting for element to be visible, enabled and stable        - element is not v |
| A01 | Register a new customer (QA_TEST_) | PASS | url=/customer flash="Welcome to Rently! We've sent a link to qa_test_1796373717@rently.test – confirm your email to start booking." |
| A01b | Email verification step after registration | INFO | url=/customer text=['test – confirm your email to start booking', ' QU QA_TEST_ User Customer account Dashboard MY RENTALS All bookings Upcoming pickups Active rentals Favourites MONEY Payments Refunds and deposits INBOX Notifications Messa |
| A01c | Welcome / verification email queued in delivery log | PASS | ['ID verification', '04 Dec 2026, 12:42\tEmail\taccount.verify_email\tqa_test_1796373717@rently.test\tConfirm your email for Rently\tQueued\t0\t\t—\t'] |
| A02 | Duplicate email registration is refused with a message | FAIL | url=/ flash="You've been logged out." |
| A03 | Weak password / mismatch refused server-side | PASS | Check the form. Use at least 10 characters. Passwords don't match. Use at least 10 characters. Passwords don't match. |
| A04 | Login with wrong password shows a generic error | PASS | Check the form. Email or password is incorrect. |
| A05 | Login with the new account | PASS | url=/customer flash="" |
| A06 | Change password | PASS | Password changed. You've been signed out on your other devices. |
| A06b | Change password with wrong current password is refused | PASS | Your current password is incorrect. |
| A07 | Active sessions listed with sign-out buttons | FAIL | session rows=0 |
| A08 | Edit profile name -> saved and shown | PASS | value=QA_TEST_ User Edited flash="" |
| A08b | Profile: invalid email refused | FAIL | Profile saved. |
| A08c | Profile photo upload (1x1 PNG) | PASS | Profile saved. |
| A09 | Forgot password accepted (neutral message); email queued? | PASS | If an account exists for that email, we've sent a reset link. It expires in 60 minutes. |
| A09b | Password-reset email in delivery log (SMTP unconfigured -> Failed/Queued) | PASS | ['04 Dec 2026, 12:42\tEmail\taccount.password_reset\tqa_test_1796373717@rently.test\tReset your Rently password\tQueued\t0\t\t—\t'] |
| A10 | Reset link with invalid token is refused | FAIL | url=/account/reset-password?token=QA_TEST_invalid text=Choose a new password  Use at least 10 characters. You'll be signed out of all other devices.  New password * Confirm new password * Change password |
