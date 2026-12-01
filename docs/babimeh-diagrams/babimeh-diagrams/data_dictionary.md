# Babimeh — Data Dictionary

تولیدشده از همان مدل ER. ستون `tenant_id` در جداولی که با ◆T مشخص شده‌اند اجباری و مبنای tenant isolation است.


## Platform & Billing — پلتفرم و صورتحساب


### `subscription_plans` — پلن‌های اشتراک (مرجع سیستمی)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `code` | `varchar(50)` | UNIQUE |
| `name` | `varchar(255)` | NOT NULL |
| `monthly_price` | `bigint` | NOT NULL |
| `annual_price` | `bigint` | NOT NULL |
| `included_modules` | `jsonb` | NOT NULL |
| `max_users` | `int` | NOT NULL |
| `max_cases_per_month` | `int` | NOT NULL |
| `ocr_quota` | `int` | NOT NULL |
| `sms_quota` | `int` | NOT NULL |
| `overage_rates` | `jsonb` | NOT NULL |
| `is_active` | `boolean` | NOT NULL |
| `created_at` | `timestamptz` | NOT NULL |

### `tenants` — کارگزاری‌ها (tenant)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `name` | `varchar(255)` | NOT NULL |
| `code` | `varchar(50)` | UNIQUE |
| `domain` | `varchar(255)` | UNIQUE, nullable |
| `branding` | `jsonb` | NOT NULL |
| `status` | `enum(active,suspended,trial)` | NOT NULL |
| `subscription_plan_id` | `uuid` | FK → subscription_plans.id |
| `auto_renew` | `boolean` | NOT NULL |
| `settings` | `jsonb` | NOT NULL |
| `created_at` | `timestamptz` | NOT NULL |

### `tenant_usage` ◆T — مصرف ماهانه tenant

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `period_start` | `date` | NOT NULL |
| `period_end` | `date` | NOT NULL |
| `cases_count` | `int` | NOT NULL |
| `ocr_count` | `int` | NOT NULL |
| `sms_count` | `int` | NOT NULL |
| `overage_amount` | `bigint` | NOT NULL |
| `calculated_at` | `timestamptz` | NOT NULL |

### `invoices` ◆T — صورتحساب‌های SaaS

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `period_start` | `date` | NOT NULL |
| `period_end` | `date` | NOT NULL |
| `subscription_amount` | `bigint` | NOT NULL |
| `overage_amount` | `bigint` | NOT NULL |
| `addon_amount` | `bigint` | NOT NULL |
| `discount_amount` | `bigint` | NOT NULL |
| `vat_amount` | `bigint` | NOT NULL |
| `total_amount` | `bigint` | NOT NULL |
| `status` | `enum(draft,issued,paid,overdue,void)` | NOT NULL |
| `due_date` | `date` | NOT NULL |
| `tax_system_ref` | `varchar(100)` | nullable |
| `issued_at` | `timestamptz` | nullable |

### `tenant_discounts` ◆T — تخفیف‌های tenant

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `type` | `enum(period,referral,contract,loyalty,setup)` | NOT NULL |
| `percent` | `numeric(5,2)` | NOT NULL |
| `approved_by` | `uuid` | FK → users.id, nullable |
| `valid_from` | `date` | NOT NULL |
| `valid_to` | `date` | nullable |

### `tenant_insurer_connections` ◆T — اتصال tenant به API شرکت‌های بیمه

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `insurance_company_id` | `uuid` | FK → insurance_companies.id |
| `credentials_ref` | `varchar(255)` | NOT NULL |
| `status` | `enum(active,disabled,error)` | NOT NULL |
| `connected_at` | `timestamptz` | NOT NULL |

### `feature_flags` — فلگ‌های انتشار تدریجی

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `key` | `varchar(100)` | UNIQUE |
| `description` | `text` | nullable |
| `rollout_percent` | `int` | NOT NULL |
| `is_enabled` | `boolean` | NOT NULL |

## Identity & Access — هویت و دسترسی


