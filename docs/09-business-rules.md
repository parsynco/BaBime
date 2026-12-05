# فصل ۹ — قواعد کسب‌وکار و محاسبات

> **هشدار:** نرخ‌ها، ضرایب و درصدهای این فصل **پارامتر** هستند، نه ثابت کد. مقادیر نمونه از منابع عمومی گرفته شده و باید با تعرفه رسمی سال و رویه هر شرکت بیمه راستی‌آزمایی و در `rule_sets`/`tariffs` ثبت شوند.

## ۹.۱ اصل محاسبه

- تمام محاسبات **سمت سرور** و در Domain Layer انجام می‌شود؛ کلاینت هرگز مبلغ را محاسبه یا ارسال نمی‌کند.
- ورودی محاسبه: نتیجه استعلام‌ها + محصول/پوشش‌ها + تعرفه فعال + RuleSet فعال + تاریخ.
- خروجی محاسبه: `breakdown` کامل و قابل بازتولید (با `tariff_id` و `rule_set_version`).
- انواع مبلغ: `bigint` ریال. هیچ `float` در مسیر مالی استفاده نمی‌شود.

## ۹.۲ فرمول حق بیمه شخص ثالث

```text
premium_base        = تعرفه(سال, گروه خودرو, سقف تعهد, شرکت)       // از tariffs
discount_percent    = محاسبه تخفیف عدم خسارت (۹.۳)
claim_penalty       = محاسبه جریمه خسارت (۹.۴)
discount_amount     = round(premium_base × discount_percent / 100)
penalty_amount      = round(premium_base × claim_penalty / 100)
extras_amount       = Σ پوشش‌های انتخابی (حوادث راننده، مالی، ...)
levies_amount       = Σ عوارض قانونی/تنظیمی فعال برای سال
premium_payable     = premium_base − discount_amount + penalty_amount + extras_amount + levies_amount
total_amount        = round_to_nearest(premium_payable, rounding_unit)
```

| جزء | منبع | قابل تنظیم | توضیح |
| --- | --- | --- | --- |
| `premium_base` | `tariffs` | ✅ per شرکت/سال/گروه | مبنای تعرفه بیمه مرکزی و رویه شرکت |
| `discount_percent` | محاسبه ۹.۳ | ✅ سقف در RuleSet | حداکثر ۷۰٪ طبق چارچوب |
| `claim_penalty` | محاسبه ۹.۴ | ✅ نرخ در RuleSet | جایگزین یا مکمل حذف تخفیف |
| `extras_amount` | کاتالوگ پوشش‌ها | ✅ | انتخاب مشتری |
| `levies_amount` | جدول عوارض سال | ✅ | الزامات قانونی |
| `rounding_unit` | تنظیمات پلتفرم | ✅ | پیش‌فرض ۱٬۰۰۰ ریال |

قواعد اعتبارسنجی خروجی: `total_amount > 0`، جمع اجزا با کل برابر، `discount_percent ≤ discount_max_percent`.

## ۹.۳ محاسبه تخفیف عدم خسارت

```text
years_without_claim = تعداد سال‌های بیمه‌نامه متوالی بدون خسارت (تا سال قبل)
raw_discount = discount_start_percent + (years_without_claim − 1) × step_percent
               // step_percent پیش‌فرض ۵
raw_discount = clamp(raw_discount, 0, discount_max_percent)
effective_discount = min(raw_discount, discount_max_percent, 70)
```

| پارامتر | پیش‌فرض | توضیح |
| --- | --- | --- |
| `discount_start_percent` | ۲۵–۳۰ (per شرکت) | سال اول |
| `step_percent` | ۵ | هر سال بدون خسارت |
| `discount_max_percent` | ۶۰–۷۰ (per شرکت) | سقف |
| سقف قانونی | ۷۰ | سخت‌گیرانه‌تر از این مقدار اعمال نمی‌شود |

### انتقال تخفیف (VER-04)

