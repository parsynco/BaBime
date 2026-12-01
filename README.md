# بابیمه (BaBimeh)

پلتفرم SaaS بیمه خودرو برای کارگزاری‌ها. پایه Sprint 0 پیاده‌سازی شده است: لندینگ Razor، دروازه ورود tenant، احراز هویت کوکی کارکنان، پنل مدیریت محافظت‌شده، EF Core + RLS پایه audit و دو SPA React (مشتری و کارشناس) با design system مشترک.

مستندات محصول و معماری در `docs/` است؛ نقطه شروع: [`docs/README.md`](docs/README.md) و [`docs/DEVELOPMENT.md`](docs/DEVELOPMENT.md).

## اجرا

پیش‌نیاز: .NET SDK 9.0.x، Node.js 22، pnpm 11.

```bash
pnpm --dir web install
pnpm --dir web build          # SPAها + Tailwind + tokens + FontAwesome → wwwroot
dotnet run --project src/Babimeh.Web
```

سپس:

| مسیر | چیست |
| --- | --- |
| `http://localhost:5000/` | لندینگ عمومی |
| `http://localhost:5000/start` | هدایت به tenant پیش‌فرض (`demo-broker`) |
| `http://localhost:5000/start?broker=alborz` | هدایت به `http://alborz.localhost:5000/` |
| `http://localhost:5000/admin/login` | ورود کارکنان (کوکی) |
| `http://localhost:5000/admin` | داشبورد مدیریت (نیازمند ورود) |
| `http://localhost:5000/admin/tenants` | فهرست کارگزاری‌ها (فقط مدیر پلتفرم) |
| `http://localhost:5000/admin/audit` | گزارش حسابرسی tenant-محور |
| `http://localhost:5000/app/` | پنل مشتری (React) |
| `http://localhost:5000/issuer/` | پنل کارشناس (React) |
| `http://localhost:5000/health` | health check |
| `http://demo-broker.localhost:5000/` | ریشه زیردامنه tenant → SPA مشتری |
| `http://panel.localhost:5000/` | ریشه زیردامنه panel → SPA کارشناس |

پروفایل پیش‌فرض HTTP است. برای HTTPS: `dotnet run --project src/Babimeh.Web --launch-profile https` (پورت ۵۰۰۱؛ گواهی dev باید زیردامنه‌های `*.localhost` را پوشش دهد).

در محیط Development دو حساب نمونه از `appsettings.Development.json` seed می‌شوند:

| نقش | ایمیل | رمز |
| --- | --- | --- |
| مدیر کل پلتفرم | `admin@babimeh.local` | `Admin!23456` |
| مدیر کارگزاری نمونه | `tenant@demo.local` | `Tenant!23456` |

این اعتبارنامه‌ها فقط توسعه‌اند؛ در production کاربران باید از مسیر مدیریتی/استقرار امن ایجاد شوند.

### PostgreSQL

بدون `ConnectionStrings__Default`، tenantها از `Platform:Tenants` در appsettings خوانده می‌شوند (حالت دمو/in-memory). برای فعال‌کردن PostgreSQL:

```bash
docker compose -f infra/docker-compose.yml up -d postgres
export ConnectionStrings__Default="Host=localhost;Database=babimeh;Username=babimeh;Password=babimeh"

dotnet ef database update \
  --project src/Babimeh.Infrastructure \
  --startup-project src/Babimeh.Web

dotnet run --project src/Babimeh.Web
```

مهاجرت‌ها (`Persistence/Migrations`) جدول‌های `tenants`، `users` و `audit_logs` را می‌سازند، سه tenant نمونه را seed می‌کنند و RLS پایه audit را فعال می‌کنند. سپس دیتابیس منبع tenantهاست و تغییرات appsettings اثری ندارد.

در Development، اجرای `dotnet run` خودش مهاجرت‌ها و کاربران نمونه را اعمال می‌کند. برای محیط Docker:

