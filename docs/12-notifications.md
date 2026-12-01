# فصل ۱۲ — اعلان‌ها و پیام‌ها

## ۱۲.۱ اصول

- اعلان‌ها از **رویدادهای دامنه** (Outbox) تولید می‌شوند، نه از کنترلرها.
- ارسال **async** و idempotent؛ شکست ارسال هرگز تراکنش اصلی را برنمی‌گرداند.
- متن پیام‌ها سراسری و ثابت است (FR-UX-001)؛ فقط نام برند و لوگو از tenant می‌آید.
- هیچ پیامکی حاوی کد ملی کامل، شماره کارت یا اطلاعات حساس نیست.

## ۱۲.۲ کانال‌ها

| کانال | استفاده | تحویل | وضعیت |
| --- | --- | --- | --- |
| SMS | OTP، رویدادهای عملیاتی | provider adapter (پیش‌فرض mock؛ `farazsms`/`iranpayamak` برای FarazSMS/IranPayamak Open API) | P0 |

پیاده‌سازی پیشنهادی: `IFarazSmsService` در Application (پترن/کلیدواژه/Peer-to-Peer/نمونه، موجودی، پروفایل، خطوط، پترن‌ها، گزارش ارسال، صندوق ورودی) با پیاده‌سازی `FarazSmsService` در Infrastructure (هدر `Api-Key`، بدنه snake_case، تلاش مجدد با backoff). تنظیمات در `Sms:*` (`Provider`, `ApiKey`, `Sender`, `OtpPatternCode`, `OtpPatternVariable`, `NumberFormat`).
| Email | بیمه‌نامه، رسید، صورتحساب، دعوت | SMTP/SaaS adapter | P1 |
| In-app | کاربران کارگزاری و پلتفرم | جدول `notifications` | P1 |
| Webhook (اختیاری tenant) | یکپارچگی مشتریان بزرگ | HMAC | P2 |

## ۱۲.۳ کاتالوگ رویدادها و قالب‌ها

| شناسه | رویداد | گیرنده | کانال | متن/متغیرها | زمان |
| --- | --- | --- | --- | --- | --- |
| N-01 | `otp.requested` | مشتری/کارمند | SMS | کد ۵ رقمی، اعتبار ۲ دقیقه | فوری |
| N-02 | `verification.completed` | مشتری | In-app/پیامک | نتیجه استعلام، لینک ادامه | فوری |
| N-03 | `verification.review_required` | مشتری | SMS | «پرونده شما در حال بررسی است»، کد پیگیری | فوری |
| N-04 | `payment.verified` | مشتری | SMS + Email | مبلغ، شماره پیگیری، لینک رسید | فوری |
| N-05 | `payment.failed` | مشتری | SMS | دلیل عمومی، لینک تلاش مجدد | فوری |
| N-06 | `order.assigned_expert` | کارشناس | In-app | کد پرونده، اولویت | فوری |
| N-07 | `order.documents_requested` | مشتری | SMS + Email | فهرست مدارک، مهلت | فوری |
| N-08 | `order.approved` | مشتری | SMS | «در حال صدور» | فوری |
| N-09 | `order.rejected` | مشتری | SMS + Email | دلیل استاندارد + مسیر اعتراض | فوری |
| N-10 | `policy.issued` | مشتری | SMS + Email | شماره بیمه‌نامه، لینک PDF | فوری |
| N-11 | `policy.cancelled` | مشتری | SMS + Email | دلیل، وضعیت بازگشت وجه | فوری |
| N-12 | `discount_transfer.pending_review` | کارشناس/مشتری | In-app/SMS | وضعیت، مدارک ناقص | فوری |
| N-13 | `discount_transfer.approved/rejected` | مشتری | SMS | نتیجه + دلیل | فوری |
| N-14 | `discount_transfer.expiring` | مشتری | SMS | «۲ روز تا انقضای درخواست» | T−۲ روز |
| N-15 | `tenant.user_invited` | کاربر جدید | Email | لینک دعوت (۷۲ ساعت) | فوری |
| N-16 | `tenant.suspended` | مدیر tenant | Email + In-app | دلیل، مسیر پرداخت | فوری |
| N-17 | `subscription.expiring` | مدیر tenant | Email | ۳۰/۱۴/۷ روز | زمان‌بندی |
| N-18 | `usage.threshold` | مدیر tenant | Email + In-app | ۸۰٪ / ۱۰۰٪ سقف | لحظه عبور |
| N-19 | `invoice.issued` | مدیر/مالی | Email | مبلغ، مهلت ۷ روز، لینک پرداخت | ماهانه |
| N-20 | `integration.degraded` | تیم عملیات | Email/Slack | نام Adapter، نرخ خطا | آستانه |
| N-21 | `sla.overdue` | سرپرست | In-app | پرونده‌های > ۳۰ دقیقه | دوره‌ای |
| N-22 | `customer.discount_certificate` | مشتری | Email | گواهی حفظ تخفیف (PDF) | پس از صدور |

## ۱۲.۴ ساختار قالب

```text
notification_templates {
  code: varchar(50) PK        // N-10
  channel: sms | email | inapp
  subject: text               // ایمیل
  body: text                  // با متغیرهای {{...}}
  variables: jsonb            // schema متغیرهای مجاز
  is_active: boolean
  version: int
}
```

- متغیرهای مجاز در `variables` تعریف می‌شوند؛ متغیر ناشناخته → ارسال مسدود و خطای عملیاتی.
- پیش‌نمایش قالب در پنل مدیر کل (FR-NOTIF-006).
- تغییر قالب، نسخه جدید می‌سازد و در Audit ثبت می‌شود.

## ۱۲.۵ سیاست ارسال و تلاش مجدد

| وضعیت | رفتار |
| --- | --- |
| موفق | ثبت `sent` + شناسه provider |
| خطای گذرا | ۳ تلاش با backoff (۱، ۵، ۱۵ دقیقه) |
| خطای دائمی (شماره نامعتبر، بلاک) | `failed` + ثبت دلیل، بدون تلاش بیشتر |
| صف پر / provider down | صف پایا، Circuit Breaker، هشدار عملیاتی |
| تکرار رویداد | dedupe با `(event_id, channel, recipient)` در ۲۴ ساعت |
| OTP | هرگز retry خودکار؛ ارسال مجدد فقط با درخواست کاربر و نرخ محدود |

## ۱۲.۶ قواعد تجربه و انطباق

- پیامک تبلیغاتی نیازمند رضایت صریح است؛ پیامک‌های عملیاتی (OTP، وضعیت سفارش) خارج از این قاعده‌اند.
- ساعت ارسال پیامک غیر OTP: ۸ تا ۲۲ (به‌جز رویدادهای فوری که مشتری منتظر است).
- هر پیامک باید «نام برند tenant» + «کد پیگیری» یا «لینک» داشته باشد؛ بدون لینک کوتاه ناشناس.
- متن‌ها فارسی روان، کوتاه و بدون اصطلاح فنی؛ حداکثر ۲ پیامک برای هر بخش فرآیند.
- امکان بررسی وضعیت تحویل در پنل مدیر کل برای پشتیبانی (FR-NOTIF-004).

## ۱۲.۷ نیازمندی‌های مرتبط

FR-NOTIF-001..006 (فصل ۵)، FR-POL-004 (ارسال بیمه‌نامه)، FR-BIZ-004/014 (هشدارها).
