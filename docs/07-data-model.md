# فصل ۷ — مدل داده

## ۷.۱ قواعد عمومی

| قاعده | جزئیات |
| --- | --- |
| شناسه | `uuid` با `gen_random_uuid()` برای همه موجودیت‌های دامنه |
| زمان | `timestamptz`؛ نمایش شمسی در لایه ارائه |
| پول | `bigint` به ریال؛ بدون اعشار |
| درصد | `numeric(5,2)` |
| داده متغیر | `jsonb` فقط برای RuleSet، snapshotها و payload یکپارچگی |
| حذف | soft delete (`deleted_at`) برای موجودیت‌های عملیاتی؛ حذف فیزیکی فقط طبق سیاست نگهداشت |
| tenant | همه جداول دامنه `tenant_id NOT NULL` + FK + RLS |
| نام‌گذاری | جدول جمع snake_case؛ FK به شکل `<entity>_id` |
| ایندکس tenant-first | هر ایندکس ترکیبی با `tenant_id` شروع می‌شود |
| یکتا بودن | کلیدهای طبیعی یکتا در سطح tenant، نه سراسری (مثلاً شماره بیمه‌نامه per شرکت) |

## ۷.۲ ERD (نمای سطح بالا)

```text
tenants ─┬─ tenant_domains
         ├─ users ─── user_roles ─── roles
         ├─ customers ─┬─ vehicles
         │             └─ verification_runs ─┬─ verification_results
         │                                   └─ quotes ─┐
         ├─ orders ◄───────────────────────────────────┘
         │   ├─ payments
         │   ├─ policies ─── documents
         │   ├─ discount_transfer_requests ─── documents
         │   └─ order_events
         ├─ rule_sets ── (insurance_companies, insurance_products)
         ├─ subscriptions ── subscription_plans
         │   └─ tenant_usage / invoices ── invoice_items
         ├─ notifications
         └─ audit_logs

سراسری (بدون tenant_id): insurance_companies, insurance_products, coverages,
                          tariffs, subscription_plans, roles, feature_flags,
                          notification_templates
```

## ۷.۳ فهرست جداول

| گروه | جدول | توضیح |
| --- | --- | --- |
| پلتفرم | `tenants` | کارگزاری |
| | `tenant_domains` | دامنه/زیردامنه با وضعیت تأیید |
| | `subscription_plans` | پلن‌ها و قیمت (فصل ۱۴) |
| | `subscriptions` | اشتراک هر tenant، دوره، وضعیت |
| | `tenant_usage` | مصرف دوره‌ای |
| | `invoices` / `invoice_items` | صورتحساب و اقلام |
| | `feature_flags` | فلگ سطح پلتفرم/پلن |
| | `platform_settings` | تنظیمات سراسری key-value |
| هویت | `users` | مشتری/کارکنان/پلتفرم |
| | `roles` / `user_roles` | RBAC |
| | `refresh_tokens` | نشست‌ها، چرخش و ابطال |
| | `otp_codes` | کد یک‌بارمصرف |
| | `customer_consents` | رضایت‌نامه استعلام/حریم خصوصی |
| کاتالوگ | `insurance_companies` | شرکت‌های بیمه |
| | `insurance_products` | محصول (ثالث/بدنه) و پوشش‌هایش |
| | `coverages` | پوشش‌ها و سقف‌ها |
| | `tariffs` | تعرفه سالانه per شرکت/محصول |
| | `rule_sets` | قواعد انتقال تخفیف/سال تولید، نسخه‌دار |
| مشتری | `customers` | بیمه‌گذار (tenant-scoped) |
| | `vehicles` | وسیله نقلیه با پلاک/سال/دسته |
| استعلام | `verification_runs` | یک اجرای استعلام (موازی) برای یک Case |
| | `verification_results` | نتیجه هر سرویس (VER-01..04) |
| | `decision_engine_results` | تصمیم نهایی + دلیل |
| قیمت | `quotes` | نرخ هر شرکت با snapshot و اعتبار |
| سفارش | `orders` | پرونده/سفارش |
| | `order_events` | تاریخچه تغییر وضعیت و اقدامات |
| | `order_notes` | یادداشت داخلی کارشناس |
| پرداخت | `payments` | تراکنش درگاه |
| | `refunds` | بازگشت وجه |
| صدور | `policies` | بیمه‌نامه صادرشده |
| | `policy_endorsements` | الحاقیه/ابطال |
| انتقال تخفیف | `discount_transfer_requests` | درخواست انتقال |
| | `relationship_verifications` | تأیید نسبت (API/OCR/دستی) |
| فایل | `documents` | متادیتای فایل + لینک storage |
| یکپارچگی | `integration_logs` | لاگ request/response هر adapter |
| | `outbox_events` | رویدادهای دامنه برای انتشار |
| اعلان | `notifications` | صف/سابقه ارسال |
| | `notification_templates` | قالب‌ها (سراسری) |
| ممیزی | `audit_logs` | اقدامات حساس (append-only) |
| گزارش | `report_exports` | خروجی‌های تولیدشده |