### `roles` — نقش‌ها (مرجع)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `code` | `varchar(50)` | UNIQUE |
| `name` | `varchar(100)` | NOT NULL |

### `permissions` — مجوزها (مرجع)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `code` | `varchar(100)` | UNIQUE |
| `description` | `text` | nullable |

### `role_permissions` — نگاشت نقش به مجوز

| Column | Type | Constraints |
| --- | --- | --- |
| `role_id` | `uuid` | PK, FK → roles.id |
| `permission_id` | `uuid` | PK, FK → permissions.id |

### `users` ◆T — کاربران داخلی (کارشناس، مدیر کارگزاری، مدیر کل)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id, nullable |
| `role_id` | `uuid` | FK → roles.id |
| `full_name` | `varchar(255)` | NOT NULL |
| `mobile` | `varchar(20)` | NOT NULL |
| `email` | `varchar(255)` | nullable |
| `password_hash` | `varchar(255)` | NOT NULL |
| `status` | `enum(active,disabled)` | NOT NULL |
| `last_login_at` | `timestamptz` | nullable |
| `created_at` | `timestamptz` | NOT NULL |

## Customer & Vehicle — مشتری و خودرو


### `customers` ◆T — مشتریان (بیمه‌گذار / مالک)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `national_id` | `varchar(10)` | NOT NULL |
| `birth_date` | `date` | NOT NULL |
| `full_name` | `varchar(255)` | NOT NULL |
| `mobile` | `varchar(20)` | NOT NULL |
| `postal_code` | `varchar(10)` | NOT NULL |
| `identity_verified` | `boolean` | NOT NULL |
| `created_at` | `timestamptz` | NOT NULL |

### `vehicles` ◆T — خودروها

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `plate` | `varchar(20)` | NOT NULL |
| `category` | `enum(passenger,motorcycle,autocar,cargo)` | NOT NULL |
| `make_model` | `varchar(100)` | nullable |
| `manufacture_year` | `int` | NOT NULL |
| `value` | `bigint` | nullable |
| `created_at` | `timestamptz` | NOT NULL |

## Inquiry & Verification — استعلام


### `inquiries` ◆T — جلسه استعلام

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `customer_id` | `uuid` | FK → customers.id |
| `vehicle_id` | `uuid` | FK → vehicles.id |
| `insurance_type` | `enum(third_party,body)` | NOT NULL |
| `status` | `enum(started,verifying,verified,failed,quoted,expired)` | NOT NULL |
| `created_at` | `timestamptz` | NOT NULL |

### `verification_results` ◆T — نتیجه هر استعلام VER-01..04 (audit)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `inquiry_id` | `uuid` | FK → inquiries.id |
| `service_code` | `enum(VER-01,VER-02,VER-03,VER-04)` | NOT NULL |
| `status` | `enum(success,failed,timeout,fallback_queued)` | NOT NULL |
| `request_id` | `varchar(100)` | NOT NULL |
| `response` | `jsonb` | nullable |
| `duration_ms` | `int` | nullable |
| `created_at` | `timestamptz` | NOT NULL |

### `insurance_history` ◆T — سابقه بیمه و خسارت (خروجی سنهاب)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `inquiry_id` | `uuid` | FK → inquiries.id |
| `previous_insurer_id` | `uuid` | FK → insurance_companies.id, nullable |
| `policy_start` | `date` | nullable |
| `policy_end` | `date` | nullable |
| `no_claim_discount_percent` | `numeric(5,2)` | NOT NULL |
| `claims_count` | `int` | NOT NULL |
| `claims_total_amount` | `bigint` | NOT NULL |
| `fetched_at` | `timestamptz` | NOT NULL |

## Insurers & Rules — بیمه‌گر و قوانین


### `insurance_companies` — شرکت‌های بیمه (مرجع سیستمی)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `code` | `varchar(50)` | UNIQUE |
| `name` | `varchar(255)` | NOT NULL |
| `api_base_url` | `varchar(255)` | nullable |
| `is_active` | `boolean` | NOT NULL |

