# فصل ۸ — طراحی API

## ۸.۱ اصول

| اصل | جزئیات |
| --- | --- |
| سبک | REST + JSON؛ نسخه در مسیر: `/api/v1` |
| منبع‌محور | `/orders/{id}/events` نه `/getOrderEvents` |
| قرارداد | OpenAPI 3.1 تولیدشده از کد؛ همان قرارداد مبنای تولید کلاینت فرانت |
| اعتبارسنجی | **FluentValidation** در Application (و DataAnnotation در مدل‌های Razor)؛ خطای ساختاری `422` با `ValidationProblemDetails` |
| اعتبارسنجی کسب‌وکار | `409`/`400` با کد خطای مشخص (فصل ۱۳) |
| Idempotency | هدر `Idempotency-Key` برای همه `POST`های مالی/ایجاد سفارش |
| زمان | ISO-8601 با منطقه `Asia/Tehran` در پاسخ؛ نمایش شمسی در کلاینت |
| پول | عدد صحیح ریال؛ بدون رشته فرمت‌شده |
| نسخه‌بندی | تغییر ناسازگار = `/api/v2`؛ افزودن فیلد اختیاری ناسازگاری نیست |

## ۸.۲ احراز هویت و زمینه درخواست

```http
Authorization: Bearer <access_token>
X-Tenant-Code: demo-broker      # فقط مسیرهای عمومی پنل مشتری، پیش از لاگین
Idempotency-Key: 6b1f...        # POSTهای حساس
Accept-Language: fa-IR
```

- `access_token` شامل claimهای `sub`، `tid` (tenant)، `role`، `scope`، `exp`.
- `tenant_id` از توکن استخراج می‌شود، نه از بدنه یا کوئری.
- برای مسیرهای عمومی: tenant از دامنه یا `X-Tenant-Code`؛ تعارض → `409 TENANT_MISMATCH`.
- OTP مشتری: `POST /auth/otp/request` سپس `POST /auth/otp/verify` که توکن مشتری می‌دهد.

### دو طرح احراز هویت در یک میزبان

| مصرف‌کننده | طرح | جزئیات |
| --- | --- | --- |
| SPA مشتری/کارشناس | JWT Bearer | Access ۱۵ دقیقه در حافظه؛ Refresh در کوکی `HttpOnly`؛ مسیر `/auth/refresh` چرخش می‌دهد |
| Razor لندینگ/مدیریت | Cookie | کوکی `HttpOnly; Secure; SameSite=Lax`؛ Anti-forgery در همه `POST`ها؛ بدون توکن در URL |

- APIهای `/api/v1` فقط از دو طرح بالا پذیرش می‌کنند؛ کلید/توکن سرویس برای Adapterهای داخلی جداست.
- ورود پنل مدیریت از صفحه Razor `/admin/login` انجام می‌شود (کوکی) و از API عبور نمی‌کند؛ `/auth/login` مخصوص SPA پنل کارشناس است.
- SPAها و API **same-origin** هستند؛ CORS فقط در صورت استقرار جداگانه SPA روی CDN باید allowlist شود (`https://*.insuhub.ir`).
- در محیط توسعه، Vite proxy مسیر `/api` را به میزبان .NET هدایت می‌کند (راه‌اندازی در `DEVELOPMENT.md`).

## ۸.۳ قالب پاسخ و خطا

```json
// موفق
{ "data": { ... }, "meta": { "traceId": "..." } }

// فهرست
{
  "data": [ ... ],
  "meta": { "page": 1, "pageSize": 20, "total": 137, "traceId": "..." }
}

// خطا
{
  "error": {
    "code": "VERIFICATION_POSTAL_MISMATCH",
    "message": "کد پستی وارد شده با سامانه املاک و اسکان مطابقت ندارد.",
    "details": [{ "field": "postalCode", "issue": "mismatch" }],
    "traceId": "01HF..."
  }
}
```