## ۷.۴ DDL هسته (مرجع پیاده‌سازی)

```sql
-- ============ پلتفرم ============
CREATE TABLE tenants (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  name varchar(255) NOT NULL,
  code varchar(50) NOT NULL UNIQUE,
  legal_name varchar(255),
  national_id varchar(10),
  status text NOT NULL DEFAULT 'trial'
    CHECK (status IN ('trial','active','suspended','terminated')),
  branding jsonb NOT NULL DEFAULT '{}'::jsonb,
  settings jsonb NOT NULL DEFAULT '{}'::jsonb,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE tenant_domains (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id) ON DELETE CASCADE,
  domain varchar(255) NOT NULL UNIQUE,
  is_primary boolean NOT NULL DEFAULT false,
  verified_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_tenant_domains_tenant ON tenant_domains(tenant_id);

-- ============ هویت ============
CREATE TABLE users (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid REFERENCES tenants(id),           -- NULL برای نقش‌های پلتفرم
  email citext UNIQUE,
  mobile varchar(11) UNIQUE,
  full_name varchar(255),
  national_id varchar(10),
  password_hash text,
  status text NOT NULL DEFAULT 'invited'
    CHECK (status IN ('invited','active','suspended')),
  mfa_enabled boolean NOT NULL DEFAULT false,
  last_login_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_users_tenant ON users(tenant_id);
CREATE INDEX idx_users_tenant_status ON users(tenant_id, status);

CREATE TABLE roles (
  code varchar(50) PRIMARY KEY,       -- customer, issuance_expert, ...
  name varchar(100) NOT NULL,
  scope text NOT NULL CHECK (scope IN ('self','tenant','platform'))
);

CREATE TABLE user_roles (
  user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
  role_code varchar(50) NOT NULL REFERENCES roles(code),
  assigned_by uuid REFERENCES users(id),
  assigned_at timestamptz NOT NULL DEFAULT now(),
  PRIMARY KEY (user_id, role_code)
);

-- ============ مشتری و خودرو ============
CREATE TABLE customers (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  user_id uuid REFERENCES users(id),
  national_id varchar(10) NOT NULL,
  birth_date date NOT NULL,
  full_name varchar(255),
  mobile varchar(11) NOT NULL,
  postal_code varchar(10),
  address text,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  deleted_at timestamptz
);
CREATE UNIQUE INDEX uq_customers_tenant_nid ON customers(tenant_id, national_id)
  WHERE deleted_at IS NULL;

CREATE TABLE vehicles (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  plate varchar(20) NOT NULL,          -- نرمال‌شده: 12الف345-67
  category text NOT NULL CHECK (category IN ('passenger','motorcycle','autocar','cargo')),
  manufacturer varchar(100),
  model varchar(100),
  production_year int,
  estimated_value bigint,
  owner_national_id varchar(10),
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX uq_vehicles_tenant_plate ON vehicles(tenant_id, plate);

-- ============ استعلام ============
CREATE TABLE verification_runs (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  customer_id uuid NOT NULL REFERENCES customers(id),
  vehicle_id uuid REFERENCES vehicles(id),
  idempotency_key varchar(100) NOT NULL,
  status text NOT NULL DEFAULT 'running'
    CHECK (status IN ('running','completed','failed','partial')),
  decision text,                       -- PROCEED | PROCEED_WITH_REVIEW | CORRECT_INPUT | REJECT | PENDING_PROVIDER
  decision_reason jsonb,
  started_at timestamptz NOT NULL DEFAULT now(),
  completed_at timestamptz,
  UNIQUE (tenant_id, idempotency_key)
);
CREATE INDEX idx_verification_runs_tenant_created ON verification_runs(tenant_id, started_at DESC);

CREATE TABLE verification_results (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  run_id uuid NOT NULL REFERENCES verification_runs(id) ON DELETE CASCADE,
  service text NOT NULL CHECK (service IN ('VER-01','VER-02','VER-03','VER-04')),
  status text NOT NULL CHECK (status IN ('success','mismatch','not_found','unavailable','timeout','invalid_input')),
  payload jsonb,                       -- پاسخ نرمال‌شده
  provider_request_id varchar(100),
  latency_ms int,
  error_code varchar(50),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_verification_results_run ON verification_results(run_id);

-- ============ قیمت ============
CREATE TABLE quotes (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  run_id uuid NOT NULL REFERENCES verification_runs(id),
  customer_id uuid NOT NULL REFERENCES customers(id),
  vehicle_id uuid NOT NULL REFERENCES vehicles(id),
  insurance_company_id uuid NOT NULL,
  product_code text NOT NULL,          -- third_party | body
  rule_set_id uuid,
  rule_set_version int,
  tariff_id uuid,
  premium_base bigint NOT NULL,
  discount_percent numeric(5,2) NOT NULL DEFAULT 0,
  discount_amount bigint NOT NULL DEFAULT 0,
  extras jsonb NOT NULL DEFAULT '[]'::jsonb,   -- پوشش‌های اضافی
  extras_amount bigint NOT NULL DEFAULT 0,
  tax_amount bigint NOT NULL DEFAULT 0,
  total_amount bigint NOT NULL,
  breakdown jsonb NOT NULL,
  valid_until timestamptz NOT NULL,
  status text NOT NULL DEFAULT 'active'
    CHECK (status IN ('active','expired','consumed','void')),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_quotes_tenant_run ON quotes(tenant_id, run_id);
CREATE INDEX idx_quotes_tenant_status ON quotes(tenant_id, status, valid_until);

-- ============ سفارش ============
CREATE TABLE orders (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  order_no bigint GENERATED ALWAYS AS IDENTITY,
  quote_id uuid NOT NULL REFERENCES quotes(id),
  customer_id uuid NOT NULL REFERENCES customers(id),
  vehicle_id uuid NOT NULL REFERENCES vehicles(id),
  status text NOT NULL DEFAULT 'pending_payment'
    CHECK (status IN ('draft','pending_payment','paid','pending_review',
                      'pending_documents','escalated','issuing','issued',
                      'rejected','cancelled','refunded','failed')),
  decision text,
  requires_review boolean NOT NULL DEFAULT false,
  assigned_to uuid REFERENCES users(id),
  assigned_at timestamptz,
  total_amount bigint NOT NULL,
  discount_transfer_request_id uuid,
  rejection_reason_code varchar(50),
  rejection_note text,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (tenant_id, order_no)
);
CREATE INDEX idx_orders_tenant_status_created ON orders(tenant_id, status, created_at DESC);
CREATE INDEX idx_orders_tenant_assigned ON orders(tenant_id, assigned_to)
  WHERE status IN ('paid','pending_review','pending_documents','escalated');

CREATE TABLE order_events (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  order_id uuid NOT NULL REFERENCES orders(id) ON DELETE CASCADE,
  event_type varchar(60) NOT NULL,
  from_status text,
  to_status text,
  actor_id uuid REFERENCES users(id),
  actor_type text NOT NULL DEFAULT 'system' CHECK (actor_type IN ('system','user','integration')),
  payload jsonb,
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_order_events_order ON order_events(order_id, created_at);

-- ============ پرداخت ============
CREATE TABLE payments (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  order_id uuid NOT NULL REFERENCES orders(id),
  gateway varchar(50) NOT NULL,
  amount bigint NOT NULL,
  status text NOT NULL DEFAULT 'initiated'
    CHECK (status IN ('initiated','redirected','verified','failed','cancelled','refunded')),
  authority varchar(255),
  reference_id varchar(255),
  idempotency_key varchar(100) NOT NULL,
  paid_at timestamptz,
  raw_response jsonb,
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (tenant_id, idempotency_key)
);
CREATE INDEX idx_payments_order ON payments(order_id);
CREATE INDEX idx_payments_tenant_status ON payments(tenant_id, status, created_at);

-- ============ صدور ============
CREATE TABLE policies (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  order_id uuid NOT NULL REFERENCES orders(id),
  insurance_company_id uuid NOT NULL,
  policy_number varchar(100) NOT NULL,
  tracking_code varchar(100),
  product_code text NOT NULL,
  starts_at date NOT NULL,
  ends_at date NOT NULL,
  issued_at timestamptz NOT NULL DEFAULT now(),
  issued_by uuid REFERENCES users(id),
  issue_mode text NOT NULL CHECK (issue_mode IN ('auto','manual')),
  pdf_document_id uuid,
  status text NOT NULL DEFAULT 'active'
    CHECK (status IN ('active','cancelled','endorsed','expired')),
  UNIQUE (tenant_id, insurance_company_id, policy_number)
);
CREATE INDEX idx_policies_tenant_issued ON policies(tenant_id, issued_at DESC);

-- ============ انتقال تخفیف ============
CREATE TABLE discount_transfer_requests (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL REFERENCES tenants(id),
  customer_id uuid NOT NULL REFERENCES customers(id),
  insurance_company_id uuid NOT NULL,
  transferor_national_id varchar(10) NOT NULL,
  transferor_discount_percent numeric(5,2) NOT NULL,
  transferor_claim_history jsonb NOT NULL DEFAULT '[]'::jsonb,
  receiver_national_id varchar(10) NOT NULL,
  relationship text NOT NULL CHECK (relationship IN ('self','spouse','parent','child')),
  relationship_verified boolean NOT NULL DEFAULT false,
  verification_method text CHECK (verification_method IN ('api','ocr_manual','manual')),
  source_vehicle_plate varchar(20) NOT NULL,
  source_vehicle_category text NOT NULL,
  source_vehicle_year int,
  target_vehicle_plate varchar(20) NOT NULL,
  target_vehicle_category text NOT NULL,
  target_vehicle_year int,
  target_vehicle_value bigint,
  target_claim_history jsonb NOT NULL DEFAULT '[]'::jsonb,
  applied_rule_set_id uuid,
  applied_rule_set_version int,
  validation_results jsonb NOT NULL DEFAULT '{}'::jsonb,
  status text NOT NULL DEFAULT 'pending_documents'
    CHECK (status IN ('draft','pending_documents','pending_review','approved','rejected','expired')),
  rejection_reason text,
  reviewed_by uuid REFERENCES users(id),
  reviewed_at timestamptz,
  expires_at timestamptz,
  created_at timestamptz NOT NULL DEFAULT now(),
  updated_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_dtr_tenant_status ON discount_transfer_requests(tenant_id, status, created_at DESC);
CREATE UNIQUE INDEX uq_dtr_active_transferor ON discount_transfer_requests
  (tenant_id, transferor_national_id)
  WHERE status IN ('pending_documents','pending_review','approved');

-- ============ قواعد و تعرفه ============
CREATE TABLE rule_sets (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid REFERENCES tenants(id),        -- NULL = سراسری
  insurance_company_id uuid NOT NULL,
  insurance_type text NOT NULL CHECK (insurance_type IN ('third_party','body')),
  version int NOT NULL,
  rules jsonb NOT NULL,                          -- ساختار بخش ۲.۵.۳
  is_active boolean NOT NULL DEFAULT true,
  effective_from date NOT NULL,
  effective_to date,
  created_by uuid REFERENCES users(id),
  created_at timestamptz NOT NULL DEFAULT now(),
  UNIQUE (tenant_id, insurance_company_id, insurance_type, version)
);
CREATE INDEX idx_rule_sets_lookup
  ON rule_sets(insurance_company_id, insurance_type, is_active, effective_from);

-- ============ ممیزی و رویداد ============
CREATE TABLE audit_logs (
  id bigserial PRIMARY KEY,
  tenant_id uuid,
  actor_id uuid,
  actor_role varchar(50),
  action varchar(100) NOT NULL,          -- order.approve, rule_set.publish, ...
  entity_type varchar(50) NOT NULL,
  entity_id varchar(64),
  before jsonb,
  after jsonb,
  ip inet,
  user_agent text,
  trace_id varchar(64),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_audit_tenant_created ON audit_logs(tenant_id, created_at DESC);
CREATE INDEX idx_audit_entity ON audit_logs(entity_type, entity_id);

CREATE TABLE outbox_events (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  tenant_id uuid,
  event_type varchar(80) NOT NULL,
  aggregate_type varchar(50) NOT NULL,
  aggregate_id uuid NOT NULL,
  payload jsonb NOT NULL,
  status text NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','dispatched','failed')),
  attempts int NOT NULL DEFAULT 0,
  available_at timestamptz NOT NULL DEFAULT now(),
  created_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX idx_outbox_pending ON outbox_events(status, available_at) WHERE status = 'pending';
```