### `insurance_company_rulesets` ◆T — قوانین انتقال تخفیف و سال تولید per شرکت

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `insurance_company_id` | `uuid` | FK → insurance_companies.id |
| `insurance_type` | `enum(third_party,body)` | NOT NULL |
| `discount_start_percent` | `numeric(5,2)` | NOT NULL |
| `discount_max_percent` | `numeric(5,2)` | NOT NULL |
| `min_vehicle_year` | `int` | nullable |
| `max_vehicle_value` | `bigint` | nullable |
| `max_vehicle_age_years` | `int` | nullable |
| `require_no_claim_on_target` | `boolean` | NOT NULL |
| `required_documents` | `jsonb` | NOT NULL |
| `allowed_vehicle_categories` | `jsonb` | NOT NULL |
| `is_active` | `boolean` | NOT NULL |
| `effective_from` | `date` | NOT NULL |
| `effective_to` | `date` | nullable |
| `created_at` | `timestamptz` | NOT NULL |
| `updated_at` | `timestamptz` | NOT NULL |

## Order & Issuance — سفارش و صدور


### `quotes` ◆T — قیمت‌های پیشنهادی هر شرکت

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `inquiry_id` | `uuid` | FK → inquiries.id |
| `insurance_company_id` | `uuid` | FK → insurance_companies.id |
| `ruleset_id` | `uuid` | FK → insurance_company_rulesets.id, nullable |
| `base_premium` | `bigint` | NOT NULL |
| `discount_percent` | `numeric(5,2)` | NOT NULL |
| `final_premium` | `bigint` | NOT NULL |
| `valid_until` | `timestamptz` | NOT NULL |
| `is_selected` | `boolean` | NOT NULL |

### `orders` ◆T — سفارش خرید

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `customer_id` | `uuid` | FK → customers.id |
| `quote_id` | `uuid` | FK → quotes.id |
| `status` | `enum(draft,pending_payment,paid,pending_review,approved,issued,rejected,cancelled)` | NOT NULL |
| `auto_issued` | `boolean` | NOT NULL |
| `assigned_expert_id` | `uuid` | FK → users.id, nullable |
| `created_at` | `timestamptz` | NOT NULL |
| `updated_at` | `timestamptz` | NOT NULL |

### `payments` ◆T — پرداخت‌ها

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `order_id` | `uuid` | FK → orders.id |
| `amount` | `bigint` | NOT NULL |
| `gateway` | `varchar(50)` | NOT NULL |
| `gateway_ref` | `varchar(100)` | nullable |
| `status` | `enum(pending,success,failed,refunded)` | NOT NULL |
| `paid_at` | `timestamptz` | nullable |

### `policies` ◆T — بیمه‌نامه‌های صادرشده

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `order_id` | `uuid` | FK → orders.id, UNIQUE |
| `insurance_company_id` | `uuid` | FK → insurance_companies.id |
| `policy_number` | `varchar(50)` | NOT NULL |
| `start_date` | `date` | NOT NULL |
| `end_date` | `date` | NOT NULL |
| `premium` | `bigint` | NOT NULL |
| `pdf_url` | `varchar(500)` | nullable |
| `issued_by` | `uuid` | FK → users.id, nullable |
| `issued_at` | `timestamptz` | NOT NULL |
| `status` | `enum(active,expired,cancelled)` | NOT NULL |

### `review_tasks` ◆T — صف کار کارشناس صدور

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `order_id` | `uuid` | FK → orders.id |
| `transfer_request_id` | `uuid` | FK → discount_transfer_requests.id, nullable |
| `reason` | `enum(postal_fallback,identity_mismatch,discount_transfer,deceased_owner,special_vehicle,manual)` | NOT NULL |
| `status` | `enum(open,in_review,done)` | NOT NULL |
| `assigned_to` | `uuid` | FK → users.id, nullable |
| `decision` | `enum(approved,rejected,more_docs)` | nullable |
| `decision_note` | `text` | nullable |
| `created_at` | `timestamptz` | NOT NULL |
| `decided_at` | `timestamptz` | nullable |