```bash
docker compose -f infra/docker-compose.yml up -d --build
```

سرویس `app` با `Database__AutoMigrate=true` مهاجرت‌ها را اجرا می‌کند و روی `http://localhost:5000` بالا می‌آید. تنظیم خودکار مهاجرت برای production باید صریح و کنترل‌شده باشد.

### توسعه جداگانه SPAها

```bash
pnpm --dir web dev            # Vite روی 5173 (مشتری) و 5174 (کارشناس) با proxy به :5000
```

## بررسی

```bash
dotnet build Babimeh.sln
dotnet test Babimeh.sln       # Domain + integration (redirectها، ۴۰۳، branding API، ورود/نقش/audit)
pnpm --dir web build
```

## ساختار

| مسیر | توضیح |
| --- | --- |
| `src/Babimeh.Domain` | موجودیت‌های دامنه (`Tenant`، `StaffUser`، `AuditLog` و branding) |
| `src/Babimeh.Application` | قراردادها، tenant context و گزینه‌های پلتفرم |
| `src/Babimeh.Infrastructure` | EF Core/PostgreSQL، RLS audit، staff/audit، پیاده‌سازی in-memory fallback |
| `src/Babimeh.Web` | میزبان ASP.NET Core: Razor Pages، API عمومی، میدل‌ور سطح‌بندی |
| `web/shared-ui` | tokens، preset مشترک Tailwind، hook برندینگ، فونت/آیکن |
| `web/customer` | SPA مشتری (React 19 + Vite) |
| `web/issuer` | SPA کارشناس (React 19 + Vite) |
| `tests/` | تست‌های واحد و integration |
| `infra/` | Dockerfile برنامه و docker compose برای app/Postgres/Redis/MinIO/Mailpit |
| `docs/` | FRها، معماری، design system، نقشه راه |

## محدودیت‌های Sprint 0

