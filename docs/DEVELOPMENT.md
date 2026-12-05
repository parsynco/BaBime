# راهنمای توسعه (Engineering Handbook)

این فایل پل بین سند و کد است: چگونه محیط را بالا بیاوریم، چه قواعدی را رعایت کنیم و یک تسک چه زمانی «تمام» است. مرجع معماری و استک: `02-architecture.md` بخش ۲.۶.

---

## ۱. پیش‌نیازها

| ابزار | نسخه | توضیح |
| --- | --- | --- |
| .NET SDK | 9.0.x | با `global.json` پین می‌شود؛ شامل ASP.NET Core Runtime |
| Node.js | 22 LTS (یا LTS جاری) | فقط برای SPAها و ابزار Tailwind/Playwright |
| pnpm | 11.5.2 | `corepack enable` |
| EF Core CLI | 9.x | `dotnet tool install --global dotnet-ef` |
| Docker Desktop | جدید | PostgreSQL 16، Redis 7، MinIO، Mailpit |
| Git | جدید | — |
| psql (اختیاری) | 16 | بررسی مستقیم داده و RLS |

> **نگهداشت نسخه:** پشتیبانی رسمی .NET 9 در می ۲۰۲۶ پایان یافته است. کد و معماری این سند مستقل از نسخه است؛ پیش از انتشار تجاری، مهاجرت به **.NET 10 LTS** را در فاز ۵ نقشه راه برنامه‌ریزی کنید (تغییر `TargetFramework` + بازبینی بسته‌ها، بدون تغییر ساختار).

ابزار پیشنهادی: Visual Studio 2022 / Rider برای .NET، VS Code برای `web/` با اکستنشن‌های ESLint، Prettier، Tailwind CSS IntelliSense، Error Lens؛ افزونه EF Core Power Tools اختیاری.

### فونت Dana

فایل‌های لایسنس‌دار فونت در `web/shared-ui/fonts/dana/` قرار می‌گیرند (Regular/Medium/DemiBold/Bold + FaNum). این فایل‌ها **بخشی از مخزن عمومی نیستند**؛ هر توسعه‌دهنده آن‌ها را از مسیر تیم می‌گیرد و CI آن‌ها را از artifact امن تزریق می‌کند. جزئیات مصرف در بخش ۵.۵.

## ۲. راه‌اندازی سریع

```bash
git clone <repo> insuhub && cd insuhub
cp .env.example .env                     # فقط برای docker compose و ابزارها
dotnet restore
pnpm --dir web install

docker compose -f infra/docker-compose.yml up -d postgres
dotnet run --project src/InsuHub.Core --launch-profile http   # مهاجرت‌ها + سه tenant و دو کاربر کارکنان نمونه seed می‌شوند

# بدون Docker: اجرای موقت روی SQLite (پروفایل پیش‌فرض dotnet run)، فایل insuhub-dev.db در پوشه پروژه وب
dotnet run --project src/InsuHub.Core   # launch profile «sqlite»: Database__Provider=Sqlite + Data Source=insuhub-dev.db

# Postgres از محیط/شل (بدون پروفایل):
Database__Provider=Postgres ConnectionStrings__Default='Host=localhost;Database=insuhub;Username=insuhub;Password=insuhub' \
  dotnet run --project src/InsuHub.Core --no-launch-profile

# ترمینال دوم: هر دو SPA با proxy به /api
pnpm --dir web dev
```

سرویس‌های لوکال:

| سرویس | آدرس | نکته |
| --- | --- | --- |
| لندینگ | http://localhost:5000/ | Razor |
| ورود کارکنان | http://localhost:5000/admin/login | کوکی؛ محافظت‌شده |
| پنل مدیریت | http://localhost:5000/admin | داشبورد، کارگزاری‌ها، کاربران، شرکت‌ها/تعرفه/RuleSet (مدیر کل)، حسابرسی |
| API | http://localhost:5000/api/v1 | فعلاً `GET /api/v1/public/tenant` |
| پنل مشتری (dev) | http://localhost:5173 | Vite + proxy `/api` |
| پنل کارشناس (dev) | http://localhost:5174 | Vite + proxy `/api` |
| Postgres | `localhost:5432` | `insuhub` / `insuhub` |
| Redis | `localhost:6379` | — |
| MinIO | http://localhost:9001 | `minio` / `minio12345` |
| Mailpit | http://localhost:8025 | ایمیل‌های لوکال |

### شناسایی tenant در محیط توسعه

- روی هاست .NET: `http://demo-broker.localhost:5000` (زیردامنه tenant).
- در Vite: `VITE_TENANT_CODE=demo-broker` در `web/customer/.env.development`؛ هدر `X-Tenant-Code` از همین مقدار ساخته می‌شود.
- لندینگ: `/start?broker=demo-broker` → ریدایرکت به `http://demo-broker.localhost:5000` (در dev با پورت).