```text
if relationship ∉ {self, spouse, parent, child}        → reject RELATIONSHIP_NOT_ALLOWED
if source.category ≠ target.category                   → reject VEHICLE_CATEGORY_MISMATCH
if transferor_has_previous_transfer                    → reject DISCOUNT_ALREADY_TRANSFERRED
if target.production_year < ruleset.min_vehicle_year   → reject VEHICLE_TOO_OLD
if target.value > ruleset.max_vehicle_value            → reject VEHICLE_VALUE_EXCEEDS_LIMIT
if age(target) > ruleset.max_vehicle_age_years         → reject VEHICLE_AGE_EXCEEDS_LIMIT
if ruleset.require_no_claim_on_target ∧ target.claims>0 → reject TARGET_HAS_CLAIMS
discount = min(transferor_discount, ruleset.discount_max_percent, 70)
```

- رابطه «self» یعنی انتقال به خودروی دیگر خودِ مالک؛ نیازی به تأیید نسبت ندارد اما سابقه انتقال باید بررسی شود.
- فوت مالک: مسیر ویژه با گواهی فوت و تأیید کارشناس؛ قاعده‌های سال/ارزش همچنان اعمال می‌شوند (ماده ۵).
- نتیجه هر بررسی در `validation_results` با `rule`, `passed`, `message` ذخیره می‌شود تا دلیل رد قابل نمایش و ممیزی باشد.

## ۹.۴ اثر خسارت

| وضعیت | اثر پیش‌فرض | قابل تنظیم |
| --- | --- | --- |
| بدون خسارت | افزایش تدریجی تخفیف (۹.۳) | ✅ |
| یک خسارت | حذف تخفیف یک سال / کاهش پله | ✅ |
| دو خسارت | کاهش بیشتر + بررسی دستی | ✅ |
| سه خسارت و بیشتر | `requires_review = true` + ارجاع به کارشناس | ✅ |

پیاده‌سازی به‌صورت تابع قطعی در Domain با تست واحد روی جدول موارد مرزی؛ هیچ قاعده‌ای در کنترلر یا فرانت نوشته نمی‌شود.

## ۹.۵ حق بیمه بدنه

```text
body_premium = vehicle_value × base_rate × age_factor × region_factor
               × (1 − no_claim_discount/100) × (1 − franchise_factor)
total_amount = round_to_nearest(body_premium + extras_amount, rounding_unit)
```

| پارامتر | توضیح | محل تعریف |
| --- | --- | --- |
| `vehicle_value` | ارزش توافقی/کارشناسی خودرو | ورودی پرونده |
| `base_rate` | نرخ پایه per شرکت | `tariffs` |
| `age_factor` | ضریب عمر خودرو | `tariffs` |
| `region_factor` | ضریب منطقه/ریسک | `tariffs` |
| `franchise_factor` | اثر فرانشیز انتخابی | `tariffs` |

قواعد خاص بیمه بدنه (نمونه‌های گزارش‌شده از البرز برای انتقال تخفیف: سال ساخت ۱۳۹۰+ و ارزش < ۱ میلیارد ریال → ۱۵٪؛ ۱۳۸۱+ و > ۱ میلیارد → ۲۵٪؛ ۲۰۰۵+ و > ۱۰ میلیارد → ۵۰٪) به‌صورت پله‌های RuleSet تعریف می‌شوند، نه شروط کد.

## ۹.۶ کارمزد کارگزاری (فقط گزارش، نه دریافت از مشتری)

```text
commission_amount = round(total_amount × commission_percent / 100)
```

| پارامتر | توضیح |
| --- | --- |
| `commission_percent` | per شرکت/محصول/سال؛ در `tariffs` |
| `commission_base` | مبلغ حق بیمه پرداختی (بدون عوارض، در صورت تعریف) |

- کارمزد در گزارش‌های مالی tenant و تطبیق با شرکت بیمه استفاده می‌شود.
- InsuHub از این کارمزد سهمی نمی‌گیرد (اصل فصل ۱۴).

## ۹.۷ شرایط صدور خودکار

سفارش فقط وقتی `auto_issued` می‌شود که **همه** شروط زیر برقرار باشند:

1. `verification_runs.decision = PROCEED`.
2. همه استعلام‌های الزامی `success` و در بازه اعتبار (VER-02 ≤ ۷۲ ساعت).
3. پرداخت `verified`.
4. `discount_transfer_requests.status = approved` (اگر انتقال تخفیف دارد).
5. `requires_review = false` (بدون خسارت سه‌گانه، بدون خودروی سرقتی/از رده خارج).
6. صدور از API شرکت بیمه امکان‌پذیر باشد (سلامت adapter).

