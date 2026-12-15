# ۱۶. چک‌لیست آمادگی پایلوت (G4)

این سند فاصله وضعیت فعلی تا «پایلوت با یک کارگزاری» را نگه می‌دارد. مواردی که
زیرساخت/تصمیم بیرونی می‌خواهند با «نیازمند تصمیم» علامت خورده‌اند و در کد
قابل بستن نیستند.

## ۱۶.۱ تصمیم‌های باز پیش از پایلوت

| # | تصمیم | اثر | وضعیت |
| --- | --- | --- | --- |
| P1 | Provider تولید: SQL Server یا ادامه Postgres | migration، RLS، بکاپ | نیازمند تصمیم؛ ADR-003/004 معیار پذیرش دارد |
| P2 | لایسنس فونت Dana | سند/UI رسمی | فونت تجاری عمداً در repo نیست؛ Dana ExtraLight در PDF/UI با fallback به Vazirmatn |
| P3 | ارائه‌دهنده SMS واقعی | OTP مشتری/کارکنان، اعلان صدور | آداپتور Kavenegar/SMS.ir آماده؛ فقط provider/کلید/شماره و اعتبارسنجی تحویل لازم است |
| P4 | سرویس OCR واقعی | مصرف سهمیه OCR و صحت مدارک | mock؛ شمارنده مصرف آماده است |
| P5 | MerchantId زرین‌پال | پرداخت واقعی | آداپتور آماده؛ `Payments:Gateway=zarinpal` + کلید |
| P6 | قیمت پلن‌ها (O7) و نرخ VAT | صورتحساب/گزارش درآمد | قیمت‌ها صفر seed شده؛ از `/admin/plans` بدون استقرار تغییر می‌کند |
| P7 | دامنه، گواهی TLS و محل اجرا | cookie امن، HSTS، forwarded headers | نیازمند تصمیم |

## ۱۶.۲ پیکربندی محیط پایلوت

- `Database__Provider` و `ConnectionStrings__Default` روی provider تولید؛ migrationها با پروفایل/بسته جداگانه (بخش ۱۳.۲).
- `StaffAuth__*`، `CustomerJwt__*`، `Policies__DocumentTokenKey`، `Payments__ZarinPal__MerchantId` از secret manager محیط، نه فایل repo.
- `Billing__VatPercent` مطابق تصمیم P6.
- `Sms__Provider=kavenegar|smsir` به‌همراه `Sms__ApiKey` و `Sms__Sender`؛ پیش‌فرض `mock` است و بدون کلید در محیط واقعی استارت نمی‌شود.
- `DataProtection__KeysPath` روی volume پایدار (مشترک بین نمونه‌ها) تا کوکی ورود/توکن‌ها با ری‌استارت باطل نشوند.
- `ReverseProxy`: `ForwardedHeaders` فقط برای پروکسی شناخته‌شده فعال بماند و TLS در لبه terminate شود.
- **کلیدهای DataProtection را پایدار کنید** (`PersistKeysToFileSystem`/DB + `SetApplicationName`): پیش‌فرض فعلی موقتی است و با ری‌استارت کوکی‌ها/توکن‌های محافظت‌شده باطل می‌شوند؛ برای چند نمونه پشت LB الزامی است.
- CORS/CSRF: `SameSite`/`Secure` کوکی‌ها در محیط HTTPS بازبینی شود؛ درخواست‌های cross-site مجاز نیست.

## ۱۶.۳ داده اولیه و راه‌اندازی کارگزاری

1. seeder استقرار خالی: ۴ شرکت mock، RuleSet پایه و سه پلن؛ قیمت پلن پیش از صدور فاکتور تنظیم شود.
2. ساخت tenant با `/admin/tenants` و اجرای wizard هشت‌گامی تا T8 (برندینگ، شرکت‌های فعال، پلن، ایمیل مدیر، حداقل یک کاربر، sandbox، فعال‌سازی).
3. دعوت مدیر کارگزاری و تعیین رمز از لینک یک‌بارمصرف؛ ورود اولین دستگاه با OTP.
4. تعریف تعرفه/RuleSet نسخه‌دار شرکت‌ها و آزمون Dry Run.
5. بررسی گزارش‌ها با داده واقعی: قیف، عملکرد کارشناس، مصرف/صورتحساب، گزارش سراسری و CSVها.