### کاربران seed

| نقش | ورود | رمز | مسیر |
| --- | --- | --- | --- |
| مدیر کل | `admin@insuhub.local` | `Admin!23456` | `/admin` (کوکی) |
| مدیر tenant | `tenant@demo.local` | `Tenant!23456` | `/admin` (کوکی) |
| کارشناس | — | — | از `/admin/users` با نقش «کارشناس صدور» دعوت و از `/admin/invite?token=...` فعال می‌شود (S10) |
| مشتری | `09120000000` | OTP | Sprint 1 — هنوز پیاده نشده |

کاربران کارکنان فقط در Development از `Platform:Staff` خوانده و در حالت PostgreSQL seed می‌شوند. در production این بخش خالی می‌ماند و مدیریت کاربران باید از مسیر امن استقرار انجام شود.

## ۳. متغیرهای محیطی

.NET از Environment Variables و `appsettings.Development.json` می‌خواند؛ کلیدهای تودرتو با `__` (دو زیرخط) نوشته می‌شوند. برای secret لوکال از `dotnet user-secrets` استفاده کنید.

| کلید | مثال | الزامی |
| --- | --- | --- |
| `ConnectionStrings__Default` | `Host=localhost;Database=insuhub;Username=insuhub;Password=insuhub` یا `Data Source=insuhub-dev.db` | با provider انتخاب‌شده؛ بدون آن دموی in-memory |
| `Database__Provider` | `Postgres` (پیش‌فرض) \| `Sqlite` \| `SqlServer` (آینده) | `Sqlite` فقط موقت توسعه/دمو؛ `SqlServer` هنوز پشتیبانی نمی‌شود و استارتاپ خطا می‌دهد |
| `Database__AutoMigrate` | `true` | فقط برای استقرار کنترل‌شده؛ پیش‌فرض `false` |
| `Platform__Staff__0__Email` | `admin@insuhub.local` | فقط Development |
| `Platform__Staff__0__Password` | `Admin!23456` | فقط Development |
| `Redis__Configuration` | `localhost:6379` | ✅ |
| `Jwt__Issuer` / `Jwt__Audience` | `insuhub` / `insuhub-web` | ✅ |
| `Jwt__SigningKey` | رشته تصادفی ۳۲+ بایت | ✅ |
| `Auth__CookieName` | `insuhub.staff.auth` (ثابت در S0) | ❌ |
| `Storage__Endpoint` / `__Bucket` / `__AccessKey` / `__SecretKey` | MinIO لوکال | ✅ |
| `Sms__Provider` | `mock` \| نام provider | ✅ |
| `Payments__Provider` | `mock` \| نام درگاه | ✅ |
| `Verification__Mode` | `mock` \| `live` | ✅ |
| `Platform__BaseDomain` | `insuhub.ir` | ✅ |
| `Platform__DefaultTenantCode` | `demo-broker` | ✅ |
| `Sentry__Dsn` | — | ❌ |
| `VITE_API_BASE_URL` | `/api/v1` (پیش‌فرض dev) | ❌ |
| `VITE_TENANT_CODE` | `demo-broker` (فقط dev) | ❌ |

قواعد: هیچ secret در مخزن؛ `.env.example` فقط کلید و توضیح؛ در production از Secret Manager/Vault استفاده می‌شود؛ فایل فونت Dana هم به‌صورت artifact امن تزریق می‌شود.

## ۴. اسکریپت‌های استاندارد

| دستور | کار |
| --- | --- |
| `dotnet run --project src/InsuHub.Core` | اجرای میزبان (لندینگ + admin + API) |
| `dotnet watch --project src/InsuHub.Core` | اجرای hot-reload بک‌اند |
| `dotnet build -warnaserror` | بیلد سخت‌گیرانه |
| `dotnet test` | تست‌های واحد و integration |
| `dotnet ef migrations add <Name> --project src/InsuHub.Infrastructure --startup-project src/InsuHub.Core` | مهاجرت جدید |
| `dotnet ef database update ...` | اعمال مهاجرت |
| `dotnet ef migrations script --idempotent ...` | اسکریپت استقرار |
| `pnpm --dir web dev` | هر دو SPA (پورت ۵۱۷۳/۵۱۷۴) |
| `pnpm --dir web build` | بیلد SPAها + Tailwind Razor → `src/InsuHub.Core/wwwroot` |
| `pnpm --dir web lint` / `typecheck` | ESLint / `tsc --noEmit` |
| `pnpm --dir web test` | Vitest برای hook/utilityهای پیچیده |
| `pnpm --dir web e2e` | Playwright |
| `pnpm --dir web openapi:types` | تولید typeهای TypeScript از OpenAPI |
| `pnpm --dir web css:razor` | بیلد مستقل Tailwind برای `.cshtml` |

