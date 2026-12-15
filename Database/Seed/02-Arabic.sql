/* Rently — Arabic content for the public site and the customer/member portals (admin stays English).
   Run after 01-Seed.sql. Safe to re-run: updates by key and inserts Arabic templates only if missing. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

UPDATE dbo.Categories SET NameAr = N'الإلكترونيات والأجهزة', DescriptionAr = N'أجهزة لابتوب ومنصات ألعاب وأجهزة عرض وأجهزة ذكية لرحلات العمل وعطلات الألعاب والعروض التقديمية.' WHERE Slug = N'electronics';
UPDATE s SET NameAr = N'أجهزة لابتوب' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'electronics' AND s.Slug = N'laptops';
UPDATE s SET NameAr = N'أجهزة لوحية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'electronics' AND s.Slug = N'tablets';
UPDATE s SET NameAr = N'منصات ألعاب' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'electronics' AND s.Slug = N'gaming-consoles';
UPDATE s SET NameAr = N'أجهزة عرض' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'electronics' AND s.Slug = N'projectors';
UPDATE s SET NameAr = N'طائرات مسيّرة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'electronics' AND s.Slug = N'drones';
UPDATE dbo.Categories SET NameAr = N'الكاميرات والتصوير', DescriptionAr = N'كاميرات وعدسات وإضاءة ومثبتات للتصوير والأعراس والسفر.' WHERE Slug = N'cameras';
UPDATE s SET NameAr = N'كاميرات بدون مرآة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'cameras' AND s.Slug = N'mirrorless-cameras';
UPDATE s SET NameAr = N'عدسات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'cameras' AND s.Slug = N'lenses';
UPDATE s SET NameAr = N'إضاءة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'cameras' AND s.Slug = N'lighting';
UPDATE s SET NameAr = N'مثبتات حركة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'cameras' AND s.Slug = N'gimbals';
UPDATE s SET NameAr = N'كاميرات أكشن' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'cameras' AND s.Slug = N'action-cameras';
UPDATE dbo.Categories SET NameAr = N'الأدوات والمعدات', DescriptionAr = N'مثاقب وغسالات ضغط ومولدات وسلالم للمهام التي تحتاجها مرة في السنة.' WHERE Slug = N'tools';
UPDATE s SET NameAr = N'أدوات كهربائية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'tools' AND s.Slug = N'power-tools';
UPDATE s SET NameAr = N'غسالات ضغط' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'tools' AND s.Slug = N'pressure-washers';
UPDATE s SET NameAr = N'سلالم' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'tools' AND s.Slug = N'ladders';
UPDATE s SET NameAr = N'مولدات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'tools' AND s.Slug = N'generators';
UPDATE s SET NameAr = N'أدوات الحديقة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'tools' AND s.Slug = N'garden-tools';
UPDATE dbo.Categories SET NameAr = N'الأثاث والأجهزة المنزلية', DescriptionAr = N'أثاث مؤقت للشقق الجديدة والضيوف والاحتياجات الموسمية.' WHERE Slug = N'furniture';
UPDATE s SET NameAr = N'كنب ومقاعد' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'furniture' AND s.Slug = N'sofas-seating';
UPDATE s SET NameAr = N'أسرّة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'furniture' AND s.Slug = N'beds';
UPDATE s SET NameAr = N'أجهزة المطبخ' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'furniture' AND s.Slug = N'kitchen-appliances';
UPDATE s SET NameAr = N'مبردات هواء' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'furniture' AND s.Slug = N'air-coolers';
UPDATE s SET NameAr = N'غسالات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'furniture' AND s.Slug = N'washing-machines';
UPDATE dbo.Categories SET NameAr = N'الرياضة واللياقة', DescriptionAr = N'دراجات وألواح تجديف ومعدات رياضية وأطقم غولف دون عناء التخزين.' WHERE Slug = N'sports';
UPDATE s SET NameAr = N'دراجات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'sports' AND s.Slug = N'bicycles';
UPDATE s SET NameAr = N'معدات رياضية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'sports' AND s.Slug = N'gym-equipment';
UPDATE s SET NameAr = N'رياضات مائية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'sports' AND s.Slug = N'water-sports';
UPDATE s SET NameAr = N'رياضات المضرب' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'sports' AND s.Slug = N'racket-sports';
UPDATE s SET NameAr = N'غولف' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'sports' AND s.Slug = N'golf';
UPDATE dbo.Categories SET NameAr = N'معدات المناسبات', DescriptionAr = N'أنظمة صوت وشاشات ومسارح ومقاعد للأعراس والإطلاقات والمجالس.' WHERE Slug = N'events';
UPDATE s SET NameAr = N'أنظمة صوت' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'events' AND s.Slug = N'sound-systems';
UPDATE s SET NameAr = N'مسارح' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'events' AND s.Slug = N'stages';
UPDATE s SET NameAr = N'خيام' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'events' AND s.Slug = N'tents';
UPDATE s SET NameAr = N'شاشات LED' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'events' AND s.Slug = N'led-screens';
UPDATE s SET NameAr = N'تأجير أثاث' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'events' AND s.Slug = N'furniture-hire';
UPDATE dbo.Categories SET NameAr = N'مستلزمات الحفلات', DescriptionAr = N'زينة وأكشاك تصوير ومعدات حفلات الأطفال للاحتفالات المنزلية.' WHERE Slug = N'party';
UPDATE s SET NameAr = N'زينة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'party' AND s.Slug = N'decor';
UPDATE s SET NameAr = N'ألعاب نطيطة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'party' AND s.Slug = N'bounce-houses';
UPDATE s SET NameAr = N'أدوات المائدة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'party' AND s.Slug = N'tableware';
UPDATE s SET NameAr = N'أكشاك تصوير' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'party' AND s.Slug = N'photo-booths';
UPDATE s SET NameAr = N'إضاءة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'party' AND s.Slug = N'lighting';
UPDATE dbo.Categories SET NameAr = N'الرحلات والتخييم', DescriptionAr = N'خيام وشوايات وأطقم جاهزة للصحراء للتخييم الشتوي في حتا وليوا.' WHERE Slug = N'outdoor';
UPDATE s SET NameAr = N'خيام' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'outdoor' AND s.Slug = N'tents';
UPDATE s SET NameAr = N'أطقم تخييم' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'outdoor' AND s.Slug = N'camping-kits';
UPDATE s SET NameAr = N'حافظات تبريد' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'outdoor' AND s.Slug = N'coolers';
UPDATE s SET NameAr = N'شوايات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'outdoor' AND s.Slug = N'bbq-grills';
UPDATE s SET NameAr = N'معدات الصحراء' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'outdoor' AND s.Slug = N'desert-gear';
UPDATE dbo.Categories SET NameAr = N'المركبات والتنقل', DescriptionAr = N'سكوترات كهربائية وعربات أطفال ووسائل مساعدة على التنقل وصناديق سقف.' WHERE Slug = N'vehicles';
UPDATE s SET NameAr = N'سكوترات كهربائية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'vehicles' AND s.Slug = N'e-scooters';
UPDATE s SET NameAr = N'وسائل مساعدة على التنقل' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'vehicles' AND s.Slug = N'mobility-aids';
UPDATE s SET NameAr = N'عربات أطفال' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'vehicles' AND s.Slug = N'strollers';
UPDATE s SET NameAr = N'إكسسوارات السيارات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'vehicles' AND s.Slug = N'car-accessories';
UPDATE s SET NameAr = N'صناديق السقف' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'vehicles' AND s.Slug = N'roof-boxes';
UPDATE dbo.Categories SET NameAr = N'الأزياء والإكسسوارات', DescriptionAr = N'ملابس المناسبات وحقائب مصممين وإكسسوارات لليلة مميزة.' WHERE Slug = N'fashion';
UPDATE s SET NameAr = N'ملابس سهرة' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'fashion' AND s.Slug = N'evening-wear';
UPDATE s SET NameAr = N'كندورة وعباية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'fashion' AND s.Slug = N'kandura-abaya';
UPDATE s SET NameAr = N'حقائب' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'fashion' AND s.Slug = N'bags';
UPDATE s SET NameAr = N'ساعات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'fashion' AND s.Slug = N'watches';
UPDATE s SET NameAr = N'مجوهرات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'fashion' AND s.Slug = N'jewellery';
UPDATE dbo.Categories SET NameAr = N'الآلات الموسيقية', DescriptionAr = N'جيتارات وأورغ وعود وأجهزة دي جي للتدريب أو العزف.' WHERE Slug = N'music';
UPDATE s SET NameAr = N'جيتارات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'music' AND s.Slug = N'guitars';
UPDATE s SET NameAr = N'أورغ' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'music' AND s.Slug = N'keyboards';
UPDATE s SET NameAr = N'عود' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'music' AND s.Slug = N'oud';
UPDATE s SET NameAr = N'طبول' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'music' AND s.Slug = N'drums';
UPDATE s SET NameAr = N'معدات دي جي' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'music' AND s.Slug = N'dj-equipment';
UPDATE dbo.Categories SET NameAr = N'معدات المكاتب', DescriptionAr = N'شاشات وطابعات وكراسي مريحة للمكاتب المؤقتة والمشاريع.' WHERE Slug = N'office';
UPDATE s SET NameAr = N'طابعات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'office' AND s.Slug = N'printers';
UPDATE s SET NameAr = N'شاشات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'office' AND s.Slug = N'monitors';
UPDATE s SET NameAr = N'مكاتب وكراسي' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'office' AND s.Slug = N'desks-chairs';
UPDATE s SET NameAr = N'أطقم الاجتماعات' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'office' AND s.Slug = N'conference-kits';
UPDATE s SET NameAr = N'آلات تمزيق الورق' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'office' AND s.Slug = N'shredders';
UPDATE dbo.Categories SET NameAr = N'أغراض أخرى', DescriptionAr = N'حقائب سفر ومستلزمات أطفال وكل ما يستحق الاستعارة بدلاً من الشراء.' WHERE Slug = N'other';
UPDATE s SET NameAr = N'مستلزمات الأطفال' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'other' AND s.Slug = N'baby-gear';
UPDATE s SET NameAr = N'معدات طبية' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'other' AND s.Slug = N'medical-equipment';
UPDATE s SET NameAr = N'حقائب سفر' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'other' AND s.Slug = N'luggage';
UPDATE s SET NameAr = N'موسمي' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'other' AND s.Slug = N'seasonal';
UPDATE s SET NameAr = N'متنوع' FROM dbo.Subcategories s JOIN dbo.Categories c ON c.CategoryId = s.CategoryId WHERE c.Slug = N'other' AND s.Slug = N'miscellaneous';

UPDATE dbo.WebsitePages SET TitleAr = N'عن رنتلي', IntroAr = N'رنتلي هو سوق الإيجار في الإمارات للأغراض اليومية.', BodyAr = N'<p>يربط رنتلي من يحتاج شيئاً ليوم أو أسبوع أو شهر بأعضاء موثّقين يملكونه، وبمخزون رنتلي الخاص المحفوظ والمُصان في مواقعنا.</p><h2>لماذا الإيجار</h2><p>معظم الكاميرات والأدوات والخيام وأطقم الحفلات تُستخدم بضع مرات في السنة فقط. الإيجار يوفّر المال والمساحة ويقلل الهدر.</p><h2>كيف نحافظ على الأمان</h2><ul><li>يتم التحقق من كل عضو بالهوية الإماراتية أو جواز السفر قبل نشر الإعلانات.</li><li>يتحقق المستأجرون من هويتهم قبل أول حجز.</li><li>تتولى رنتلي المدفوعات ومبالغ التأمين المستردة، ولا يتم الدفع نقداً.</li><li>يؤكد الطرفان الاستلام والإرجاع عبر التطبيق مع ملاحظات عن الحالة.</li></ul>' WHERE Slug = N'about';
UPDATE dbo.WebsitePages SET TitleAr = N'كيف يعمل', IntroAr = N'استأجر في أربع خطوات، أو اكسب من خلال عرض ما تملك.', BodyAr = N'<h2>للمستأجرين</h2><ol><li><strong>ابحث.</strong> ابحث حسب الفئة والإمارة والتواريخ.</li><li><strong>احجز وادفع.</strong> نحجز لك التواريخ أثناء الدفع. يُحتجز مبلغ التأمين بشكل منفصل ويُعاد بعد الإيجار.</li><li><strong>استلم.</strong> افحص الغرض وأكّد الاستلام من حسابك.</li><li><strong>أعِد.</strong> يؤكد المالك الإرجاع ويُفرج عن مبلغ التأمين بعد انتهاء فترة المطالبة.</li></ol><h2>للأعضاء</h2><ol><li>قدّم طلب العضوية وتحقق من هويتك.</li><li>اعرض أغراضك مع الصور والأسعار وأوقات الاستلام.</li><li>اقبل الحجوزات وسلّم الأغراض واستلمها عند الإرجاع.</li><li>اطلب تحويل أرباحك المتاحة إلى حسابك البنكي في الإمارات. تحتفظ رنتلي بعمولة على كل إيجار.</li></ol>' WHERE Slug = N'how-it-works';
UPDATE dbo.WebsitePages SET TitleAr = N'الشروط والأحكام', IntroAr = N'الاتفاقية بينك وبين رنتلي.', BodyAr = N'<h2>1. من نحن</h2><p>تشغّل رنتلي سوقاً إلكترونياً يؤجّر فيه الأعضاء ورنتلي الأغراض للعملاء في دولة الإمارات العربية المتحدة.</p><h2>2. الحسابات</h2><p>يجب أن يكون عمرك 18 عاماً أو أكثر وأن تقدّم معلومات صحيحة. أنت مسؤول عن النشاط في حسابك.</p><h2>3. الحجوزات</h2><p>يتأكد الحجز عند نجاح الدفع، وعند موافقة المالك إن لزم الأمر. تُعرض الأسعار والرسوم وضريبة القيمة المضافة ومبالغ التأمين قبل الدفع.</p><h2>4. مبالغ التأمين</h2><p>تحتجز رنتلي مبالغ التأمين وتعيدها بعد إرجاع الغرض، مخصوماً منها أي خصومات معتمدة وفق إجراءات المطالبات.</p><h2>5. الإلغاء والاسترداد</h2><p>راجع سياستي الإلغاء والاسترداد. يحق للمالك أو لرنتلي الإلغاء في حالات استثنائية، وعندها تحصل على استرداد كامل.</p><h2>6. العناية بالأغراض</h2><p>استخدم الأغراض للغرض المخصص لها وأعدها في الوقت المحدد نظيفة وكاملة. تُطبَّق رسوم التأخير بعد فترة السماح.</p><h2>7. المسؤولية</h2><p>رنتلي غير مسؤولة عن الخسائر غير المباشرة. لا شيء في هذه الشروط يحدّ من حقوقك بموجب قانون دولة الإمارات.</p><h2>8. القانون الحاكم</h2><p>تخضع هذه الشروط لقوانين دولة الإمارات العربية المتحدة.</p>' WHERE Slug = N'terms';
UPDATE dbo.WebsitePages SET TitleAr = N'سياسة الخصوصية', IntroAr = N'كيف نجمع بياناتك الشخصية ونستخدمها.', BodyAr = N'<h2>ما الذي نجمعه</h2><p>اسمك وبيانات التواصل ووثائق الهوية التي ترفعها وسجلات الحجوزات والمدفوعات والرسائل المرسلة عبر رنتلي وبيانات تقنية مثل عنوان IP.</p><h2>لماذا</h2><p>لإدارة الحجوزات والتحقق من الهوية ومنع الاحتيال ومعالجة المدفوعات والتحويلات والمبالغ المستردة وتقديم الدعم والوفاء بالالتزامات القانونية.</p><h2>المشاركة</h2><p>نشارك الحد الأدنى اللازم مع الطرف الآخر في الحجز (مثل موقع الاستلام بعد التأكيد) ومع مزودي الدفع والجهات الرسمية عند الطلب القانوني. لا نبيع البيانات الشخصية.</p><h2>الأمان</h2><p>تُحفظ وثائق الهوية بشكل خاص ولا يطّلع عليها إلا الموظفون المخوّلون. يتعامل مزوّد الدفع مع بيانات البطاقة ولا تخزنها رنتلي.</p><h2>حقوقك</h2><p>يمكنك الاطلاع على بياناتك أو تصحيحها أو طلب حذفها، مع مراعاة السجلات التي يجب علينا الاحتفاظ بها. تواصل معنا عبر صفحة الاتصال.</p>' WHERE Slug = N'privacy';
UPDATE dbo.WebsitePages SET TitleAr = N'سياسة الإيجار', IntroAr = N'قواعد كل إيجار على رنتلي.', BodyAr = N'<ul><li>استلم وأعد الغرض ضمن الأوقات المحددة في الحجز.</li><li>افحص الغرض عند الاستلام وسجّل أي ضرر موجود في التطبيق.</li><li>لا تُعِر الأغراض ولا تؤجرها لغيرك.</li><li>أعد الأغراض نظيفة ومع جميع ملحقاتها.</li><li>أبلغ عن المشكلات من خلال حجزك فور حدوثها.</li></ul>' WHERE Slug = N'rental-policy';
UPDATE dbo.WebsitePages SET TitleAr = N'سياسة الإلغاء', IntroAr = N'متى يمكنك الإلغاء وما الذي تسترده.', BodyAr = N'<p>ألغِ من صفحة الحجز. يُحسب المبلغ المسترد تلقائياً وفق القواعد السارية وقت الحجز:</p><ul><li>الإلغاء قبل الاستلام بوقت كافٍ: استرداد كامل للإيجار والرسوم.</li><li>الإلغاء قرب موعد الاستلام: استرداد جزئي للإيجار.</li><li>بعد موعد الاستلام: لا يوجد استرداد.</li></ul><p>يُعاد مبلغ التأمين كاملاً دائماً عند إلغاء الحجز. إذا ألغى المالك أو رنتلي، تحصل على استرداد كامل.</p>' WHERE Slug = N'cancellation-policy';
UPDATE dbo.WebsitePages SET TitleAr = N'سياسة الاسترداد', IntroAr = N'كيف يتم الإلغاء والاسترداد وإعادة مبالغ التأمين.', BodyAr = N'<h3>كيف تتم عمليات الاسترداد</h3><p>تُعاد المبالغ إلى وسيلة الدفع الأصلية. بعد الموافقة، تُصرف معظم المبالغ خلال يوم إلى يومي عمل؛ وقد يحتاج بنكك أياماً إضافية لإظهار المبلغ.</p><h3>الإلغاء واسترداد قيمة الإيجار</h3><table><thead><tr><th>وقت الإلغاء</th><th>استرداد الإيجار</th><th>مبلغ التأمين القابل للاسترداد</th></tr></thead><tbody><tr><td>قبل الاستلام بـ 48 ساعة أو أكثر</td><td>استرداد كامل (100%)</td><td>يُعاد بالكامل</td></tr><tr><td>قبل الاستلام بأقل من 48 ساعة</td><td>نصف قيمة الإيجار (50%)</td><td>يُعاد بالكامل</td></tr><tr><td>بعد موعد الاستلام</td><td>لا يوجد استرداد</td><td>يُعاد بعد الإيجار بعد خصم أي مطالبات معتمدة</td></tr><tr><td>إلغاء المالك أو عدم توفر الغرض</td><td>استرداد كامل (100%)</td><td>يُعاد بالكامل</td></tr></tbody></table><p>تظهر القيم الدقيقة لحجزك دائماً قبل تأكيد الإلغاء.</p><h3>مبلغ التأمين</h3><p>يُحتجز مبلغ التأمين بصورة منفصلة عن الإيجار وليس رسماً. يُعاد بعد إرجاع الغرض وانتهاء فترة المطالبة، مخصوماً منه أي خصومات معتمدة عبر عملية المطالبات في رنتلي.</p><h3>التلف والمطالبات</h3><p>عند فتح مطالبة، يبقى مبلغ التأمين محتجزاً حتى تبتّ رنتلي فيها. يمكن للطرفين إضافة الأدلة، ويُشرح القرار لكليهما. ويُعاد إليك أي مبلغ لم يُخصم.</p>' WHERE Slug = N'refund-policy';
UPDATE dbo.WebsitePages SET TitleAr = N'سياسة إعلانات الأعضاء', IntroAr = N'ما الذي يمكنك عرضه وكيف.', BodyAr = N'<ul><li>يجب أن تملك الغرض وأن يحق لك تأجيره.</li><li>يجب أن تُظهر الصور الغرض الفعلي. اذكر أي استهلاك أو أعطال.</li><li>يُمنع: الأسلحة والمواد الخطرة والبضائع المقلدة والأغراض التي تتطلب ترخيصاً لا تملكه وأي شيء مخالف لقوانين الإمارات.</li><li>حدّد مبلغ تأمين عادلاً يعكس قيمة الغرض.</li><li>حدّث تقويمك باستمرار واستجب للطلبات في الوقت المحدد.</li></ul>' WHERE Slug = N'member-listing-policy';
UPDATE dbo.WebsitePages SET TitleAr = N'مركز المساعدة', IntroAr = N'إجابات للمستأجرين والأعضاء.', BodyAr = N'<p>تصفح الأسئلة الشائعة أدناه أو تواصل معنا. لأي مشكلة في حجز، افتح الحجز من حسابك واختر <strong>الإبلاغ عن مشكلة</strong> ليصلنا كل التفاصيل.</p>' WHERE Slug = N'help-centre';
UPDATE dbo.HomepageSections SET TitleAr = N'استأجر. استخدم. أعِد.', SubtitleAr = N'كاميرات وأدوات وأطقم تخييم ومستلزمات حفلات في جميع أنحاء الإمارات — من أعضاء موثّقين ومن رنتلي.' WHERE SectionKey = N'hero';
UPDATE dbo.HomepageSections SET TitleAr = N'تصفح حسب الفئة', SubtitleAr = N'' WHERE SectionKey = N'categories';
UPDATE dbo.HomepageSections SET TitleAr = N'إيجارات مميزة', SubtitleAr = N'مختارة بعناية من فريق رنتلي.' WHERE SectionKey = N'featured';
UPDATE dbo.HomepageSections SET TitleAr = N'أغراض مملوكة لرنتلي', SubtitleAr = N'محفوظة ومنظفة ومفحوصة من قبل رنتلي.' WHERE SectionKey = N'rently';
UPDATE dbo.HomepageSections SET TitleAr = N'كيف يعمل رنتلي', SubtitleAr = N'' WHERE SectionKey = N'how';
UPDATE dbo.HomepageSections SET TitleAr = N'اكسب مما تملك', SubtitleAr = N'كن عضواً واعرض الأغراض التي لا تستخدمها يومياً.' WHERE SectionKey = N'members';
UPDATE dbo.HomepageSections SET TitleAr = N'أسئلة', SubtitleAr = N'' WHERE SectionKey = N'faq';

UPDATE dbo.Faq SET QuestionAr = N'كيف أحجز غرضاً؟', AnswerAr = N'اختر التواريخ في صفحة الغرض وراجع تفاصيل السعر ثم ادفع. نحجز لك التواريخ لبضع دقائق أثناء الدفع.' WHERE Question = N'How do I book an item?';
UPDATE dbo.Faq SET QuestionAr = N'ما الوثائق المطلوبة؟', AnswerAr = N'الهوية الإماراتية (الوجهان) أو جواز سفر مع تأشيرة إماراتية سارية، إضافة إلى صورة شخصية. تتطلب المركبات أيضاً رخصة قيادة إماراتية سارية. يتحقق الموظفون من الوثائق قبل أول حجز.' WHERE Question = N'What documents do I need?';
UPDATE dbo.Faq SET QuestionAr = N'كيف يعمل مبلغ التأمين؟', AnswerAr = N'يُحتجز مبلغ التأمين بشكل منفصل عن سعر الإيجار. بعد إرجاع الغرض يُفرج عنه تلقائياً عند انتهاء فترة المطالبة، ما لم يفتح المالك مطالبة.' WHERE Question = N'How does the security deposit work?';
UPDATE dbo.Faq SET QuestionAr = N'ماذا لو تأخرت في الإرجاع؟', AnswerAr = N'هناك فترة سماح قصيرة، ثم تُطبَّق رسوم تأخير بالساعة حتى حد يومي أقصى. تُخصم الرسوم من مبلغ التأمين.' WHERE Question = N'What if I return late?';
UPDATE dbo.Faq SET QuestionAr = N'ما طرق الدفع المقبولة؟', AnswerAr = N'البطاقات عبر صفحة الدفع الآمنة لمزوّد الدفع. لا ترى رنتلي رقم بطاقتك ولا تخزّنه.' WHERE Question = N'Which payment methods do you accept?';
UPDATE dbo.Faq SET QuestionAr = N'متى أحصل على المبلغ المسترد؟', AnswerAr = N'تُرسل المبالغ المستردة بمجرد معالجة الإلغاء. عادة ما تستغرق البنوك من 5 إلى 10 أيام عمل لإظهارها.' WHERE Question = N'When will I get my refund?';
UPDATE dbo.Faq SET QuestionAr = N'كيف أصبح عضواً؟', AnswerAr = N'قدّم الطلب من حسابك باسم العرض ومنطقة الاستلام والهوية ورقم الآيبان. نراجع الطلبات عادة خلال يوم واحد.' WHERE Question = N'How do I become a member?';
UPDATE dbo.Faq SET QuestionAr = N'كم عمولة رنتلي؟', AnswerAr = N'نسبة من قيمة إيجار الأغراض المملوكة للأعضاء، تظهر في أرباحك قبل القبول. لا تُحتسب عمولة على مبالغ التأمين.' WHERE Question = N'How much commission does Rently charge?';
UPDATE dbo.Faq SET QuestionAr = N'متى يمكنني سحب أرباحي؟', AnswerAr = N'تصبح الأرباح متاحة بعد إرجاع الغرض وانتهاء فترة المطالبة. اطلب تحويلها إلى رقم الآيبان الإماراتي من بوابة الأعضاء.' WHERE Question = N'When can I withdraw my earnings?';
UPDATE dbo.Faq SET QuestionAr = N'ماذا لو تضرر الغرض؟', AnswerAr = N'افتح مطالبة من الحجز مع الصور. تراجع رنتلي أدلة الطرفين وتقرر المبلغ الذي يُخصم من التأمين، إن وُجد.' WHERE Question = N'What if an item is damaged?';
UPDATE dbo.FooterLinks SET LabelAr = N'تصفح الإيجارات' WHERE Label = N'Browse rentals';
UPDATE dbo.FooterLinks SET LabelAr = N'جميع الفئات' WHERE Label = N'All categories';
UPDATE dbo.FooterLinks SET LabelAr = N'كن عضواً' WHERE Label = N'Become a member';
UPDATE dbo.FooterLinks SET LabelAr = N'سياسة إعلانات الأعضاء' WHERE Label = N'Member listing policy';
UPDATE dbo.FooterLinks SET LabelAr = N'كيف يعمل' WHERE Label = N'How it works';
UPDATE dbo.FooterLinks SET LabelAr = N'مركز المساعدة' WHERE Label = N'Help centre';
UPDATE dbo.FooterLinks SET LabelAr = N'اتصل بنا' WHERE Label = N'Contact us';
UPDATE dbo.FooterLinks SET LabelAr = N'من نحن' WHERE Label = N'About us';
UPDATE dbo.FooterLinks SET LabelAr = N'الشروط والأحكام' WHERE Label = N'Terms and conditions';
UPDATE dbo.FooterLinks SET LabelAr = N'سياسة الخصوصية' WHERE Label = N'Privacy policy';
UPDATE dbo.FooterLinks SET LabelAr = N'سياسة الإيجار' WHERE Label = N'Rental policy';
UPDATE dbo.FooterLinks SET LabelAr = N'سياسة الإلغاء' WHERE Label = N'Cancellation policy';
UPDATE dbo.FooterLinks SET LabelAr = N'سياسة الاسترداد' WHERE Label = N'Refund policy';

/* Arabic notification templates (used when the user's preferred language is Arabic) */
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'account.verify_email' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'account.verify_email', N'Email', N'Customer', N'ar', N'account.verify_email (Arabic)', N'أكّد بريدك الإلكتروني في {{site_name}}', N'مرحباً {{name}}،