## Discount Transfer — انتقال تخفیف


### `discount_transfer_requests` ◆T — درخواست انتقال تخفیف

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `customer_id` | `uuid` | FK → customers.id |
| `order_id` | `uuid` | FK → orders.id, nullable |
| `insurance_company_id` | `uuid` | FK → insurance_companies.id |
| `applied_ruleset_id` | `uuid` | FK → insurance_company_rulesets.id |
| `transferor_national_id` | `varchar(10)` | NOT NULL |
| `transferor_discount_percent` | `numeric(5,2)` | NOT NULL |
| `transferor_claim_history` | `jsonb` | nullable |
| `receiver_national_id` | `varchar(10)` | NOT NULL |
| `relationship` | `enum(spouse,parent,child,self)` | NOT NULL |
| `relationship_verified` | `boolean` | NOT NULL |
| `verification_method` | `enum(api,ocr_manual,manual)` | NOT NULL |
| `source_vehicle_id` | `uuid` | FK → vehicles.id |
| `target_vehicle_id` | `uuid` | FK → vehicles.id |
| `validation_results` | `jsonb` | NOT NULL |
| `status` | `enum(pending_documents,pending_review,approved,rejected,expired)` | NOT NULL |
| `rejection_reason` | `text` | nullable |
| `reviewed_by` | `uuid` | FK → users.id, nullable |
| `reviewed_at` | `timestamptz` | nullable |
| `created_at` | `timestamptz` | NOT NULL |
| `updated_at` | `timestamptz` | NOT NULL |

### `discount_certificates` ◆T — گواهی حفظ تخفیف

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `transfer_request_id` | `uuid` | FK → discount_transfer_requests.id, nullable |
| `holder_national_id` | `varchar(10)` | NOT NULL |
| `discount_percent` | `numeric(5,2)` | NOT NULL |
| `issuing_insurer_id` | `uuid` | FK → insurance_companies.id |
| `pdf_url` | `varchar(500)` | NOT NULL |
| `issued_at` | `timestamptz` | NOT NULL |

## Support — پشتیبان


### `documents` ◆T — مدارک بارگذاری‌شده

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `customer_id` | `uuid` | FK → customers.id |
| `order_id` | `uuid` | FK → orders.id, nullable |
| `transfer_request_id` | `uuid` | FK → discount_transfer_requests.id, nullable |
| `doc_type` | `enum(national_card,birth_certificate,death_certificate,endorsement,plate_history,other)` | NOT NULL |
| `storage_url` | `varchar(500)` | NOT NULL |
| `ocr_result` | `jsonb` | nullable |
| `created_at` | `timestamptz` | NOT NULL |

### `notifications` ◆T — اعلان‌ها (SMS/Email/In-app)

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id |
| `customer_id` | `uuid` | FK → customers.id, nullable |
| `user_id` | `uuid` | FK → users.id, nullable |
| `channel` | `enum(sms,email,in_app)` | NOT NULL |
| `template_code` | `varchar(100)` | NOT NULL |
| `payload` | `jsonb` | nullable |
| `status` | `enum(queued,sent,failed)` | NOT NULL |
| `sent_at` | `timestamptz` | nullable |

### `audit_logs` ◆T — لاگ ممیزی

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `tenant_id` | `uuid` | FK → tenants.id, nullable |
| `actor_user_id` | `uuid` | FK → users.id, nullable |
| `actor_customer_id` | `uuid` | FK → customers.id, nullable |
| `action` | `varchar(100)` | NOT NULL |
| `entity_type` | `varchar(100)` | NOT NULL |
| `entity_id` | `uuid` | nullable |
| `ip_address` | `varchar(45)` | nullable |
| `payload` | `jsonb` | nullable |
| `created_at` | `timestamptz` | NOT NULL |