> در Windows از Git Bash استفاده کنید؛ اسکریپت‌های `infra/scripts/*.sh` فقط wrapper نازک همین دستورها هستند.

## ۵. ساختار و قواعد کدنویسی

### ۵.۱ لایه‌بندی هر ماژول

```text
InsuHub.Application/Modules/<Module>/
├─ <Action>Command.cs / <Action>Query.cs     # ورودی use case
├─ <Action>Handler.cs                        # orchestration + تراکنش
├─ <Action>Validator.cs                      # FluentValidation
├─ <Module>Dto.cs                            # خروجی/نگاشت
└─ Ports/                                    # interfaceهای وابسته به بیرون

InsuHub.Core/
├─ Api/<Module>Endpoints.cs                  # فقط HTTP: نگاشت، policy، پاسخ
└─ Pages/Admin/<Area>/<Page>.cshtml(.cs)     # PageModel نازک
```

| قاعده | جزئیات |
| --- | --- |
| No SQL/EF در endpoint یا PageModel | کوئری فقط در Infrastructure/Repository |
| No business logic در endpoint/PageModel | انتقال به Handler/Application |
| No cross-module table access | از سرویس عمومی ماژول دیگر استفاده کن |
| Domain خالص | بدون `Microsoft.AspNetCore.*`، EF، HttpClient |
| C# | `Nullable=enable`، `TreatWarningsAsErrors`، file-scoped namespace، `Async` suffix، `CancellationToken` در همه I/O |
| پول | `long` ریال؛ هرگز `double/decimal` برای مبلغ نهایی بدون گرد کردن صریح |
| تاریخ | `DateOnly`/`DateTimeOffset` (UTC در DB)؛ نمایش شمسی با `PersianCalendar` |
| خطا | `AppException` با کد فصل ۱۳؛ بدون پیام فنی به کاربر |
| DI | ثبت per-module در `Add<Module>()`؛ سرویس‌های scoped پیش‌فرض |

### ۵.۲ قواعد Razor (لندینگ و پنل مدیریت)

- هر صفحه زیر `/admin` با `[Authorize(Policy = "...")]`؛ منو با `IAuthorizationService` ساخته می‌شود.
- همه فرم‌ها `<form method="post">` + `asp-antiforgery="true"`؛ عملیات تغییردهنده هرگز با `GET`.
- منطق در PageModel نمی‌ماند؛ PageModel فقط فراخوانی Handler و نگاشت ViewModel.
- خروجی HTML با Razor escape می‌شود؛ `Html.Raw` ممنوع مگر با داده ثابت و تأیید review.
- استایل فقط با کلاس‌های Tailwind و توکن؛ `style` inline تنها برای تزریق CSS Variable برندینگ.
- کامپوننت مشترک: `Pages/Shared/Components/*` (ViewComponent) با همان کلاس‌های `shared-ui`.

### ۵.۳ قواعد React (پنل مشتری و کارشناس)

- ساختار: `src/routes/<route>/` + `src/features/<feature>/` + `src/lib/api`.
- داده سرور با TanStack Query؛ state سراسری حداقلی (Context برای نشست/برندینگ).
- فرم‌ها: React Hook Form + Zod (اعتبارسنجی تعاملی)؛ **اعتبار نهایی سمت سرور**.
- هیچ متن فارسی hard-code خارج از `src/i18n/fa.ts`؛ هیچ رنگ/فونت hard-code خارج از توکن.
- تاریخ شمسی با `date-fns-jalali`؛ ارقام فارسی فقط در نمایش، ذخیره با لاتین.
- آیکون FontAwesome: `<FontAwesomeIcon icon={...} aria-hidden />` برای تزئینی و `aria-label` برای کنشی.
- Access token فقط در حافظه؛ refresh در کوکی `HttpOnly`؛ **localStorage برای توکن ممنوع**.

### ۵.۴ tenancy در کد

```csharp
// InsuHub.Application/Common/ITenantContext.cs
public interface ITenantContext
{
    bool IsAuthenticated { get; }
    string? TenantCode { get; }   // Sprint 0 با کد tenant؛ شناسه UUID در مدل کامل می‌آید
    Guid? UserId { get; }
    bool IsPlatformAdmin { get; }
}

// InsuHub.Infrastructure/Persistence/InsuHubDbContext.cs
modelBuilder.Entity<StaffUser>()
    .HasQueryFilter(user => IsPlatformAdmin
        || (CurrentTenantCode != null && user.TenantCode == CurrentTenantCode));

// InsuHub.Infrastructure/Persistence/TenantRlsInterceptor.cs
public override async Task ConnectionOpenedAsync(
    DbConnection connection, ConnectionEndEventData eventData, CancellationToken ct = default)
{
    await using var command = connection.CreateCommand();
    command.CommandText =
        "SELECT set_config('app.tenant_code', @tenant_code, false), "
        + "set_config('app.is_platform_admin', @is_platform_admin, false)";
    await command.ExecuteNonQueryAsync(ct);
}
```