أكّد بريدك الإلكتروني لبدء الاستئجار:
{{link}}

تنتهي صلاحية الرابط خلال 48 ساعة. إذا لم تنشئ حساباً، تجاهل هذه الرسالة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'account.password_reset' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'account.password_reset', N'Email', N'Customer', N'ar', N'account.password_reset (Arabic)', N'إعادة تعيين كلمة المرور في {{site_name}}', N'مرحباً {{name}}،

استخدم هذا الرابط لاختيار كلمة مرور جديدة:
{{link}}

تنتهي صلاحيته خلال 60 دقيقة. إذا لم تطلب ذلك، تجاهل هذه الرسالة وستبقى كلمة المرور كما هي.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'account.mobile_otp' AND Channel = N'SMS' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'account.mobile_otp', N'SMS', N'Customer', N'ar', N'account.mobile_otp (Arabic)', N'', N'رمز {{site_name}} الخاص بك هو {{code}}. تنتهي صلاحيته خلال 10 دقائق. لا تشاركه مع أحد.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.confirmed' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'Email', N'Customer', N'ar', N'booking.confirmed (Arabic)', N'تم تأكيد الحجز {{booking_ref}}', N'مرحباً {{name}}،

تم تأكيد حجزك {{booking_ref}} لـ {{item}}.
الاستلام: {{pickup}}
الإرجاع: {{return}}
المبلغ المدفوع: {{total}}

