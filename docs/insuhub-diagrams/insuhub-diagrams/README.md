# InsuHub — ER Model & Data Flow Diagrams

بسته نمودارهای مدل داده و جریان داده‌ی پلتفرم «InsuHub» (نسخه ۰.۱، پیش‌نویس).

## محتوا

| فایل | توضیح |
| --- | --- |
| `diagrams/png/er_full.png` | مدل ER کامل: ۲۸ جدول با همه ستون‌ها، کلیدها و روابط |
| `diagrams/png/er_overview.png` | نمای کلی ER (فقط جدول‌ها و روابط، گروه‌بندی‌شده بر اساس دامنه) |
| `diagrams/png/dfd_level0_context.png` | DFD سطح ۰: نمودار زمینه (سیستم و موجودیت‌های بیرونی) |
| `diagrams/png/dfd_level1_processes.png` | DFD سطح ۱: ۹ فرایند اصلی و ۱۲ مخزن داده |
| `diagrams/png/dfd_level2_verification_engine.png` | DFD سطح ۲: موتور استعلام یکپارچه (VER-01..04، اجرای موازی، Fallback) |
| `diagrams/png/dfd_level2_discount_transfer.png` | DFD سطح ۲: اعتبارسنجی انتقال تخفیف (S1..S5 + Rule Engine + مسیر فوت) |
| `diagrams/png/dfd_end_to_end_flow.png` | جریان انتها-به-انتها از استعلام تا صدور |
| `diagrams/svg/*.svg` | همان نمودارها به‌صورت برداری (برای بزرگ‌نمایی بدون افت کیفیت) |
| `data_dictionary.md` | دیکشنری داده: همه جدول‌ها، ستون‌ها، نوع‌ها و قیدها |
| `sources/schema.sql` | اسکریپت PostgreSQL تولیدشده از همین مدل (CREATE TABLE + FK + ایندکس) |
| `sources/er_model.mmd` | همان ER به‌صورت Mermaid `erDiagram` (قابل استفاده در Notion/GitHub/Docs) |
| `sources/*.dot` | سورس Graphviz همه نمودارها (قابل ویرایش) |
| `sources/schema.py, gen_er.py, gen_dfd.py` | منبع واحد مدل و مولدها؛ با `python3 gen_er.py out && python3 gen_dfd.py out` دوباره ساخته می‌شوند |

## نکات مدل‌سازی

- **Multi-tenancy:** جدول‌های علامت‌خورده با `◆T` ستون `tenant_id` دارند (Shared Schema، طبق FR-MT-001/002). برای خوانایی، یال `tenant_id → tenants` فقط برای گروه پلتفرم و کاربران رسم شده است. در SQL برای اعمال خودکار فیلتر tenant، Row-Level Security پیشنهاد می‌شود.
- **منشأ جدول‌ها:** `tenants`، `subscription_plans`، `tenant_usage`، `insurance_company_rulesets` و `discount_transfer_requests` مستقیماً از سند فنی آمده‌اند. بقیه (invoices، orders، quotes، payments، policies، review_tasks، documents، notifications، audit_logs و ...) پیشنهاد طراحی هستند و از نیازمندی‌ها و جریان‌های سند استخراج شده‌اند؛ پیش از پیاده‌سازی باید با تیم فنی بازبینی شوند.
- **تفاوت‌ها با ساختار سند:** در سند، خودروهای مبدأ/مقصد و `RuleSet` به‌صورت JSON تو در تو آمده بودند؛ اینجا برای یکپارچگی و کوئری‌پذیری، خودروها به `vehicles` (FK) و پارامترهای قوانین به ستون‌های جدا نرمال شده‌اند. نقش «مشتری» جدول جدا (`customers`) دارد و `roles` فقط نقش‌های کاربران داخلی را نگه می‌دارد.
- **Enumها** در SQL با `varchar + CHECK` پیاده شده‌اند (مقادیر کامل در `schema.sql` و `data_dictionary.md`).
- **مقادیر قوانین شرکت‌های بیمه** (در `insurance_company_rulesets`) داده‌ی پیکربندی‌اند، نه ثابت کد، و باید با هر شرکت راستی‌آزمایی شوند.
- نماد روابط (Crow's Foot): خط تک = یک، سه‌شاخه = چند، دایره = اختیاری (nullable).