در Sprint 0 RLS روی `audit_logs` فعال است: insert باز (برای ثبت ورود پیش از احراز) و select فقط برای مدیر پلتفرم یا tenant جاری. `users` فعلاً فقط Query Filter دارد چون جست‌وجوی ورود باید سراسری باشد؛ RLS آن همراه با مدل کامل tenant در Sprint 1 اضافه می‌شود.

- هیچ کوئری بدون فیلتر tenant؛ Global Query Filter + RLS دو لایه دفاعی‌اند.
- `IgnoreQueryFilters()` فقط در سرویس‌های `PlatformAdmin` و با Audit اجباری.
- در Hangfire jobs، `TenantId` بخشی از ورودی job است و context دستی set می‌شود.
- تست نشت: دو tenant seed و تلاش دسترسی متقابل برای هر endpoint.

### ۵.۵ سیستم طراحی (Tailwind + FontAwesome + Dana)

منبع واحد: `web/shared-ui`.

```css
/* web/shared-ui/tokens.css */
:root {
  --brand-primary: #0f6f5c;
  --brand-secondary: #f2b544;
  --surface: #ffffff;
  --radius-md: 0.75rem;
  --font-sans: "Dana", "Dana-FaNum", ui-sans-serif, system-ui, sans-serif;
}

@font-face {
  font-family: "Dana";
  src: url("../fonts/dana/Dana-Regular.woff2") format("woff2");
  font-weight: 400;
  font-display: swap;
}
/* Medium / DemiBold / Bold + Dana-FaNum به همین شکل */
```

```js
// web/shared-ui/tailwind.preset.js
module.exports = {
  theme: {
    extend: {
      colors: {
        brand: { DEFAULT: "var(--brand-primary)", secondary: "var(--brand-secondary)" },
        surface: "var(--surface)",
      },
      fontFamily: { sans: ["var(--font-sans)"] },
      borderRadius: { md: "var(--radius-md)" },
    },
  },
};
```

- سه بیلد Tailwind: `web/customer`، `web/issuer`، `src/InsuHub.Core/wwwroot/css/site.css`؛ هر سه از preset واحد استفاده می‌کنند.
- آیکون‌ها: FontAwesome 6 (Free برای شروع؛ Pro در صورت خرید لایسنس)؛ import فقط آیکون‌های مصرف‌شده.
- وزن‌های فونت: حداکثر دو فایل در بار اول (Regular + Bold)؛ بقیه `font-display: swap`.
- فونت و چیدمان قفل است؛ تنها رنگ/لوگو/نام از برندینگ tenant می‌آید (۲.۶.۳).

## ۶. راهبرد تست

| سطح | ابزار | چه چیزی | هدف پوشش |
| --- | --- | --- | --- |
| Unit | xUnit | قواعد قیمت، Rule Engine، گذار وضعیت، نرمال‌سازی ورودی | ۹۰٪ منطق دامنه |
| Integration | xUnit + WebApplicationFactory + Testcontainers (Postgres) | endpointها، RLS، idempotency، audit، Razor auth | مسیرهای P0 |
| Contract | OpenAPI snapshot + typeهای تولیدی | هم‌خوانی React و API | همه endpointها |
| Front unit | Vitest | hook/utilityهای پیچیده (نه هر کامپوننت) | منطق فرانت |
| E2E | Playwright | لندینگ → `/start` → استعلام → صدور؛ پنل کارشناس؛ admin | سناریوهای بحرانی |
| Load | k6 | استعلام موازی، صف کارشناس | NFR-PERF |
| Accessibility | axe (Playwright) | فرم‌ها، کنتراست، کیبورد | NFR-UX-002 |

### دود-تست‌های S13

- **E2E سفر پایلوت:** `dotnet test tests/InsuHub.Api.IntegrationTests --filter FullyQualifiedName~PilotJourney` مسیر واقعی HTTP را می‌رود: OTP مشتری → ثبت استعلام → نرخ‌گیری → پذیرش Quote → پرداخت mock → callback → صدور بیمه‌نامه → دانلود PDF.
- **دود-تست بار:** `dotnet test tests/InsuHub.Api.IntegrationTests --filter FullyQualifiedName~LoadSmokeTests --logger "console;verbosity=detailed"` با ۶۰ درخواست و هم‌زمانی ۱۰ روی `/health`، `/` و `/admin/login`؛ p95 در خروجی چاپ می‌شود (آستانه شکست ۵ ثانیه). این جایگزین k6 برای بنچمارک نیست و فقط خطای هم‌زمانی/رگرسیون سنگین را می‌گیرد.
- **امنیت گزارش‌ها:** `ReportAccessSecurityTests` ریدایرکت ناشناس، ۴۰۳ مدیر tenant روی CSV سراسری و صفحات پلتفرم، و نادیده گرفتن پارامتر `tenant` جعلی را می‌سنجد.

