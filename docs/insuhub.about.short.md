# InsuHub — پلتفرم SaaS بیمه خودرو برای کارگزاری‌ها

پلتفرم چندمستأجری (Multi-tenant) برای کارگزاری‌های بیمه خودرو، که سفر کامل مشتری را از استعلام تا صدور بیمه‌نامه دیجیتال و مدیریت پرونده‌ها پوشش می‌دهد. پیاده‌سازی بر پایه ASP.NET Core 9، React 19، PostgreSQL/EF Core، با معماری ماژولار (Super Admin / Tenant / Issuer / Customer) و جداسازی داده بر اساس tenant (RLS + query filters).

## نقش و مسئولیت‌ها
- طراحی و پیاده‌سازی معماری ماژولار و مرزهای داده (Core به‌عنوان منبع واحد حقیقت).
- احراز هویت کوکی/ JWT، RBAC، MFA (TOTP) و مدیریت نشست‌ها.
- موتور استعلام با اجرای موازی سرویس‌ها، Decision Engine و تاب‌آوری (retry/backoff/circuit breaker).
- قیمت‌گذاری، سفارش، پرداخت (زرین‌پال)، صدور بیمه‌نامه و تولید PDF فارسی (QuestPDF + فونت Dana).
- انتقال تخفیف (Rule Engine، آپلود مدرک، OCR mock، صف کارشناس).
- پنل‌های Super Admin / Tenant / Issuer / Customer با Razor Pages و SPAهای React.
- صورتحساب، پلن اشتراک، Wizard هشت‌گامی onboarding و گزارش‌های عملیاتی (CSV).
- CI/CD، Docker، تست‌های واحد و integration.

## فناوری‌ها
.NET 9 · ASP.NET Core · EF Core · PostgreSQL · Redis · React 19 · Vite · Tailwind · QuestPDF · Docker · GitHub Actions

## دستاوردها
- ۲۰۰+ تست integration بدون شکست؛ معماری multi-tenant با RLS.
- انتشار PDF فارسی و outbox پایدار برای اعلان‌ها.
- پشتیبانی از آداپتورهای واقعی (Kavenegar/SMS.ir، زرین‌پال) با حالت mock برای توسعه.
