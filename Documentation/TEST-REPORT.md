# Rently — automated test report

Date: 5 November 2026. Every result below was produced by actually executing the tests in the build environment.

## How the tests were run

* **Unit tests** (`Tests/Rently.Tests`, xUnit): compiled with the .NET 10 SDK and executed. The build environment could not download NuGet packages, so the xUnit runner itself was not available; the compiled test assembly was executed by a small reflection runner that invokes every `[Fact]` and every `[InlineData]` case of every `[Theory]` and treats any exception as a failure. On your machine run `dotnet test Rently.sln` with the real xUnit runner.
* The unit tests cover pure business logic and code-level checks that don't need a database. BCrypt, QuestPDF and QRCoder were replaced by API-compatible stand-ins during this build, so **password hashing, PDF rendering and QR rendering were not tested here**.
* **Database integration tests** (`Tests/Rently.IntegrationTests`): written and compiled, **NOT executed** — no SQL Server was available. Run them against a test database (see below).

## Unit test results: 129 passed, 0 failed, 129 executed

Includes 9 localization tests (Arabic dictionary validity and placeholders, translation, fallback, server-message patterns, Arabic content columns, RTL direction, Arabic for every booking status, RTL assets present).

| Test class | Test (inputs) | Expected | Actual | Result |
|---|---|---|---|---|
| BookingStatusTests | Cancellable_only_before_pickup() | As named | As expected | Pass |
| BookingStatusTests | Every_status_has_a_transition_entry() | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Pending Payment, Confirmed, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Pending Payment, Pending Owner Approval, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Pending Owner Approval, Rejected, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Confirmed, Active Rental, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Active Rental, Returned, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Returned, Completed, True) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Completed, Confirmed, False) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Cancelled, Confirmed, False) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Pending Payment, Completed, False) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Refunded, Cancelled, False) | As named | As expected | Pass |
| BookingStatusTests | Transitions_follow_the_state_machine(Active Rental, Cancelled, False) | As named | As expected | Pass |
| FileAndExportTests | Csv_cells_are_protected_from_formula_injection(=SUM(A1:A9), '=SUM(A1:A9)) | As named | As expected | Pass |
| FileAndExportTests | Csv_cells_are_protected_from_formula_injection(+cmd, '+cmd) | As named | As expected | Pass |
| FileAndExportTests | Csv_cells_are_protected_from_formula_injection(@x, '@x) | As named | As expected | Pass |
| FileAndExportTests | Csv_cells_are_protected_from_formula_injection(-12.50, -12.50) | As named | As expected | Pass |
| FileAndExportTests | Csv_cells_are_protected_from_formula_injection(Normal, Normal) | As named | As expected | Pass |
| FileAndExportTests | Csv_has_bom_and_quotes() | As named | As expected | Pass |
| FileAndExportTests | File_signatures_are_detected() | As named | As expected | Pass |
| FileAndExportTests | Polyglot_files_with_script_are_rejected() | As named | As expected | Pass |
| FileAndExportTests | Xlsx_is_a_valid_zip_with_workbook_and_sheet() | As named | As expected | Pass |
| FormattingTests | Money_and_dates_use_settings_and_gulf_time() | As named | As expected | Pass |
| FormattingTests | Status_tones_are_mapped() | As named | As expected | Pass |
| LocalizationTests | Arabic_dictionary_files_are_valid_and_keep_placeholders() | As named | As expected | Pass |
| LocalizationTests | Arabic_seed_and_rtl_assets_exist() | As named | As expected | Pass |
| LocalizationTests | Booking_statuses_all_have_arabic() | As named | As expected | Pass |
| LocalizationTests | Direction_and_language_follow_culture() | As named | As expected | Pass |
| LocalizationTests | Exact_text_is_translated_only_in_arabic() | As named | As expected | Pass |
| LocalizationTests | Format_fills_values_after_translation() | As named | As expected | Pass |
| LocalizationTests | Missing_text_falls_back_to_english() | As named | As expected | Pass |
| LocalizationTests | Pick_uses_arabic_column_when_present() | As named | As expected | Pass |
| LocalizationTests | Server_messages_with_values_are_translated_by_pattern() | As named | As expected | Pass |
| PricingTests | Days_rejects_end_before_start() | As named | As expected | Pass |
| PricingTests | Days_round_up_to_started_24h_periods(24, 1) | As named | As expected | Pass |
| PricingTests | Days_round_up_to_started_24h_periods(1, 1) | As named | As expected | Pass |
| PricingTests | Days_round_up_to_started_24h_periods(25, 2) | As named | As expected | Pass |
| PricingTests | Days_round_up_to_started_24h_periods(48, 2) | As named | As expected | Pass |
| PricingTests | Days_round_up_to_started_24h_periods(72, 3) | As named | As expected | Pass |
| PricingTests | Full_refund_when_cancelled_before_free_window() | As named | As expected | Pass |
| PricingTests | Late_fee_charges_started_hours() | As named | As expected | Pass |
| PricingTests | Late_fee_is_capped_per_day() | As named | As expected | Pass |
| PricingTests | Late_fee_is_zero_inside_grace_period() | As named | As expected | Pass |
| PricingTests | No_refund_after_pickup_time() | As named | As expected | Pass |
| PricingTests | Overlap_treats_ranges_as_half_open(0, 10, 5, 15, True) | As named | As expected | Pass |
| PricingTests | Overlap_treats_ranges_as_half_open(0, 10, 10, 15, False) | As named | As expected | Pass |
| PricingTests | Overlap_treats_ranges_as_half_open(5, 10, 0, 5, False) | As named | As expected | Pass |
| PricingTests | Overlap_treats_ranges_as_half_open(0, 10, 2, 3, True) | As named | As expected | Pass |
| PricingTests | Owner_or_admin_cancellation_is_always_full() | As named | As expected | Pass |
| PricingTests | Partial_refund_inside_window_excludes_service_fee() | As named | As expected | Pass |
| PricingTests | Quote_applies_long_rental_discount_capped_by_settings() | As named | As expected | Pass |
| PricingTests | Quote_applies_percent_promo_after_listing_discount() | As named | As expected | Pass |
| PricingTests | Quote_discount_never_exceeds_rental() | As named | As expected | Pass |
| PricingTests | Quote_ignores_promo_below_minimum_days() | As named | As expected | Pass |
| PricingTests | Quote_member_owned_has_5_percent_commission_on_net_rental_and_deposit_separate() | As named | As expected | Pass |
| PricingTests | Quote_per_day_charges_scale_with_days_and_are_commissioned() | As named | As expected | Pass |
| PricingTests | Quote_rently_owned_has_no_member_commission() | As named | As expected | Pass |
| PricingTests | Quote_uses_rate_passed_in_so_rate_changes_only_affect_new_bookings() | As named | As expected | Pass |
| PricingTests | Rental_caps_partial_week_at_weekly_price() | As named | As expected | Pass |
| PricingTests | Rental_uses_monthly_price_for_30_days() | As named | As expected | Pass |
| PricingTests | Rental_uses_weekly_and_daily_blocks() | As named | As expected | Pass |
| PricingTests | Stripe_amounts_are_in_fils(10.00, 1000) | As named | As expected | Pass |
| PricingTests | Stripe_amounts_are_in_fils(10.005, 1001) | As named | As expected | Pass |
| PricingTests | Stripe_amounts_are_in_fils(0.01, 1) | As named | As expected | Pass |
| PricingTests | Stripe_amounts_are_in_fils(1234.56, 123456) | As named | As expected | Pass |
| SanitizerTests | Dangerous_links_lose_their_href(<a href="javascript:alert(1)">x</a>) | As named | As expected | Pass |
| SanitizerTests | Dangerous_links_lose_their_href(<a href="JaVaScRiPt:alert(1)">x</a>) | As named | As expected | Pass |
| SanitizerTests | Dangerous_links_lose_their_href(<a href="java	script:alert(1)">x</a>) | As named | As expected | Pass |
| SanitizerTests | Dangerous_links_lose_their_href(<a href="data:text/html;base64,AAAA">x</a>) | As named | As expected | Pass |
| SanitizerTests | Dangerous_links_lose_their_href(<a href="//evil.example">x</a>) | As named | As expected | Pass |
| SanitizerTests | Event_handlers_and_styles_are_dropped() | As named | As expected | Pass |
| SanitizerTests | Iframes_svg_and_comments_are_removed() | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(/customer, True) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(/item/5?x=1, True) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(//evil.com, False) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(/\evil.com, False) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(https://evil.com, False) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(javascript:alert(1), False) | As named | As expected | Pass |
| SanitizerTests | Return_urls_must_be_local(, False) | As named | As expected | Pass |
| SanitizerTests | Safe_links_are_kept_and_external_ones_get_rel() | As named | As expected | Pass |
| SanitizerTests | Script_tags_and_content_are_removed() | As named | As expected | Pass |
| SanitizerTests | Text_is_encoded_and_unclosed_tags_are_closed() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Catalog_keys_are_unique() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Commission_default_is_five_percent_in_seed() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Every_setting_constant_is_read_somewhere_in_the_application() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Every_setting_in_the_catalog_has_a_code_constant_so_it_has_a_consumer() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Message_contact_details_are_masked_before_confirmation() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Permissions_cover_every_module_and_action() | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(pw.minLength, 7, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(pw.minLength, 12, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(pw.minLength, abc, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(pricing.vatRate, 5.5, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(pricing.vatRate, 31, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(payment.mode, Live, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(payment.mode, Production, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(brand.primaryColor, #0b4a3f, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(brand.primaryColor, red;}, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(sms.endpoint, http://insecure.example, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(sms.endpoint, https://sms.example/send, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(locations.emirates, Dubai/Sharjah, True) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Settings_values_are_validated(locations.emirates, Dubai/Atlantis, False) | As named | As expected | Pass |
| SettingsAndTemplatesTests | Template_placeholders_are_replaced_and_unknown_ones_removed() | As named | As expected | Pass |
| StripeSignatureTests | Any_matching_v1_signature_is_accepted_during_secret_rotation() | As named | As expected | Pass |
| StripeSignatureTests | Malformed_headers_are_rejected(null) | As named | As expected | Pass |
| StripeSignatureTests | Malformed_headers_are_rejected() | As named | As expected | Pass |
| StripeSignatureTests | Malformed_headers_are_rejected(garbage) | As named | As expected | Pass |
| StripeSignatureTests | Malformed_headers_are_rejected(t=abc,v1=) | As named | As expected | Pass |
| StripeSignatureTests | Old_timestamp_is_rejected_to_prevent_replay() | As named | As expected | Pass |
| StripeSignatureTests | Tampered_payload_is_rejected() | As named | As expected | Pass |
| StripeSignatureTests | Valid_signature_is_accepted() | As named | As expected | Pass |
| StripeSignatureTests | Wrong_secret_is_rejected() | As named | As expected | Pass |
| ValidationTests | Email_format(a@b.ae, True) | As named | As expected | Pass |
| ValidationTests | Email_format(first.last+tag@rently.co.ae, True) | As named | As expected | Pass |
| ValidationTests | Email_format(no-at-sign, False) | As named | As expected | Pass |
| ValidationTests | Email_format(a@b, False) | As named | As expected | Pass |
| ValidationTests | Email_format(<script>@x.com, False) | As named | As expected | Pass |
| ValidationTests | Known_demo_passwords_are_blocked() | As named | As expected | Pass |
| ValidationTests | Password_cannot_contain_email_name() | As named | As expected | Pass |
| ValidationTests | Password_policy_enforces_length_case_number_and_common_list() | As named | As expected | Pass |
| ValidationTests | Phone_numbers_are_normalised(050 123 4567, +971501234567) | As named | As expected | Pass |
| ValidationTests | Phone_numbers_are_normalised(+971 50 123 4567, +971501234567) | As named | As expected | Pass |
| ValidationTests | Phone_numbers_are_normalised(971501234567, +971501234567) | As named | As expected | Pass |
| ValidationTests | Tokens_are_random_url_safe_and_hashes_are_stable() | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(AE070331234567890123456, True) | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(AE07 0331 2345 6789 0123 456, True) | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(AE080331234567890123456, False) | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(GB82WEST12345698765432, False) | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(AE07033123456789012345, False) | As named | As expected | Pass |
| ValidationTests | Uae_iban_checksum(, False) | As named | As expected | Pass |

## Database integration tests (not executed here)

| Test | Expected result | Status |
|---|---|---|
| Reservation_holds_dates_and_a_second_overlapping_booking_is_refused | Second overlapping reservation throws a business error | Not executed – needs SQL Server |
| Concurrent_checkouts_for_the_same_dates_confirm_only_one | 6 parallel checkouts for the same dates → exactly 1 succeeds | Not executed – needs SQL Server |
| Same_idempotency_key_returns_the_same_booking | Double submit returns the same booking id | Not executed – needs SQL Server |
| Sandbox_payment_confirms_booking_records_5_percent_commission_earning_and_held_deposit | Booking Confirmed; commission 20 on 400; earning 380 Pending; deposit 1000 Held | Not executed – needs SQL Server |
| Owner_cancellation_refunds_everything_and_reverses_commission | Rental + deposit refunds queued and completed; net commission 0; earning Cancelled | Not executed – needs SQL Server |
| Audit_log_is_append_only | UPDATE/DELETE on AuditLogs fail | Not executed – needs SQL Server |
| Settings_are_seeded_with_defaults_and_commission_is_5_percent | All catalog settings present; commission 5%; VAT 5% | Not executed – needs SQL Server |

To run them: create a separate test database with the scripts in `/Database`, then
```
set RENTLY_TEST_CONNECTION=Server=.;Database=RentlyTest;Trusted_Connection=True;TrustServerCertificate=True
dotnet test Tests/Rently.IntegrationTests
```
Never point this at a production database: the tests create users, listings and bookings.

## Unresolved limitations

* No test has run against SQL Server. SQL syntax and column names were checked statically only (see QA-REPORT.md).
* No browser-based UI tests were run with real data.
* Stripe Test/Live mode was not exercised (no credentials); only the signature verification logic is unit-tested.