### پیامک واقعی (SMS)

- پیش‌فرض `Sms:Provider=mock` است و پیامک فقط در لاگ ثبت می‌شود؛ برای پایلوت `Sms__Provider=kavenegar|smsir`، `Sms__ApiKey` و `Sms__Sender` (و در صورت نیاز `Sms__BaseUrl` برای پروکسی) تنظیم شود. نبود کلید/شماره هنگام استارت خطا می‌دهد تا در محیط واقعی بی‌صدا به mock برنگردیم.
- آداپتورهای HTTP در `Infrastructure/Notifications/HttpSmsSender.cs` هستند و OTP مشتری و اعلان صدور بیمه‌نامه از `ISmsSender` عبور می‌کنند؛ پیامک اعلان انتقال تخفیف همچنان mock/لاگ است.
- تست‌ها با `HttpMessageHandler` جعلی‌اند (`SmsSenderTests`) و به شبکه وابسته نیستند؛ پیامک ناموفق با `HttpRequestException` به فراخواننده برمی‌گردد.

### Mock و Sandbox

- هر Adapter پیاده‌سازی `mock` دارد و با `Verification__Mode=mock` فعال می‌شود.
- سناریوهای mock: موفق، مغایرت، در دسترس نبودن، تأخیر (برای تست timeout).
- داده mock در `infra/seed/fixtures`؛ هیچ داده واقعی در مخزن نیست.
- Playwright با `webServer` میزبان .NET و Vite را بالا می‌آورد؛ تست‌ها روی داده seed اجرا می‌شوند.

## ۷. گردش کار Git

| شاخه | کاربرد |
| --- | --- |
| `main` | قابل انتشار؛ محافظت‌شده |
| `feat/<scope>-<short>` | ویژگی |
| `fix/<scope>-<short>` | رفع باگ |
| `chore/*` | زیرساخت/ابزار |

- Commit: `type(scope): message` (feat/fix/refactor/test/docs/chore) + شناسه FR در بدنه.
- PR: توضیح تغییر، لینک FR، چک‌لیست DoD، اسکرین‌شات برای UI، حداقل یک بازبین.
- مهاجرت EF Core، typeهای تولیدی OpenAPI و تغییر `.env.example` در همان PR تغییر کد می‌آیند.
- ادغام squash؛ حذف شاخه پس از ادغام.

## ۸. CI/CD

```text
PR:  dotnet restore → build (warnings-as-errors) → dotnet test
     → pnpm install --frozen-lockfile → build SPA/Razor CSS
     → ef migrations script --idempotent (drift check)

main:      + ساخت image (infra/Dockerfile) → staging → migration → smoke
release:   approve → ef database update → deploy → پایش ۳۰ دقیقه
```

گردش‌کار فعلی: `.github/workflows/ci.yml`. Playwright/E2E و انتشار image در Sprintهای بعد به CI اضافه می‌شوند؛ Dockerfile و سرویس `app` در compose آماده‌اند ولی در این محیط اجرا نشده‌اند.

- شکست هر مرحله = عدم ادغام.
- مهاجرت‌ها فقط رو به جلو و سازگار با نسخه قبل (expand/contract)؛ rollback با اسکریپت جبران، نه حذف مهاجرت.
- هیچ release بدون release note (برای همه tenantها).
- فونت Dana و آیکون‌های لایسنس‌دار از artifact امن تزریق می‌شوند؛ کلید لایسنس در مخزن نیست.

## ۹. چک‌لیست Definition of Ready

- [ ] شناسه FR و معیار پذیرش مشخص است.
- [ ] وابستگی‌ها (مدل داده، API، adapter) آماده یا mock دارند.
- [ ] تصمیم‌های باز مرتبط بسته شده‌اند (یا فرض مستند شده).
- [ ] تخمین و مالک مشخص است.
- [ ] اثر امنیتی/tenancy و اثر روی هر سه سطح UI بررسی شده است.

## ۱۰. Definition of Done

- [ ] کد با معیار پذیرش FR منطبق و تست‌شده است.
- [ ] تست واحد برای منطق جدید؛ تست integration برای endpoint جدید.
- [ ] بررسی tenant و مجوز در مسیرهای جدید (تست ۴۰۳/۴۰۴ و تست anti-forgery در Razor).
- [ ] خطاها با کد فصل ۱۳ و پیام کاربرپسند.
- [ ] لاگ ساخت‌یافته Serilog با `traceId`؛ داده حساس ماسک‌شده.
- [ ] Audit برای اقدام حساس.
- [ ] OpenAPI به‌روز و `pnpm openapi:types` اجراشده؛ type دستی ممنوع.
- [ ] UI: فقط توکن و کلاس Tailwind؛ بدون رنگ/فونت hard-code؛ آیکون‌ها label دارند؛ RTL و اعداد فارسی بررسی شده.
- [ ] `dotnet build -warnaserror`، `dotnet test`، lint/typecheck سبز؛ بدون TODO رهاشده بدون تسک.
- [ ] بازبینی همتا انجام شده؛ برای UI اسکرین‌شات/ضبط کوتاه.
- [ ] release note در صورت تغییر قابل‌مشاهده برای کاربر.