- `message` قابل نمایش به کاربر است؛ متن فنی در لاگ می‌ماند.
- `code` ثابت و مستند (فصل ۱۳)؛ کلاینت بر اساس `code` تصمیم می‌گیرد، نه `message`.

## ۸.۴ صفحه‌بندی، فیلتر و مرتب‌سازی

- `?page=1&pageSize=20` (حداکثر ۱۰۰)؛ داده‌های بزرگ‌تر: cursor (`?cursor=...`).
- فیلترها صریح و مستند؛ فیلتر ناشناخته → `400 INVALID_FILTER`.
- مرتب‌سازی: `?sort=-createdAt,status` (منفی = نزولی).
- خروجی گزارش: `POST /reports/{type}/exports` و دریافت لینک آماده.

## ۸.۵ نرخ محدودیت

| مسیر | محدودیت |
| --- | --- |
| `/auth/otp/request` | ۵ در ۳۰ دقیقه per شماره + ۲۰ در ساعت per IP |
| `/verification-runs` | ۲۰ در ساعت per کد ملی؛ ۱۰۰ در ساعت per tenant |
| سایر مسیرهای عمومی | ۱۰۰ در دقیقه per IP |
| مسیرهای کارکنان | ۶۰۰ در دقیقه per کاربر |
| وب‌هوک ورودی | ۳۰۰ در دقیقه per provider |

پاسخ: `429` + هدرهای `Retry-After`, `X-RateLimit-Remaining`.

---

## ۸.۶ فهرست مسیرها

### احراز هویت

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| POST | `/auth/otp/request` | عمومی | ارسال OTP برای مشتری (و کارمند در صورت نیاز) |
| POST | `/auth/otp/verify` | عمومی | تأیید OTP و صدور توکن مشتری |
| POST | `/auth/login` | عمومی | ورود کارکنان (ایمیل/رمز) |
| POST | `/auth/login/otp` | عمومی | تأیید OTP ورود دستگاه جدید |
| POST | `/auth/refresh` | عمومی (توکن refresh) | چرخش توکن |
| POST | `/auth/logout` | کاربر | ابطال نشست جاری |
| GET | `/auth/me` | کاربر | پروفایل و مجوزها |
| POST | `/auth/password/forgot` / `/reset` | عمومی | بازیابی رمز کارکنان |

**نمونه — ایجاد استعلام هویتی**

```http
POST /api/v1/verification-runs
Idempotency-Key: 9f2c1e6a-...
Content-Type: application/json
Authorization: Bearer <customer_token>

{
  "plate": "12ب345-67",
  "ownerNationalId": "0012345678",
  "birthDate": "1990-05-12",
  "mobile": "09121234567",
  "postalCode": "1234567890",
  "wantDiscountTransfer": false
}
```

```json
201 Created
{
  "data": {
    "runId": "5c9e...",
    "status": "completed",
    "decision": "PROCEED",
    "results": [
      { "service": "VER-01", "status": "success", "latencyMs": 1820 },
      { "service": "VER-02", "status": "success", "latencyMs": 2310 },
      { "service": "VER-03", "status": "success",
        "summary": { "discountPercent": 35, "claimsCount": 0, "insurer": "البرز" } }
    ],
    "quotes": [
      { "quoteId": "q1...", "insurer": "البرز", "product": "third_party",
        "totalAmount": 41200000, "validUntil": "2026-11-29T12:15:00+03:30" }
    ]
  }
}
```

**نمونه — خطای مغایرت کدپستی**

```json
422 Unprocessable Entity
{
  "error": {
    "code": "VERIFICATION_POSTAL_MISMATCH",
    "message": "کد پستی با سامانه املاک و اسکان مطابقت ندارد. لطفاً کد پستی ثبت‌شده ملک خود را وارد کنید.",
    "details": [{ "field": "postalCode", "issue": "mismatch" }],
    "traceId": "01HFQ..."
  }
}
```

