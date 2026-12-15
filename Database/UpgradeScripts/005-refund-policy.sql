-- QA F-05: rewrite the Refund policy page with a clear, timing-based rules table (EN + AR).
-- Safe to re-run. Figures reflect the default business rules (free cancel 48h, 50% partial); the exact
-- amount for a specific booking is always shown before the customer confirms a cancellation.
SET NOCOUNT ON;

DECLARE @body NVARCHAR(MAX) = N'<h3>How refunds work</h3>
<p>Refunds are returned to the original payment method. Once approved, most refunds are issued within 1&ndash;2 business days; your bank may take a few more working days to show the money.</p>
<h3>Cancellations and rental refunds</h3>
<table><thead><tr><th>When you cancel</th><th>Rental refund</th><th>Refundable deposit</th></tr></thead><tbody>
<tr><td>48 hours or more before pickup</td><td>Full refund (100%)</td><td>Returned in full</td></tr>
<tr><td>Less than 48 hours before pickup</td><td>Half of the rental (50%)</td><td>Returned in full</td></tr>
<tr><td>After the pickup time</td><td>No refund</td><td>Returned after the rental, less any approved claims</td></tr>
<tr><td>Owner cancels, or the item is unavailable</td><td>Full refund (100%)</td><td>Returned in full</td></tr>
</tbody></table>
<p>The exact figures for your booking are always shown before you confirm a cancellation.</p>
<h3>Security deposit</h3>
<p>Your deposit is held separately from the rental and is not a charge. It is released after the item is returned and the claim window closes, minus any deductions approved through Rently&rsquo;s claims process.</p>
<h3>Damage or claims</h3>
<p>If a claim is opened, the deposit is held until Rently decides the claim. Both sides can add evidence, and the decision is explained to both. Any amount that is not deducted is released to you.</p>
<h3>Need help?</h3>
<p>Contact support with your booking reference and we&rsquo;ll walk you through it.</p>';

DECLARE @bodyAr NVARCHAR(MAX) = N'<h3>كيف تتم عمليات الاسترداد</h3>
<p>تُعاد المبالغ إلى وسيلة الدفع الأصلية. بعد الموافقة، تُصرف معظم المبالغ خلال يوم إلى يومي عمل؛ وقد يحتاج بنكك أياماً إضافية لإظهار المبلغ.</p>
<h3>الإلغاء واسترداد قيمة الإيجار</h3>
<table><thead><tr><th>وقت الإلغاء</th><th>استرداد الإيجار</th><th>مبلغ التأمين القابل للاسترداد</th></tr></thead><tbody>
<tr><td>قبل الاستلام بـ 48 ساعة أو أكثر</td><td>استرداد كامل (100%)</td><td>يُعاد بالكامل</td></tr>
<tr><td>قبل الاستلام بأقل من 48 ساعة</td><td>نصف قيمة الإيجار (50%)</td><td>يُعاد بالكامل</td></tr>
<tr><td>بعد موعد الاستلام</td><td>لا يوجد استرداد</td><td>يُعاد بعد الإيجار بعد خصم أي مطالبات معتمدة</td></tr>
<tr><td>إلغاء المالك أو عدم توفر الغرض</td><td>استرداد كامل (100%)</td><td>يُعاد بالكامل</td></tr>
</tbody></table>
<p>تظهر القيم الدقيقة لحجزك دائماً قبل تأكيد الإلغاء.</p>
<h3>مبلغ التأمين</h3>
<p>يُحتجز مبلغ التأمين بصورة منفصلة عن الإيجار وليس رسماً. يُعاد بعد إرجاع الغرض وانتهاء فترة المطالبة، مخصوماً منه أي خصومات معتمدة عبر عملية المطالبات في رنتلي.</p>
<h3>التلف والمطالبات</h3>
<p>عند فتح مطالبة، يبقى مبلغ التأمين محتجزاً حتى تبتّ رنتلي فيها. يمكن للطرفين إضافة الأدلة، ويُشرح القرار لكليهما. ويُعاد إليك أي مبلغ لم يُخصم.</p>';

UPDATE dbo.WebsitePages
SET Body = @body, BodyAr = @bodyAr,
    Intro = N'How cancellations, refunds and deposit returns work.',
    IntroAr = N'كيف يتم الإلغاء والاسترداد وإعادة مبالغ التأمين.',
    Version = Version + 1, UpdatedUtc = SYSUTCDATETIME(), UpdatedBy = N'System'
WHERE Slug = N'refund-policy';

PRINT 'Refund policy page updated.';

IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersions WHERE Version = 5) INSERT INTO dbo.SchemaVersions (Version, Description) VALUES (5, N'Refund policy page with timing rules table');
GO