## ۱۱. پایش و اشکال‌زدایی

- هر پاسخ API هدر `X-Trace-Id` دارد؛ همان شناسه در Serilog و Audit.
- برای دیدن لاگ یک درخواست: `traceId` را در Seq/ابزار لاگ جست‌وجو کنید.
- ابزارهای لوکال: Scalar (`/scalar/v1`)، Hangfire Dashboard (`/admin/jobs` فقط در Development و با نقش مدیر کل)، Mailpit، `psql` برای بررسی RLS.
- برای بررسی RLS: `SET app.tenant_code = '<code>'; SET app.is_platform_admin = 'false'; SELECT ...` و مقایسه با tenant دیگر.
- خطاهای Adapter را با `integration_logs` و وضعیت Circuit Breaker بررسی کنید، نه با حدس.

## ۱۲. کارهای ممنوع (Anti-patterns)

| ممنوع | جایگزین |
| --- | --- |
| کوئری بدون tenant | `TenantContext` + Global Query Filter + RLS |
| محاسبه مبلغ در فرانت یا Razor | سرویس قیمت‌گذاری در Application |
| منطق بیمه‌ای hard-code | RuleSet/تعریف پارامتر |
| تغییر وضعیت با UPDATE مستقیم | جدول گذار + `OrderStateMachine` |
| فراخوانی مستقیم سرویس بیرونی از use case | Adapter + Polly (timeout/retry/circuit breaker) |
| ارسال پیامک در مسیر درخواست | Outbox + Hangfire |
| ذخیره PII در لاگ | ماسک در Serilog |
| افزودن feature flag per-tenant | flag پلتفرم/پلن |
| رنگ/فونت inline در کامپوننت | توکن `shared-ui` |
| توکن JWT در localStorage | حافظه + refresh کوکی `HttpOnly` |
| `Html.Raw` با ورودی کاربر | Razor escape یا sanitizer |

## ۱۳. Provider دیتابیس: SQLite موقت، SQL Server مقصد

### ۱۳.۱ وضعیت فعلی

| محیط | Provider | نحوه ساخت schema |
| --- | --- | --- |
| تست واحد/integration | in-memory یا SQLite (`Data Source=:memory:`) | EF model |
| توسعه/دمو محلی (پروفایل `sqlite` در `launchSettings.json`) | **SQLite فایل** (`Database:Provider=Sqlite`) | `EnsureCreated` از model |
| staging/production امروز | **PostgreSQL** | migrationهای EF (`Npgsql`) + RLS |
| مقصد آینده | **SQL Server (MSSQLSERVER)** | migration جداگانه + RLS معادل (بخش ۱۳.۲) |

انتخاب provider با `Database:Provider` و connection string انجام می‌شود (کد: `Infrastructure/DependencyInjection.cs`). پروفایل پیش‌فرض `dotnet run` یعنی `sqlite`؛ برای Postgres از `--launch-profile http` (یا دو متغیر محیطی با `--no-launch-profile`) استفاده کنید. تست‌های integration به `launchSettings.json` کاری ندارند و بدون connection string روی in-memory اجرا می‌شوند، بنابراین SQLite در آن‌ها دخالت نمی‌کند. `Sqlite` فقط برای توسعه/دمو است: migrationها provider-specific هستند و مسیر SQLite آن‌ها را اعمال نمی‌کند. **هیچ داده واقعی یا داده کارگزاری در SQLite نگهداری نمی‌شود** و این فایل در `.gitignore` است.

> قاعده: SQLite هرگز محیط staging/production نیست. اگر تستی فقط روی SQLite سبز شد ولی روی SQL Server/Postgres رفتار متفاوت داشت، معیار قبولی همان Provider هدف است.

دو نکته عملی SQLite که در S13 دیده شد: (۱) `ORDER BY` روی `DateTimeOffset` پشتیبانی نمی‌شود؛ مرتب‌سازی این ستون‌ها یا با ستون قابل‌تبدیل (مثل شماره فاکتور) یا سمت کلاینت انجام می‌شود. (۲) شمارنده مصرف OCR/SMS پلن (`IConsumptionCounter`) در جدول `tenant_consumption` با کلید مرکب `(tenant_code, kind, period)` و دوره `yyyy-MM` (ماه UTC) ذخیره می‌شود؛ migration `TenantConsumption` آن را با RLS می‌سازد و در SQLite با `EnsureCreated` ایجاد می‌شود. فقط اجرای بدون connection string (in-memory) از شمارنده درون‌حافظه استفاده می‌کند. افزایش شمارنده برای درخواست‌های هم‌زمان اولین رکورد، با یک بار retry روی قید یکتا مدیریت می‌شود.