## ۱۶.۴ امنیت و انطباق

- نقش‌ها: مدیر پلتفرم / مدیر کارگزاری / کارشناس / بازبین audit؛ صفحات پلتفرم برای tenant ۴۰۳ (تست‌شده).
- ایزولاسیون tenant روی `tenant_code` در همه storeها و پارامتر `tenant` فقط برای مدیر پلتفرم (تست‌شده).
- CSV بدون PII و با audit `report.export`؛ سند بیمه‌نامه فقط با توکن HMAC کوتاه‌عمر.
- محدودیت نرخ OTP، تلاش پرداخت و سقف پلن فعال است؛ لاگ‌ها نباید کد OTP/توکن کامل را ثبت کنند (بازبینی log سطح Information).
- بکاپ: پایگاه داده تولید با بکاپ خودکار + آزمون restore؛ فایل‌های مدارک/سند در storage پایدار (مسیر فعلی محلی، برای چند نمونه باید shared storage/S3-like شود).

## ۱۶.۵ پایش و پشتیبانی

- `/health` برای liveness/readiness؛ در محیط پایلوت به probe/uptime monitor وصل شود.
- هشدار روی: خطای ۵xx، شکست استعلام شرکت‌ها (VER)، پرونده‌های خارج از SLA (`ReviewSlaWorker`)، خطای پرداخت/بازگشت وجه، پر شدن سهمیه پلن.
- داشبورد گزارش‌ها جایگزین گزارش عملیاتی نیست؛ برای رصد روزانه از `/admin/audit` و گزارش پرونده‌ها استفاده شود.
- Runbook حوادث: توقف صدور (adapter شرکت)، توقف پرداخت (درگاه)، بازگردانی بکاپ، ارتباط با کارگزاری.

## ۱۶.۶ پذیرش فنی قبل از اعلام آمادگی

```bash
dotnet build InsuHub.sln --nologo -v quiet
dotnet test InsuHub.sln --no-build --nologo -v minimal
dotnet test tests/InsuHub.Api.IntegrationTests --no-build --filter FullyQualifiedName~PilotJourney
dotnet test tests/InsuHub.Api.IntegrationTests --no-build --filter FullyQualifiedName~LoadSmokeTests --logger "console;verbosity=detailed"
```

- build بدون warning/error و کل تست‌ها سبز (وضعیت فعلی 2026-12-15: ۰ warning، ۳۳۷ تست؛ ۱۲۰ دامنه + ۲۱۷ integration).
- p95 دود-تست بار در محیط پایلوت اندازه‌گیری شود (مرجع توسعه: ~۰٫۷ ثانیه با ۶۰ درخواست/هم‌زمانی ۱۰)؛ ابزار بار خارجی (k6) برای سناریوی استعلام موازی همچنان توصیه می‌شود.
- تست دستی: `/admin/reports` در نقش tenant و پلتفرم، دانلود CSVها، صفحه صورتحساب و wizard.

## ۱۶.۷ کارهای باقی‌مانده کد/زیرساخت (خارج از S13)

- [x] اعلان ایمیل/پیامک از مسیر درخواست جدا شد (outbox پایدار با retry/backoff و dead-letter).
- [x] PDF با فونت Dana در کد تولید می‌شود (FR-POL-002)؛ لایسنس Dana همچنان باز (P2/O13).
- [~] آداپتورهای HTTP config-driven برای Shahkar/Postal/تاریخچه، وضعیت بیمه‌نامه و صدور بیمه‌نامه اضافه شده‌اند؛ اتصال واقعی به endpoint/کلید/قرارداد بیرونی باقی است (O1/O2/O5). OCR و pricing واقعی شرکت‌ها همچنان mock.
- [~] مانیتورینگ پایه (Prometheus `/metrics`، هشدار Prometheus، dashboard Grafana، runbook) اضافه شده؛ sink متمرکز OpenTelemetry/Serilog و اجرای drill واقعی باقی است.
- [ ] اجرای واقعی Moadian، DNS/TLS دامنه سفارشی، drill بکاپ/بازیابی، تست مقیاس افقی با محیط مشترک، و شواهد RPO/RTO.