## ۷.۵ ایندکس و کارایی

- هر ایندکس روی جدول tenant-scoped با `tenant_id` شروع می‌شود.
- برای صف کارشناس، ایندکس جزئی روی وضعیت‌های فعال (نمونه در `orders`).
- جست‌وجوی پلاک: نرمال‌سازی قبل از ذخیره (`12ب345-67` → فرمت یکسان) و ایندکس روی مقدار نرمال‌شده.
- گزارش‌های سنگین روی replica خواندنی یا جدول‌های خلاصه (materialized view) اجرا می‌شوند.
- `verification_results.payload` و `integration_logs.response_body` حجم زیاد دارند: پارتیشن ماهانه در صورت رشد.

## ۷.۶ قواعد داده حساس

| داده | ذخیره‌سازی | دسترسی | لاگ |
| --- | --- | --- | --- |
| کد ملی | متن (اختیاری: pgcrypto) | نقش‌های مجاز، نمایش ماسک‌شده | ماسک در همه لاگ‌ها |
| شماره موبایل | متن | مالک + کارشناس tenant | ماسک جزئی (`0912***4567`) |
| تصویر مدارک | Object Storage (رمزنگاری در حالت سکون) | presigned URL کوتاه‌عمر | ثبت هر دسترسی |
| اطلاعات پرداخت | فقط reference؛ PAN هرگز ذخیره نمی‌شود | مالی/پشتیبان | ثبت در Audit |
| OTP | hash کوتاه‌عمر | سیستم | بدون لاگ مقدار |

## ۷.۷ مهاجرت و نسخه‌بندی داده

- ابزار: **EF Core Migrations** (`dotnet ef migrations add <Name>`)؛ نام‌گذاری `YYYYMMDD_Description`؛ مهاجرت‌ها در `src/InsuHub.Infrastructure/Persistence/Migrations`.
- الگوی expand/contract برای تغییرات ناسازگار: افزودن ستون → backfill → تغییر کد → حذف ستون در نسخه بعد.
- backfill سنگین در batch و خارج از ساعات اوج، با امکان توقف.
- هر مهاجرت باید در CI روی یک دیتابیس با داده seed اجرا و rollback آن مستند شود (rollback دستی با اسکریپت جبران).