### ۱۳.۲ پیش‌نیازهای فنی مهاجرت به SQL Server

**۱) بسته و نسخه**

- افزودن `Microsoft.EntityFrameworkCore.SqlServer` با همان نسخه `9.0.0` به `InsuHub.Infrastructure` (هم‌راستا با `Npgsql.EntityFrameworkCore.PostgreSQL` و `EF Core`).
- ثبت `UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure(...))`؛ پارامترهای retry از config (تعداد تلاش/تأخیر) خوانده شوند.
- `Microsoft.Data.SqlClient` را با `Encrypt=True;TrustServerCertificate=False` و `Application Name=InsuHub` استفاده کنید؛ گواهی TLS معتبر الزامی است.

**۲) Migration جداگانه (مسدودکننده)**

- migrationهای موجود با annotationهای Npgsql تولید شده‌اند (`NpgsqlValueGenerationStrategy`, `uuid`, `timestamp with time zone`) و **قابل اعمال روی SQL Server نیستند**.
- راه‌حل: assemblies جداگانه migration برای هر provider (مثلاً `InsuHub.Infrastructure.Migrations.Postgres` و `.SqlServer`) و `MigrationsAssembly(...)` بر اساس provider؛ یا baseline تازه برای SQL Server با `dotnet ef migrations add InitialSqlServer` روی provider جدید.
- snapshot مدل هر provider جدا نگه داشته شود؛ drift check در CI برای هر دو اجرا شود (`ef migrations script --idempotent`).
- اسکریپت استقرار: `--idempotent` برای هر نسخه؛ اجرای migration در pipeline جدا از استارتاپ اپ.

**۳) ایزولاسیون tenant (RLS معادل)**

- `TenantRlsInterceptor` فعلی `set_config('app.tenant_code', ...)` را فقط روی `NpgsqlConnection` اجرا می‌کند؛ برای SQL Server باید `sp_set_session_context @key=N'app.tenant_code', @value=..., @read_only=1` پیاده شود.
- در PostgreSQL لایه اول RLS با policy است. معادل SQL Server: `CREATE SECURITY POLICY` + inline table-valued predicate روی `SESSION_CONTEXT(N'app.tenant_code')` برای `audit_logs` و `users` (و هر جدول tenant-scoped جدید).
- Query Filter‌های EF حفظ می‌شوند (لایه دوم)؛ RLS باید با login کم‌دسترسی تست شود، نه با `sa`/`db_owner` که RLS را دور می‌زند.
- تست نشت داده باید در CI روی SQL Server اجرا شود (دو tenant + تلاش دسترسی متقابل برای هر endpoint).

**۴) نوع داده‌ها و نگاشت مدل**

| مفهوم | Postgres امروز | SQL Server |
| --- | --- | --- |
| شناسه رکورد | `bigint` identity | `bigint IDENTITY(1,1)` — همان `ValueGeneratedOnAdd` بدون annotation اختصاصی provider |
| شناسه دامنه | `uuid` | `uniqueidentifier` (بدون تغییر در کد؛ فقط نگاشت provider) |
| زمان | `timestamp with time zone` | `datetimeoffset(7)` |
| متن فارسی | `character varying(n)` | `nvarchar(n)` با collation فارسی |
| اعشار/مبلغ | `bigint` ریال | `bigint` ریال (بدون تغییر؛ `decimal` ممنوع) |
| بولی/شمارنده | `boolean` | `bit` |

- برای ستون‌های متنی جست‌وجو‌شونده (کد کارگزاری، ایمیل، شماره پلاک) collation صریح تعیین شود: `Persian_100_CI_AS_SC` برای متن فارسی؛ و برای کلیدهای لاتین/یکتا (کد tenant، ایمیل، کد شرکت) `nchar/nvarchar` با collation حساس به حروف یا نرمال‌سازی سمت اپ.
- **نکته رفتاری:** collation پیش‌فرض SQL Server معمولاً case-insensitive است، ولی Postgres case-sensitive. تست‌های یکتایی/تطبیق کد باید پیامد این تفاوت را پوشش دهند (مثلاً `ABC` و `abc`).
- SQL Server برای `rowversion` از نوع `rowversion` استفاده می‌کند؛ کد فعلی قفل خوش‌بینانه دستی با ستون `Version` دارد و نباید به `rowversion` تغییر کند مگر با بازبینی دامنه.

**۵) کارایی و گزارش‌ها**