### مشتری و پرونده

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| GET | `/me/policies` | مشتری | بیمه‌نامه‌های خود |
| GET | `/me/quotes/{id}` | مشتری | جزئیات Quote خودی |
| POST | `/quotes/{id}/accept` | مشتری | انتخاب Quote و ایجاد سفارش |
| GET | `/me/orders` | مشتری | سفارش‌های خود |
| GET | `/me/orders/{id}` | مشتری | وضعیت و تاریخچه سفارش |
| GET | `/me/orders/{id}/receipt` | مشتری | رسید پرداخت قابل دانلود |
| GET | `/public/tenant` | عمومی | برندینگ و تنظیمات نمایشی tenant |

### انتقال تخفیف

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| POST | `/discount-transfers/precheck` | مشتری/کارشناس | پیش‌بررسی S1..S4 بدون ساخت درخواست |
| POST | `/discount-transfers` | مشتری/کارشناس | ایجاد درخواست |
| GET | `/discount-transfers/{id}` | مالک/کارشناس | وضعیت و نتایج |
| POST | `/discount-transfers/{id}/documents` | مشتری | افزودن مدرک (multipart) |
| POST | `/discount-transfers/{id}/documents/presign` | مشتری | دریافت توکن آپلود مستقیم |
| PUT | `/discount-transfers/documents/upload/{token}` | مشتری | آپلود مستقیم با توکن امضاشده |
| POST | `/discount-transfers/{id}/review` | کارشناس | تأیید/رد با دلیل (مسیر کارشناس) |

**نمونه — پیش‌بررسی**

```http
POST /api/v1/discount-transfers/precheck
{ "transferorNationalId": "0087654321", "relationship": "parent",
  "sourcePlate": "45ج678-90", "targetPlate": "12ب345-67",
  "targetVehicleValue": 8500000000, "insuranceCompanyId": "..." }
```

```json
200 OK
{
  "data": {
    "eligible": false,
    "discountPercent": 45,
    "ruleSetVersion": 3,
    "checks": [
      { "rule": "relationship", "passed": true, "method": "ocr_manual" },
      { "rule": "same_vehicle_category", "passed": true },
      { "rule": "min_vehicle_year", "passed": false,
        "message": "طبق رویه بیمه البرز، خودروی شما با سال ساخت ۱۳۸۰ مشمول انتقال تخفیف نمی‌شود." },
      { "rule": "no_previous_transfer", "passed": true }
    ]
  }
}
```

### پرداخت

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| POST | `/orders/{id}/payments` | مشتری | ایجاد پرداخت و دریافت URL درگاه |
| GET | `/payments/{id}` | مالک/مالی | وضعیت پرداخت |
| POST | `/payments/callback/{gateway}` | عمومی (امضا) | callback درگاه |
| POST | `/api/v1/admin/payments/reconcile` | مالی/مدیر کل | تسویه و همگام‌سازی پرداخت‌های معلق |

### کارشناس و سفارش

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| GET | `/orders` | کارشناس | صف کار با فیلتر وضعیت/تخصیص |
| GET | `/orders/{id}` | کارشناس | جزئیات کامل |
| POST | `/orders/{id}/claim` | کارشناس | تصاحب پرونده (قفل بهینه‌گرایانه) |
| POST | `/orders/{id}/approve` | کارشناس | تأیید و ورود به صدور |
| POST | `/orders/{id}/reject` | کارشناس | رد با دلیل استاندارد |
| POST | `/orders/{id}/request-documents` | کارشناس | درخواست مدرک |
| POST | `/orders/{id}/escalate` | کارشناس | ارجاع به سرپرست |
| POST | `/orders/{id}/issue` | کارشناس | صدور دستی (شماره بیمه‌نامه) |
| GET | `/expert/cases/{id}` | کارشناس | جزئیات پرونده + رویدادها (events) + یادداشت‌ها |
| POST | `/expert/cases/{id}/notes` | کارشناس | یادداشت داخلی |
| POST | `/expert/cases/{id}/escalate` | کارشناس | ارجاع به سرپرست |
| POST | `/api/v1/admin/maintenance/reprocess` | مدیر کل | بازاجرای صدور/تسویه (Audit اجباری) |