- مدیریت کارگزاری (ایجاد/ویرایش برندینگ/وضعیت، بررسی کنتراست رنگ، ثبت audit) در پنل مدیر پلتفرم و ویرایش برندینگ توسط مدیر همان tenant پیاده شده است. tenant provisioning کامل هنوز باقی است.
- S10 (مدیریت tenant): صفحه `/admin/users` برای مدیر کارگزاری، دعوت با لینک یک‌بارمصرف ۷۲ ساعته (فقط هش توکن نگه داشته می‌شود)، تغییر نقش، تعلیق/فعال‌سازی و حذف کاربر با audit (`staff.invited|role_changed|suspended|activated|deleted`) را دارد (FR-TNT-001/002، FR-RBAC-006). صفحه عمومی `/admin/invite?token=...` رمز را تعیین و حساب را فعال می‌کند؛ توکن پس از پذیرش باطل می‌شود. محافظت‌ها: اقدام روی حساب خود ممنوع، آخرین مدیر فعال tenant قابل تنزل/تعلیق/حذف نیست، نقش پلتفرم از پنل tenant تخصیص نمی‌یابد و دسترسی به کاربر tenant دیگر ۴۰۴ می‌گیرد. داشبورد کارگزاری استعلام/سفارش امروز، نرخ تبدیل ۳۰ روز، پرونده‌های معلق (سفارش + انتقال تخفیف) و کاربران فعال را نشان می‌دهد؛ «مصرف پلن» از S12 پلن/اشتراک واقعی را می‌خواند. گزارش حسابرسی فیلتر کاربر و نوع اقدام دارد (FR-TNT-006). دعوت‌ها در جدول `staff_invitations` (فقط هش SHA-256، یک رکورد باز per user، انقضای ۷۲ ساعت) ذخیره می‌شوند و با پذیرش یا حذف کاربر باطل می‌شوند؛ ابطال فوری نشست کاربر تعلیق‌شده/حذف‌شده با اعتبارسنجی کوکی در هر درخواست انجام می‌شود (FR-AUTH-005) و تغییر نقش/نام/tenant کوکی را بازسازی می‌کند. محدودیت باقی: مصرف/اشتراک پلن (S12).
- S11 (مدیر کل: کاتالوگ و قواعد): `/admin/companies` کاتالوگ سراسری شرکت‌ها با فعال/غیرفعال‌سازی (شرکت غیرفعال با `COMPANY_INACTIVE` از نرخ‌گیری کنار می‌رود، FR-ADM-003)، `/admin/tariffs` تعرفه نسخه‌دار per شرکت/سال/محصول با فعال‌سازی تک‌نسخه (FR-ADM-004)، و `/admin/rulesets` نسخه‌های RuleSet با Dry Run کامل روی `PremiumCalculator` (FR-ADM-005). تعرفه فعال کاتالوگ بر نرخ adapter اولویت دارد و RuleSet فعال در `QuoteService` استفاده می‌شود؛ هر سه جدول با seeder اولیه (۴ شرکت mock و RuleSet پایه) پر می‌شوند و تغییرات در `audit` ثبت می‌شود. فیلتر حسابرسی برای مدیر کل tenant/بازه تاریخ گرفت (FR-ADM-008). محدودیت: فیلتر تاریخ در مسیر EF روی ۵۰۰ رکورد آخر سمت کلاینت اعمال می‌شود.
- S12 (پلن، اشتراک و wizard tenant): `/admin/plans` پلن‌های اشتراک را با قیمت ماهانه/سالانه ریالی، سقف کاربر و پرونده، سهمیه OCR/پیامک و ماژول‌ها مدیریت می‌کند و تغییرات بدون استقرار در audit ثبت می‌شود (FR-ADM-006)؛ اشتراک هر tenant با دوره ماهانه/فصلی (۵٪)/سالانه (۱۵٪) از همین صفحه یا گام T4 تخصیص می‌یابد (FR-BIZ-001). wizard هشت‌گامی `/admin/tenants/{code}/onboarding` گام‌های T1..T8 را با قفل ترتیبی اجرا می‌کند: رکورد، برندینگ، شرکت‌های بیمه + RuleSet، پلن/دوره، ایمیل مدیر، حداقل یک کاربر فعال، آزمون sandbox و در پایان فعال‌سازی tenant (FR-ADM-001)؛ هر گام audit جدا دارد و tenantهای از قبل Active همه گام‌ها را تکمیل‌شده تلقی می‌کنند. لیست کارگزاری‌ها ستون اشتراک و پیشرفت گام‌ها را نشان می‌دهد و کارت «مصرف پلن» داشبورد کاربران فعال نسبت به سقف (هشدار ≥۹۰٪)، سقف پرونده ماهانه و ماژول‌ها را نمایش می‌دهد. سه جدول `subscription_plans`/`tenant_subscriptions`/`tenant_onboardings` با migration `TenantBillingAndOnboarding` و سه پلن پایه seed می‌شوند (قیمت صفر تا تصمیم O7). صورتحساب دوره‌ای در `/admin/tenants/{code}/billing` صادر می‌شود: اقلام تفکیک‌شده (پلن، تخفیف دوره، مصرف مازاد، ارزش افزوده)، VAT با `Billing:VatPercent` (پیش‌فرض ۱۰٪) فقط روی کارمزد SaaS، جمع اقلام = مبلغ نهایی با محاسبه `bigint` ریالی سمت سرور، جلوگیری از صدور تکراری همان دوره و ثبت `billing.invoice_issued` در audit (FR-BIZ-005/007/008/025)؛ فاکتورها در `tenant_invoices` (migration `TenantInvoices`) ذخیره می‌شوند. دعوت کاربر بیشتر از سقف صندلی‌های پلن رد می‌شود و داشبورد در مصرف ≥۸۰٪ هشدار درون‌برنامه‌ای می‌دهد (FR-BIZ-002/004). سقف پرونده ماهانه هنگام پذیرش Quote با خطای `PLAN_CASE_LIMIT` و HTTP 429 مسدود می‌شود و audit `billing.case_limit_blocked` ثبت می‌گردد (FR-BIZ-002). محدودیت: اعلان ایمیل/پیامک سقف (FR-BIZ-022)، شمارش سهمیه OCR/پیامک و worker دوره‌ای صدور فاکتور باقی است.
- S13 (گزارش‌های عملیاتی): `/admin/reports` گزارش پرونده‌ها با فیلتر بازه/وضعیت/شرکت و صفحه‌بندی، کارت‌های خلاصه، سلامت سرویس‌های استعلام (FR-REP-001/004)، قیف تبدیل (FR-REP-003)، عملکرد کارشناسان (FR-REP-002)، مصرف پلن و صورتحساب کارگزاری (FR-REP-005) و برای مدیر پلتفرم گزارش سراسری کارگزاری‌ها با رشد نسبت به دوره قبل (FR-REP-006) را نشان می‌دهد. خروجی‌های CSV با BOM و بدون PII (`cases-*`، `usage-*`، `platform-*`) با ثبت `report.export` در audit (FR-REP-007)؛ کارشناس tenant فقط داده کارگزاری خودش را می‌بیند و پارامتر `tenant` را نمی‌تواند تغییر دهد، گزارش سراسری و CSV آن فقط برای مدیر پلتفرم است. مصرف OCR/پیامک پلن با شمارنده ماهانه per tenant در جدول `tenant_consumption` پایدار است و در گزارش دیده می‌شود. پیامک واقعی پشت `ISmsSender` با آداپتورهای Kavenegar/SMS.ir و fallback mock (`Sms:Provider`) آماده است؛ کلیدهای DataProtection با `DataProtection:KeysPath` قابل پایداری‌اند. سخت‌سازی: تست‌های امنیتی مرز tenant/پلتفرم، تست E2E سفر پایلوت (OTP → استعلام → سفارش → پرداخت → صدور → PDF) و دود-تست بار ۶۰ درخواست با هم‌زمانی ۱۰. محدودیت: OCR واقعی وصل نیست، ارسال پیامک همگام است (outbox ندارد)، ابزار بار خارجی/آماده‌سازی عملیاتی پایلوت باقی است.
- ورود مشتری با OTP (FR-AUTH-001) و موتور استعلام (S2: اجرای موازی VER-01..03، Decision Engine، ثبت audit، نمایش مرحله‌به‌مرحله) پیاده شده‌اند.
- S3 (تاب‌آوری و degrade): هر سرویس استعلام timeout مستقل (۵ ثانیه)، ۲ تلاش با backoff نمایی + jitter برای خطای گذرا، و Circuit Breaker مستقل (۵۰٪ خطا در ۳۰ ثانیه → ۶۰ ثانیه باز) دارد. آداپتور HTTP برای ثبت احوال/املاک/سنهاب آماده است و با `Verification:Providers:*` فعال می‌شود؛ تا تحویل قرارداد واقعی، mock فعال است. رفتار قطعی طبق ماتریس ۱۳.۳: قطعی هویت → `pendingProvider` (قابل تلاش مجدد)، قطعی کدپستی → ارجاع به کارشناس، قطعی سابقه → ادامه با «بدون تخفیف» و هشدار.
- S4 (قیمت‌گذاری mock): پس از استعلام تأییدشده، نرخ‌گیری موازی از شرکت‌های فعال انجام می‌شود؛ هر Quote شامل breakdown کامل ریالی، نسخه RuleSet/تعرفه، اعتبار ۱۵ دقیقه و علت عدم ارائه نرخ شرکت‌هاست (FR-QUOTE-001/002/003/004/006/008). منابع تعرفه mock هستند؛ اتصال API واقعی شرکت‌ها و RuleSet قابل ویرایش در S4 واقعی/S11 ادامه می‌یابد.
- S5 (سفارش و پرداخت): پذیرش Quote (FR-QUOTE-003) و ایجاد سفارش با مبلغ قفل‌شده، مهلت پرداخت ۳۰ دقیقه، ایجاد پرداخت با هدر `Idempotency-Key` (FR-PAY-001)، محدودیت ۳ تلاش در ۱۵ دقیقه (FR-PAY-007) و تأیید callback با verify سمت سرور و مبلغ‌سنجی (FR-PAY-002) پیاده شده است. درگاه پیش‌فرض `mock` است؛ آداپتور واقعی زرین‌پال (REST v4) پشت همان `IPaymentGateway` و config-gated (`Payments:Gateway=zarinpal`, `Payments:ZarinPal:MerchantId`) اضافه شده است. callback هم body JSON و هم query-string درگاه (`Authority`/`Status`) را می‌پذیرد. بازگشت وجه (FR-PAY-004) هنگام رد پرونده کارشناس و از طریق reverse درگاه انجام می‌شود و پرداخت را `Refunded` می‌کند. باقی S5: reconciliation دوره‌ای تراکنش‌های معلق (FR-PAY-003)، رسید/تسویه (FR-PAY-005/008) و تست end-to-end با MerchantId واقعی.
- S6 (صدور و بیمه‌نامه، با adapter mock شرکت): پس از verify موفق پرداخت، سرویس صدور شروط ۹.۷ را چک می‌کند (وضعیت `Approved`، همه سرویس‌های استعلام `Success`، استعلام در بازه `Policies:VerificationValidityHours` = ۷۲ ساعت، `paymentId`/`paidAt`، وجود adapter شرکت) و در صورت احراز، سفارش `Issuing → Issued` می‌شود، بیمه‌نامه با شماره/کد رهگیری/پلاک خودرو/کد ملی مالک/بازه اعتبار ساخته شده و سند بیمه‌نامه تولید می‌شود؛ سند به‌صورت **PDF فارسی** با QuestPDF و فونت Dana ExtraLight (وزن ۲۰۰، جاسازی‌شده) با fallback به Vazirmatn ساخته می‌شود: A4، سربرگ برند tenant، جدول مشخصات بیمه‌نامه/خودرو/مالک، مبلغ به عدد و حروف، شماره/کد رهگیری و بازه اعتبار. اگر adapter شرکت در دسترس نباشد یا خطا بدهد سفارش به `PendingReview` با `reviewReasonCode` (`ISSUER_UNAVAILABLE`/`ISSUER_DOWN`) می‌رود و پرونده برای پنل کارشناس (S7) می‌ماند. APIها: `GET /api/v1/me/policies`، `GET /api/v1/me/policies/{id}` و `GET /api/v1/policies/{id}/document?token=` (لینک امضاشده HMAC با انقضای ۱۵ دقیقه، `Policies:DocumentTokenKey`). اعلان پیامکی و ایمیل با outbox پایدار (retry/backoff) ارسال می‌شود. محدودیت‌ها: لایسنس Community کتابخانه QuestPDF پیش از استفاده تجاری باید بازبینی/خرید شود، شروط ۴ (انتقال تخفیف S8) و ۵ (خسارت/سرقتی) در شروط صدور وجود ندارند.؛ OTP دستگاه جدید (FR-AUTH-002) و چرخش Refresh Token (FR-AUTH-003) با مسیر JWT/SPA در ادامه Sprint 1 تکمیل می‌شوند. ابطال فوری نشست هنگام تعلیق/حذف کاربر (FR-AUTH-005) پیاده شده است.
- S7 (صف کارشناس): مسیرهای `GET /api/v1/expert/queue`، `GET /api/v1/expert/cases/{id}` و `POST /api/v1/expert/cases/{id}/assign|approve|reject|documents` صف را با فیلتر وضعیت و جست‌وجوی پلاک/کد ملی ماسک‌شده برمی‌گردانند و خلاصه پرونده، سرویس‌های استعلام، رویدادها و SLA ۳۰ دقیقه را نشان می‌دهند (FR-EXP-001..006/012). دسترسی فقط برای نقش `TenantAdmin` همان tenant است (بدون `tenant_code` → `403 TENANT_REQUIRED`) و همه اقدامات با `expectedVersion` قفل خوش‌بینانه دارند (تضاد → `409`). تأیید یا شماره دستی (`IssueManuallyAsync`) بیمه‌نامه را صادر می‌کند یا از adapter شرکت استفاده می‌کند؛ خطای adapter پرونده را در `PendingReview` نگه می‌دارد. رد با دلیل و درخواست مدرک وضعیت را به `Rejected`/`PendingDocuments` می‌برد و همه گذارها در `OrderEvent` ثبت می‌شوند. SPA کارشناس (`/issuer/`) صف، خلاصه پرونده، تایم‌لاین و پنل اقدام را دارد و برای کاربر ناشناس پیام ورود با `returnUrl` نشان می‌دهد. برای دموی dev، `Policies:MockIssuerFailure=true` همه سفارش‌ها را به بررسی می‌فرستد. worker پس‌زمینه (`ReviewSlaWorker`) هر `Experts:Queue:ScanIntervalSeconds` (پیش‌فرض ۶۰ ثانیه) پرونده‌های خارج از `SlaMinutes` را یک‌بار علامت می‌زند و audit `expert.sla_breached` ثبت می‌کند. «رد پرونده» پیش از بستن پرونده، وجه پرداخت‌شده را از طریق درگاه برمی‌گرداند (FR-PAY-004) و اگر بازگشت وجه ناموفق باشد پرونده رد نمی‌شود. محدودیت: صف یک کوئری روی سفارش‌هاست و کارت اعلان مستقل ندارد.
- S9 (انتقال تخفیف، بخش دوم): آپلود مدارک الزامی همان درخواست (`birth_certificate`، `national_id_card`، `vehicle_card`، `transfer_commitment`) با بررسی magic bytes برای PDF/JPG/PNG، سقف ۱۰ مگابایت و ذخیره فایل روی دیسک خارج از دیتابیس پیاده شد (FR-FILE-001..004)؛ آپلود مجدد همان نوع جایگزین می‌شود و اعلام فایل ناسالم/حجیم با `415`/`413`/`422` انجام می‌شود. اسکن بدافزار mock با امضای EICAR فایل را قرنطینه می‌کند و دانلود آن را می‌بندد؛ OCR mock شناسنامه از نام فایل `نام__شماره‌شناسنامه` نتیجه می‌سازد و نبود OCR مانع بررسی نیست (FR-DT-013). با کامل شدن همه مدارک سالم، درخواست خودکار `PendingDocuments → PendingReview` می‌شود و اعلان mock می‌فرستد. کارشناس tenant-scoped صف/جزئیات را می‌بیند و با `expectedVersion` تأیید، رد یا درخواست مدرک می‌کند (`/api/v1/expert/discount-transfers`): تأیید فقط با همه قواعد پاس، رابطه تأییدشده و همه مدارک clean؛ رد از `PendingDocuments`/`PendingReview`؛ درخواست مدرک وضعیت را برمی‌گرداند و مهلت را تمدید می‌کند. worker پس‌زمینه درخواست‌های منقضی را `Expired` می‌کند و قید «یک درخواست فعال» را آزاد می‌کند (FR-DT-007/009/011/014). SPA مشتری آپلود/وضعیت/OCR و SPA کارشناس صف و پنل تأیید انتقال را دارد. محدودیت: OCR و اسکن mock‌اند، متادیتای فایل در حافظه است (مناسب dev؛ تولید نیازمند PostgreSQL/S3 و آنتی‌ویروس واقعی)، اعلان‌ها لاگ می‌شوند و گواهی حفظ تخفیف/مسیر فوت مالک پیاده نشده است.
- S8 (انتقال تخفیف، بخش اول): `POST /api/v1/discount-transfers/precheck` بدون ساخت درخواست، `POST /api/v1/discount-transfers` با تأیید صریح هشدار حقوقی (FR-DT-014) و `GET /api/v1/discount-transfers/{id}` فقط برای مالک. Rule Engine خالص دامنه (S1..S4) تخفیف سنهاب، نسبت (خود/همسر/والد/فرزند)، تطابق گروه خودرو، انتقال قبلی (ماده ۷)، سال ساخت/ارزش/عمر، خسارت مقصد و درخواست فعال را با پیام فارسی و نام قاعده بررسی می‌کند (FR-DT-001..006). قواعد البرز (سال ۱۳۹۰+، سقف ۱۰ میلیارد ریال، عمر ۱۵ سال، بدون خسارت) و پایه شرکت‌های دیگر mock و نسخه‌دارند؛ درخواست دوم برای همان انتقال‌دهنده `409 ACTIVE_TRANSFER_EXISTS` می‌گیرد (FR-DT-011)، درخواست ناموفق ذخیره نمی‌شود و هر ثبت audit می‌شود. SPA مشتری پنل پیش‌بررسی/ثبت با نمایش نتیجه هر قاعده دارد. محدودیت: سنهاب و تأیید نسبت mock هستند؛ آپلود مدرک، وضعیت‌های pending_review/approved/rejected/expired و کارشناس انتقال در S9 می‌آیند.
- PostgreSQL و RLS در این محیط (بدون Docker) در زمان اجرا تأیید نشده‌اند؛ اسکریپت مهاجرت تولید و بازبینی شده و تست‌های دیتابیس روی SQLite/in-memory اجرا می‌شوند.
- CI و image داکر در این محیط اجرا نشده‌اند؛ فایل‌های آن‌ها آماده‌اند.
- APIهای فعلی: `GET /api/v1/public/tenant`، `POST /api/v1/auth/otp/request|verify`، `POST /api/v1/auth/refresh|logout`، `GET /api/v1/auth/me`، `POST|GET /api/v1/inquiries` (S2، mock)، `POST|GET /api/v1/inquiries/{id}/quotes` و `GET /api/v1/quotes/{id}` (S4)، `POST /api/v1/quotes/{id}/orders|...`/`GET /api/v1/me/orders/{id}` و `POST /api/v1/orders/{id}/payments` و callback عمومی (S5)، و `GET /api/v1/me/policies[/{id}]` + `GET /api/v1/policies/{id}/document?token=` (S6). مسیرهای S7: `GET /api/v1/expert/queue`، `GET /api/v1/expert/cases/{id}` و `POST /api/v1/expert/cases/{id}/assign|approve|reject|documents`. انتقال تخفیف (S8/S9): `POST /api/v1/discount-transfers/precheck`، `POST|GET /api/v1/discount-transfers`، `GET /api/v1/discount-transfers/{id}`، `POST|GET /api/v1/discount-transfers/{id}/documents`، `GET /api/v1/discount-transfers/{id}/documents/{documentId}` و مسیرهای کارشناس `GET /api/v1/expert/discount-transfers`، `GET .../{id}`، `POST .../{id}/approve|reject|request-documents` و `GET .../{id}/documents/{documentId}`.
- فونت **Dana** لایسنس تجاری دارد و در مخزن نیست؛ فایل‌های woff2 را طبق `web/shared-ui/fonts/dana/README.md` اضافه کنید. تا آن زمان فونت سیستمی fallback است.
- دامنه production باید `Platform__BaseDomain` و `Platform__IssuerUrl` را از محیط بگیرد.