تفاصيل الاستلام في حسابك: {{site_url}}/customer/bookings', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.confirmed' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'In-app', N'Customer', N'ar', N'booking.confirmed (Arabic)', N'تم تأكيد الحجز {{booking_ref}}', N'{{item}} – الاستلام {{pickup}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.confirmed' AND Channel = N'SMS' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.confirmed', N'SMS', N'Customer', N'ar', N'booking.confirmed (Arabic)', N'', N'{{site_name}}: تم تأكيد الحجز {{booking_ref}}. الاستلام {{pickup}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.requested' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.requested', N'Email', N'Customer', N'ar', N'booking.requested (Arabic)', N'تم إرسال الطلب {{booking_ref}} إلى المالك', N'مرحباً {{name}}،

تم حجز دفعتك وإرسال طلبك لـ {{item}} إلى المالك. إذا لم يقبله في الوقت المحدد، تحصل على استرداد كامل تلقائياً.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.requested' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.requested', N'In-app', N'Customer', N'ar', N'booking.requested (Arabic)', N'تم إرسال الطلب {{booking_ref}} إلى المالك', N'بانتظار موافقة المالك.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.request_received' AND Channel = N'Email' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.request_received', N'Email', N'Member', N'ar', N'booking.request_received (Arabic)', N'طلب جديد {{booking_ref}} لـ {{item}}', N'مرحباً {{name}}،

لديك طلب حجز جديد لـ {{item}}.
الاستلام: {{pickup}}
الإرجاع: {{return}}

اقبل الطلب أو ارفضه من هنا: {{site_url}}/member/bookings', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.request_received' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.request_received', N'In-app', N'Member', N'ar', N'booking.request_received (Arabic)', N'طلب جديد {{booking_ref}}', N'{{item}} – من {{pickup}} إلى {{return}}. رد قبل انتهاء المهلة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.new_for_owner' AND Channel = N'Email' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.new_for_owner', N'Email', N'Member', N'ar', N'booking.new_for_owner (Arabic)', N'حجز جديد {{booking_ref}} لـ {{item}}', N'مرحباً {{name}}،

تم حجز {{item}}.
الاستلام: {{pickup}}
الإرجاع: {{return}}

التفاصيل: {{site_url}}/member/bookings', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.new_for_owner' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.new_for_owner', N'In-app', N'Member', N'ar', N'booking.new_for_owner (Arabic)', N'حجز جديد {{booking_ref}}', N'{{item}} – من {{pickup}} إلى {{return}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.rejected' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rejected', N'Email', N'Customer', N'ar', N'booking.rejected (Arabic)', N'تم رفض الطلب {{booking_ref}}', N'مرحباً {{name}}،

لم يتمكن المالك من قبول طلبك لـ {{item}}: {{reason}}
الاسترداد الكامل في الطريق إليك.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.rejected' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.rejected', N'In-app', N'Customer', N'ar', N'booking.rejected (Arabic)', N'تم رفض الطلب {{booking_ref}}', N'الاسترداد الكامل في الطريق إليك. السبب: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.expired_refunded' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.expired_refunded', N'In-app', N'Customer', N'ar', N'booking.expired_refunded (Arabic)', N'تعذّر تأكيد الحجز {{booking_ref}}', N'يتم استرداد أي مبلغ مدفوع بالكامل.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.expired_refunded' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.expired_refunded', N'Email', N'Customer', N'ar', N'booking.expired_refunded (Arabic)', N'تعذّر تأكيد الحجز {{booking_ref}}', N'مرحباً {{name}}،

تعذّر تأكيد الحجز {{booking_ref}}. يتم استرداد أي مبلغ مدفوع بالكامل.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.ready' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.ready', N'In-app', N'Customer', N'ar', N'booking.ready (Arabic)', N'{{item}} جاهز للاستلام', N'الحجز {{booking_ref}} – الاستلام {{pickup}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.cancelled' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled', N'Email', N'Customer', N'ar', N'booking.cancelled (Arabic)', N'تم إلغاء الحجز {{booking_ref}}', N'مرحباً {{name}}،

تم إلغاء الحجز {{booking_ref}} لـ {{item}} ({{reason}}).
المبلغ المسترد شاملاً التأمين: {{refund}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.cancelled' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled', N'In-app', N'Customer', N'ar', N'booking.cancelled (Arabic)', N'تم إلغاء الحجز {{booking_ref}}', N'المبلغ المسترد شاملاً التأمين: {{refund}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.cancelled_owner' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.cancelled_owner', N'In-app', N'Member', N'ar', N'booking.cancelled_owner (Arabic)', N'تم إلغاء الحجز {{booking_ref}}', N'{{item}} – {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.returned' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.returned', N'In-app', N'Customer', N'ar', N'booking.returned (Arabic)', N'تم تأكيد إرجاع {{item}}', N'الحجز {{booking_ref}}. يُفرج عن مبلغ التأمين بعد فترة المطالبة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.overdue' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue', N'In-app', N'Customer', N'ar', N'booking.overdue (Arabic)', N'{{item}} متأخر', N'يرجى إرجاعه الآن. تُطبَّق رسوم التأخير.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.overdue' AND Channel = N'SMS' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue', N'SMS', N'Customer', N'ar', N'booking.overdue (Arabic)', N'', N'{{site_name}}: {{item}} ({{booking_ref}}) متأخر. يرجى إرجاعه الآن – تُطبَّق رسوم التأخير.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'booking.overdue_owner' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'booking.overdue_owner', N'In-app', N'Member', N'ar', N'booking.overdue_owner (Arabic)', N'لم يتم إرجاع {{item}}', N'الحجز {{booking_ref}} متأخر. قمنا بتذكير المستأجر.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'extension.requested' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'extension.requested', N'In-app', N'Member', N'ar', N'extension.requested (Arabic)', N'طلب تمديد للحجز {{booking_ref}}', N'موعد الإرجاع الجديد {{new_return}}. اقبل أو ارفض.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'extension.approved' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'extension.approved', N'In-app', N'Customer', N'ar', N'extension.approved (Arabic)', N'تمت الموافقة على التمديد – ادفع {{amount}}', N'ادفع لتأكيد موعد الإرجاع الجديد للحجز {{booking_ref}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'extension.rejected' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'extension.rejected', N'In-app', N'Customer', N'ar', N'extension.rejected (Arabic)', N'تم رفض التمديد للحجز {{booking_ref}}', N'{{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'extension.paid' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'extension.paid', N'In-app', N'Member', N'ar', N'extension.paid (Arabic)', N'تم تأكيد التمديد للحجز {{booking_ref}}', N'موعد الإرجاع الجديد {{new_return}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'deposit.released' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'deposit.released', N'In-app', N'Customer', N'ar', N'deposit.released (Arabic)', N'تمت تسوية مبلغ التأمين للحجز {{booking_ref}}', N'تم الإفراج عن {{released}}، والخصم {{deducted}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'refund.completed' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'refund.completed', N'In-app', N'Customer', N'ar', N'refund.completed (Arabic)', N'تم إرسال المبلغ {{amount}}', N'الحجز {{booking_ref}}. قد تستغرق البنوك بضعة أيام لإظهاره.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'refund.completed' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'refund.completed', N'Email', N'Customer', N'ar', N'refund.completed (Arabic)', N'تم إرسال المبلغ {{amount}}', N'مرحباً {{name}}،

أرسلنا مبلغ {{amount}} للحجز {{booking_ref}}. قد تستغرق البنوك بضعة أيام عمل لإظهاره.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'payout.completed' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'payout.completed', N'In-app', N'Member', N'ar', N'payout.completed (Arabic)', N'تم إرسال الدفعة {{payout_ref}}', N'{{amount}} – المرجع البنكي {{reference}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'payout.completed' AND Channel = N'Email' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'payout.completed', N'Email', N'Member', N'ar', N'payout.completed (Arabic)', N'تم إرسال الدفعة {{payout_ref}}', N'مرحباً {{name}}،

أرسلنا {{amount}} إلى حسابك البنكي. المرجع: {{reference}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'payout.failed' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'payout.failed', N'In-app', N'Member', N'ar', N'payout.failed (Arabic)', N'الدفعة {{payout_ref}} لم تكتمل', N'{{reason}} أُعيد المبلغ إلى رصيدك المتاح.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'payout.updated' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'payout.updated', N'In-app', N'Member', N'ar', N'payout.updated (Arabic)', N'تم تحديث الدفعة {{payout_ref}}', N'', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'dispute.opened_against' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.opened_against', N'In-app', N'Customer', N'ar', N'dispute.opened_against (Arabic)', N'تم فتح مطالبة على الحجز {{booking_ref}}', N'{{type}}. أضف وجهة نظرك والأدلة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'dispute.opened_against' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.opened_against', N'In-app', N'Member', N'ar', N'dispute.opened_against (Arabic)', N'تم فتح مطالبة على الحجز {{booking_ref}}', N'{{type}}. أضف وجهة نظرك والأدلة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'dispute.resolved' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.resolved', N'In-app', N'Customer', N'ar', N'dispute.resolved (Arabic)', N'تم البت في المطالبة {{dispute_ref}}', N'{{decision}}: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'dispute.resolved' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'dispute.resolved', N'In-app', N'Member', N'ar', N'dispute.resolved (Arabic)', N'تم البت في المطالبة {{dispute_ref}}', N'{{decision}}: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'reminder.pickup' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup', N'In-app', N'Customer', N'ar', N'reminder.pickup (Arabic)', N'موعد الاستلام قريب: {{item}}', N'{{pickup}} – الحجز {{booking_ref}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'reminder.pickup' AND Channel = N'SMS' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup', N'SMS', N'Customer', N'ar', N'reminder.pickup (Arabic)', N'', N'{{site_name}}: استلام {{item}} في {{pickup}} ({{booking_ref}}).', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'reminder.pickup_owner' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.pickup_owner', N'In-app', N'Member', N'ar', N'reminder.pickup_owner (Arabic)', N'موعد التسليم قريب: {{item}}', N'{{pickup}} – الحجز {{booking_ref}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'reminder.return' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.return', N'In-app', N'Customer', N'ar', N'reminder.return (Arabic)', N'موعد الإرجاع: {{item}}', N'{{return}} – الحجز {{booking_ref}}.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'reminder.return' AND Channel = N'SMS' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'reminder.return', N'SMS', N'Customer', N'ar', N'reminder.return (Arabic)', N'', N'{{site_name}}: يرجى إرجاع {{item}} بحلول {{return}} ({{booking_ref}}).', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'member.approved' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'member.approved', N'In-app', N'Customer', N'ar', N'member.approved (Arabic)', N'أصبحت عضواً في رنتلي', N'ابدأ بعرض أغراضك من بوابة الأعضاء.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'member.approved' AND Channel = N'Email' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'member.approved', N'Email', N'Customer', N'ar', N'member.approved (Arabic)', N'مرحباً بك في أعضاء {{site_name}}', N'مرحباً {{name}}،

تمت الموافقة على طلبك. ابدأ بعرض أغراضك: {{site_url}}/member', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'member.rejected' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'member.rejected', N'In-app', N'Customer', N'ar', N'member.rejected (Arabic)', N'تم رفض طلب العضوية', N'{{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'member.info_requested' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'member.info_requested', N'In-app', N'Customer', N'ar', N'member.info_requested (Arabic)', N'نحتاج معلومات إضافية لطلب العضوية', N'{{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'listing.approved' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'listing.approved', N'In-app', N'Member', N'ar', N'listing.approved (Arabic)', N'{{item}} منشور الآن', N'تم نشر إعلانك.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'listing.rejected' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'listing.rejected', N'In-app', N'Member', N'ar', N'listing.rejected (Arabic)', N'لم تتم الموافقة على {{item}}', N'{{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'listing.status_changed' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'listing.status_changed', N'In-app', N'Member', N'ar', N'listing.status_changed (Arabic)', N'تم تغيير حالة {{item}}', N'غيّرت Rently حالة إعلانك. السبب: {{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'message.new' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'message.new', N'In-app', N'Customer', N'ar', N'message.new (Arabic)', N'رسالة جديدة من {{from}}', N'{{preview}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'message.new' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'message.new', N'In-app', N'Member', N'ar', N'message.new (Arabic)', N'رسالة جديدة من {{from}}', N'{{preview}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'review.received' AND Channel = N'In-app' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'review.received', N'In-app', N'Member', N'ar', N'review.received (Arabic)', N'تقييم جديد بـ {{rating}} نجوم', N'{{headline}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'document.verified' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'document.verified', N'In-app', N'Customer', N'ar', N'document.verified (Arabic)', N'تم التحقق من هويتك', N'يمكنك الآن حجز الأغراض.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'document.rejected' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'document.rejected', N'In-app', N'Customer', N'ar', N'document.rejected (Arabic)', N'لم يتم قبول وثيقة الهوية', N'{{reason}} يرجى رفع وثيقة جديدة.', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'account.status_changed' AND Channel = N'In-app' AND Audience = N'Customer' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'account.status_changed', N'In-app', N'Customer', N'ar', N'account.status_changed (Arabic)', N'حالة حسابك الآن {{status}}', N'{{reason}}', N'System');
IF NOT EXISTS (SELECT 1 FROM dbo.NotificationTemplates WHERE EventKey = N'account.bank_changed' AND Channel = N'Email' AND Audience = N'Member' AND Language = N'ar')
    INSERT INTO dbo.NotificationTemplates (EventKey, Channel, Audience, Language, Name, Subject, Body, UpdatedBy) VALUES (N'account.bank_changed', N'Email', N'Member', N'ar', N'account.bank_changed (Arabic)', N'تم تغيير حساب الدفعات في {{site_name}}', N'مرحباً {{name}}،

تم تغيير الحساب البنكي لدفعاتك إلى آيبان ينتهي بـ {{last4}}. لأمانك، تتوقف الدفعات لبضعة أيام.

إذا لم تقم بهذا التغيير، تواصل معنا فوراً على {{support_email}}.', N'System');

COMMIT TRANSACTION;
PRINT 'Rently Arabic content loaded.';