### مدیر کارگزاری

| متد | مسیر | دسترسی | توضیح |
| --- | --- | --- | --- |
| GET/PATCH | `/tenant/settings` | مدیر tenant | برندینگ و تنظیمات مجاز |
| GET/POST | `/tenant/users` | مدیر tenant | فهرست/دعوت کاربر |
| PATCH | `/tenant/users/{id}` | مدیر tenant | نقش/وضعیت |
| GET | `/tenant/stats` | مدیر tenant | داشبورد |
| GET | `/tenant/audit-logs` | مدیر tenant | Audit محدود |
| GET | `/tenant/invoices` | مدیر/مالی | صورتحساب‌ها |

### مدیر کل

| متد | مسیر | توضیح |
| --- | --- | --- |
| GET/POST | `/admin/tenants` | فهرست/ایجاد tenant |
| PATCH | `/admin/tenants/{id}` | تنظیمات، پلن، وضعیت |
| POST | `/admin/tenants/{id}/activate` | فعال‌سازی پس از onboarding |
| GET/POST | `/admin/insurance-companies` | کاتالوگ شرکت‌ها |
| GET/POST | `/admin/tariffs` | تعرفه‌ها (نسخه‌دار) |
| GET/POST | `/admin/rule-sets` | فهرست/ایجاد |
| POST | `/admin/rule-sets/{id}/versions` | نسخه جدید |
| POST | `/admin/rule-sets/{id}/dry-run` | آزمون قواعد |
| POST | `/admin/rule-sets/{id}/activate` | فعال‌سازی نسخه |
| GET/POST | `/admin/plans` | پلن‌ها |
| GET | `/admin/audit-logs` | Audit سراسری |
| GET | `/admin/health/integrations` | وضعیت Adapterها |
| GET/PATCH | `/admin/feature-flags` | فلگ‌ها |
| GET | `/admin/sms/balance` | موجودی حساب FarazSMS (Toman/تعداد) |
| GET | `/admin/sms/profile` | پروفایل حساب FarazSMS |
| GET | `/admin/sms/lines` | خطوط فرستنده قابل دسترس |
| GET | `/admin/sms/patterns` | پترن‌های پیامک |
| GET | `/admin/sms/send-requests` | گزارش ارسال‌ها (صفحه‌بندی) |
| GET | `/admin/sms/send-requests/{id}` | جزئیات یک ارسال |
| GET | `/admin/sms/send-requests/{id}/items` | وضعیت تحویل گیرندگان |
| GET | `/admin/sms/delivery-report/{id}` | گزارش تحویل تجمیعی |
| GET | `/admin/sms/inbox` | پیام‌های دریافتی |

### مدارک و اعلان

| متد | مسیر | توضیح |
| --- | --- | --- |
| POST | `/documents/presign` | دریافت URL آپلود (نوع، حجم) |
| POST | `/documents` | ثبت متادیتا پس از آپلود |
| GET | `/documents/{id}/download-url` | لینک کوتاه‌عمر با بررسی مجوز |
| GET | `/notifications` | اعلان‌های من |
| POST | `/notifications/{id}/read` | خوانده‌شده |

## ۸.۷ وب‌هوک‌ها

| فرستنده | مسیر | امضا | رفتار |
| --- | --- | --- | --- |
| درگاه پرداخت | `POST /webhooks/payments/{gateway}` | HMAC-SHA256 + timestamp | verify server-side، idempotent، پاسخ ۲۰۰ سریع، پردازش در صف |
| شرکت بیمه (در صورت وجود) | `POST /webhooks/insurers/{company}` | توکن مشترک/IP allowlist | به‌روزرسانی وضعیت بیمه‌نامه |
| سرویس پیامک | `POST /webhooks/sms/delivery` | HMAC | ثبت وضعیت تحویل |