- `ReportService` امروز همه ردیف‌های tenant را می‌خواند و aggregation را در حافظه انجام می‌دهد؛ پیش از Pilot با حجم واقعی، aggregation باید به SQL منتقل شود (`GROUP BY`, `SUM`, filtered index).
- ایندکس‌های لازم: `(tenant_code, created_at)` روی سفارش/استعلام/audit، `(tenant_code, status)`، و ایندکس فیلترشده برای پرونده‌های `PendingReview`/`PendingDocuments`.
- Query Store فعال؛ کوئری‌های گزارش با `OPTION (RECOMPILE)` در صورت skew؛ command timeout جدا برای گزارش/export.
- Replica فقط-خواندنی برای گزارش‌های سنگین مجاز است، اما داده tenant باید همان‌جا هم فیلتر شود.

**۶) استقرار، پشتیبان و دسترسی**

- login اختصاصی اپ با حداقل مجوز (`db_datareader`/`db_datawriter` + `EXECUTE` روی predicateها)؛ `sa`, `db_owner` و Windows Auth ادمین فقط برای عملیات.
- Backup: Full روزانه + Differential + Log (RPO ≤ ۱۵ دقیقه)، تست بازیابی ماهانه؛ برای HA، AlwaysOn AG یا Azure SQL با failover خودکار.
- رمزنگاری: TDE روشن + TLS اجباری؛ secret در Vault/Secret Manager، نه appsettings.
- نگهداشت/آرشیو: پارتیشن یا job پاک‌سازی `audit_logs`/لاگ‌های یکپارچگی طبق NFR-DATA.

**۷) مهاجرت داده و cutover (اگر Postgres در production داده دارد)**

- نقشه ستون‌به‌ستون برای نوع‌های همین بخش؛ تبدیل `timestamptz` به `datetimeoffset` با UTC صریح.
- مهاجرت tenant به tenant با شمارش ردیف و checksum (مثلاً `SUM(cast(id as bigint))` + hash چند ستون کلیدی) در مبدأ و مقصد.
- دوره dual-run با خواندن از SQL Server و نوشتن در هر دو (یا freeze کوتاه)؛ rollback با برگشت connection string و توقف نوشتن دوم.
- قبل از cutover: تمرین بازیابی backup و تست smoke روی staging با داده واقعی anonymize‌شده.

**۸) CI و تست**

- ماتریس تست: SQLite برای سرعت (منطق سرویس/صفحه) + SQL Server (Testcontainers) برای migration، RLS، قیدهای یکتایی و گزارش.
- تست‌های اجباری پیش از پذیرش SQL Server:
  - `migrations` از دیتابیس خالی و از نسخه قبلی (upgrade path).
  - ایزولاسیون tenant در هر دو لایه (RLS و query filter) با login غیرادمین.
  - برابری نتیجه گزارش‌ها (تعداد/جمع مبلغ) بین Postgres و SQL Server روی fixture یکسان.
  - هم‌زمانی: پرداخت تکراری/قفل خوش‌بینانه پرونده و دعوت با صندلی پر.

### ۱۳.۳ معیار پذیرش «آماده SQL Server»

- [ ] provider در DI + config اضافه شده و `Database:Provider=SqlServer` اپ را با خطای واضح در نبود connection string متوقف می‌کند.
- [ ] migration مستقل SQL Server از دیتابیس خالی و از نسخه قبلی سبز است.
- [ ] RLS معادل با `SESSION_CONTEXT` و تست نشت tenant روی SQL Server سبز است.
- [ ] همه تست‌های موجود روی SQL Server (Testcontainers) سبز یا با دلیل مستند skip شده‌اند.
- [ ] گزارش‌های سنگین به SQL منتقل شده و p95 صفحه گزارش در حجم pilot قابل قبول است.
- [ ] backup/restore و failover یک‌بار تمرین شده و در runbook ثبت شده است.
- [ ] ADR جدید یا به‌روزرسانی **ADR-003 (DB)** و **ADR-004 (ORM/Npgsql)** برای انتخاب SQL Server و دلیل آن ثبت شده است (پشتیبانی سازمانی، مجوز، مهارت تیم، نیاز مشتری) و ADRها بدون متناقض‌گویی باقی نمی‌مانند.

## ۱۴. مسیر یادگیری سریع کد

1. `src/InsuHub.Core/Program.cs` — ترکیب احراز هویت، tenancy، Surface Router و DI.
2. `src/InsuHub.Infrastructure/Persistence` — DbContext، Query Filter، RLS interceptor.
3. `src/InsuHub.Application/Modules/Verification` — الگوی Adapter + موازی‌سازی.
4. `src/InsuHub.Application/Modules/Rules` — ارزیابی RuleSet و Dry Run.
5. `src/InsuHub.Core/Pages/Public` — لندینگ و `/start` (مسیر ورود مشتری).
6. `web/customer/src/routes` — جریان کامل مشتری در React.