در غیر این صورت → `pending_review` و تخصیص به کارشناس.

## ۹.۸ قواعد تخصیص کارشناس

| قاعده | جزئیات |
| --- | --- |
| دامنه | فقط کارشناسان `active` همان tenant |
| تخصص | انتقال تخفیف و ابطال فقط برای کارشناس دارای مجوز مربوط |
| بار کاری | انتخاب کم‌بارترین کارشناس (تعداد پرونده فعال) در بازه کاری |
| چرخش | در بار برابر، round-robin برای توزیع عادلانه |
| SLA | > ۳۰ دقیقه بدون اقدام → هشدار؛ > ۲ ساعت → ارجاع به سرپرست |
| بازتخصیص | فقط سرپرست/مدیر tenant؛ ثبت در `order_events` |
| خارج از ساعت کاری | پرونده در صف می‌ماند؛ مشتری پیام SLA واقعی می‌بیند |

الگوریتم:

```text
candidates = experts(tenant, active, has_permission(required_permission))
scored     = candidates.map(e => ({ e, load: active_orders(e), last_assigned: e.last_assigned_at }))
pick       = min_by(scored, [load, last_assigned])   // کم‌بارترین، قدیمی‌ترین تخصیص
```

## ۹.۹ قواعد زمانی و اعتبار

| مورد | مقدار پیش‌فرض |
| --- | --- |
| اعتبار Quote | ۱۵ دقیقه |
| اعتبار OTP | ۲ دقیقه |
| اعتبار نشست مشتری (access) | ۳۰ دقیقه (refresh ۳۰ روز) |
| اعتبار نتیجه VER-02 | ۷۲ ساعت |
| مهلت آپلود مدرک انتقال | ۷ روز |
| مهلت پرداخت سفارش | ۳۰ دقیقه پس از انتخاب Quote |

## ۹.۱۰ قواعد نمایش و گرد کردن

- نمایش مبلغ با جداکننده هزارگان و «ریال»؛ محاسبه همیشه با عدد صحیح.
- گرد کردن در پایان محاسبه، نه در میانه؛ تابع `roundHalfUp(amount / unit) * unit`.
- اختلاف گرد کردن در `breakdown.rounding_adjustment` ثبت می‌شود تا جمع اجزا با کل برابر بماند.
- درصدها با حداکثر دو رقم اعشار ذخیره و در نمایش گرد می‌شوند.

## ۹.۱۱ نمونه جدول آزمون محاسبه (Golden Tests)

| مورد | پایه | تخفیف | جریمه | اضافی | عوارض | انتظار |
| --- | --- | --- | --- | --- | --- | --- |
| سال اول، بدون سابقه | ۴۰٬۰۰۰٬۰۰۰ | ۰٪ | ۰٪ | ۲٬۰۰۰٬۰۰۰ | ۰ | ۴۲٬۰۰۰٬۰۰۰ |
| ۵ سال بدون خسارت (۳۰٪ شروع، ۵٪ پله) | ۴۰٬۰۰۰٬۰۰۰ | ۵۰٪ | ۰ | ۰ | ۰ | ۲۰٬۰۰۰٬۰۰۰ |
| سابقه ۱۰ سال، سقف ۷۰٪ | ۴۰٬۰۰۰٬۰۰۰ | ۷۰٪ | ۰ | ۰ | ۰ | ۱۲٬۰۰۰٬۰۰۰ |
| یک خسارت | ۴۰٬۰۰۰٬۰۰۰ | ۲۵٪ | ۰ | ۰ | ۰ | ۳۰٬۰۰۰٬۰۰۰ |
| انتقال تخفیف ۴۵٪ به خودروی واجد شرایط | ۴۰٬۰۰۰٬۰۰۰ | ۴۵٪ | ۰ | ۰ | ۰ | ۲۲٬۰۰۰٬۰۰۰ |
| انتقال تخفیف ۸۵٪ ادعاشده | ۴۰٬۰۰۰٬۰۰۰ | ۷۰٪ (سقف) | ۰ | ۰ | ۰ | ۱۲٬۰۰۰٬۰۰۰ |

این جدول مبنای تست واحد است و هر تغییر پارامتر باید آن را (با تأیید محصول) به‌روز کند.