قواعد اجباری: تأیید امضا، رد timestamp قدیمی‌تر از ۵ دقیقه، ثبت خام payload در `integration_logs`، پاسخ تکراری ۲۰۰ بدون پردازش دوباره.

## ۸.۸ خطاهای استاندارد و نگاشت HTTP

| کد | HTTP | معنا |
| --- | --- | --- |
| `AUTH_INVALID_CREDENTIALS` | 401 | ورود ناموفق |
| `AUTH_OTP_EXPIRED` | 401 | کد منقضی |
| `AUTH_FORBIDDEN` | 403 | نقش/مجوز ناکافی |
| `TENANT_INACTIVE` | 403 | اشتراک غیرفعال/تعلیق |
| `TENANT_MISMATCH` | 409 | تعارض منابع تعیین tenant |
| `RESOURCE_NOT_FOUND` | 404 | منبع ناموجود یا خارج از دامنه |
| `VALIDATION_FAILED` | 422 | خطای فیلد |
| `VERIFICATION_*` | 422/503 | خطاهای استعلام (فصل ۱۳) |
| `QUOTE_EXPIRED` | 409 | Quote منقضی |
| `ORDER_STATE_INVALID` | 409 | گذار وضعیت نامجاز |
| `ORDER_ALREADY_CLAIMED` | 409 | قفل کارشناس |
| `PAYMENT_FAILED` | 402 | پرداخت ناموفق |
| `PAYMENT_ALREADY_PROCESSED` | 409 | idempotency تکراری |
| `RATE_LIMITED` | 429 | محدودیت نرخ |
| `INTEGRATION_UNAVAILABLE` | 503 | سرویس بیرونی در دسترس نیست |
| `INTERNAL_ERROR` | 500 | خطای غیرمنتظره (با traceId) |

## ۸.۹ نمونه قرارداد (C# → OpenAPI → TypeScript)

```csharp
// InsuHub.Application/Verification/VerificationRunRequest.cs
public sealed record VerificationRunRequest
{
    [Required, RegularExpression(@"^\d{2}[آ-ی]\d{3}-\d{2}$")]
    public required string Plate { get; init; }

    [Required, StringLength(10, MinimumLength = 10)]
    public required string OwnerNationalId { get; init; }

    public required DateOnly BirthDate { get; init; }

    [Required, RegularExpression(@"^09\d{9}$")]
    public required string Mobile { get; init; }

    [Required, StringLength(10, MinimumLength = 10)]
    public required string PostalCode { get; init; }

    public bool WantDiscountTransfer { get; init; }
}

// قواعد کسب‌وکار با FluentValidation در همان ماژول
public sealed class VerificationRunValidator : AbstractValidator<VerificationRunRequest>
{
    public VerificationRunValidator()
    {
        RuleFor(x => x.Plate).NotEmpty().Matches(@"^\d{2}[آ-ی]\d{3}-\d{2}$");
        RuleFor(x => x.BirthDate).LessThan(DateOnly.FromDateTime(DateTime.Today));
        RuleFor(x => x.Mobile).Matches(@"^09\d{9}$");
    }
}
```

- مدل C# منبع واحد است؛ **OpenAPI 3.1** از endpointها تولید می‌شود و typeهای TypeScript با `pnpm openapi:types` در `web/shared-ui/api` ساخته می‌شوند.
- Zod فقط برای اعتبارسنجی تعاملی فرم در React است؛ اعتبار نهایی سمت سرور با FluentValidation.
- نوع پاسخ‌ها از OpenAPI تولید می‌شود؛ تغییر دستی type ممنوع.
