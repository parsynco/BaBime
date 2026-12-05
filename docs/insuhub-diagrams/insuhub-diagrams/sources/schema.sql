-- InsuHub — PostgreSQL schema (proposed, generated from the ER model)
-- All tenant-scoped tables carry tenant_id; enforce Row-Level Security per FR-MT-002.
CREATE EXTENSION IF NOT EXISTS "pgcrypto";


CREATE TABLE subscription_plans (  -- پلن‌های اشتراک (مرجع سیستمی)
  id uuid DEFAULT gen_random_uuid(),
  code varchar(50) NOT NULL UNIQUE,
  name varchar(255) NOT NULL,
  monthly_price bigint NOT NULL,
  annual_price bigint NOT NULL,
  included_modules jsonb NOT NULL,
  max_users int NOT NULL,
  max_cases_per_month int NOT NULL,
  ocr_quota int NOT NULL,
  sms_quota int NOT NULL,
  overage_rates jsonb NOT NULL,
  is_active boolean NOT NULL,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE tenants (  -- کارگزاری‌ها (tenant)
  id uuid DEFAULT gen_random_uuid(),
  name varchar(255) NOT NULL,
  code varchar(50) NOT NULL UNIQUE,
  domain varchar(255) UNIQUE,
  branding jsonb NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('active', 'suspended', 'trial')),
  subscription_plan_id uuid NOT NULL,
  auto_renew boolean NOT NULL,
  settings jsonb NOT NULL,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE tenant_usage (  -- مصرف ماهانه tenant
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  period_start date NOT NULL,
  period_end date NOT NULL,
  cases_count int NOT NULL,
  ocr_count int NOT NULL,
  sms_count int NOT NULL,
  overage_amount bigint NOT NULL,
  calculated_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE invoices (  -- صورتحساب‌های SaaS
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  period_start date NOT NULL,
  period_end date NOT NULL,
  subscription_amount bigint NOT NULL,
  overage_amount bigint NOT NULL,
  addon_amount bigint NOT NULL,
  discount_amount bigint NOT NULL,
  vat_amount bigint NOT NULL,
  total_amount bigint NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('draft', 'issued', 'paid', 'overdue', 'void')),
  due_date date NOT NULL,
  tax_system_ref varchar(100),
  issued_at timestamptz,
  PRIMARY KEY (id)
);

CREATE TABLE tenant_discounts (  -- تخفیف‌های tenant
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  type varchar(40) NOT NULL CHECK (type IN ('period', 'referral', 'contract', 'loyalty', 'setup')),
  percent numeric(5,2) NOT NULL,
  approved_by uuid,
  valid_from date NOT NULL,
  valid_to date,
  PRIMARY KEY (id)
);

CREATE TABLE tenant_insurer_connections (  -- اتصال tenant به API شرکت‌های بیمه
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  insurance_company_id uuid NOT NULL,
  credentials_ref varchar(255) NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('active', 'disabled', 'error')),
  connected_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE feature_flags (  -- فلگ‌های انتشار تدریجی
  id uuid DEFAULT gen_random_uuid(),
  key varchar(100) NOT NULL UNIQUE,
  description text,
  rollout_percent int NOT NULL,
  is_enabled boolean NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE roles (  -- نقش‌ها (مرجع)
  id uuid DEFAULT gen_random_uuid(),
  code varchar(50) NOT NULL UNIQUE,
  name varchar(100) NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE permissions (  -- مجوزها (مرجع)
  id uuid DEFAULT gen_random_uuid(),
  code varchar(100) NOT NULL UNIQUE,
  description text,
  PRIMARY KEY (id)
);

CREATE TABLE role_permissions (  -- نگاشت نقش به مجوز
  role_id uuid,
  permission_id uuid,
  PRIMARY KEY (role_id, permission_id)
);

CREATE TABLE users (  -- کاربران داخلی (کارشناس، مدیر کارگزاری، مدیر کل)
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid,
  role_id uuid NOT NULL,
  full_name varchar(255) NOT NULL,
  mobile varchar(20) NOT NULL,
  email varchar(255),
  password_hash varchar(255) NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('active', 'disabled')),
  last_login_at timestamptz,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE customers (  -- مشتریان (بیمه‌گذار / مالک)
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  national_id varchar(10) NOT NULL,
  birth_date date NOT NULL,
  full_name varchar(255) NOT NULL,
  mobile varchar(20) NOT NULL,
  postal_code varchar(10) NOT NULL,
  identity_verified boolean NOT NULL,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE vehicles (  -- خودروها
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  plate varchar(20) NOT NULL,
  category varchar(40) NOT NULL CHECK (category IN ('passenger', 'motorcycle', 'autocar', 'cargo')),
  make_model varchar(100),
  manufacture_year int NOT NULL,
  value bigint,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE inquiries (  -- جلسه استعلام
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  customer_id uuid NOT NULL,
  vehicle_id uuid NOT NULL,
  insurance_type varchar(40) NOT NULL CHECK (insurance_type IN ('third_party', 'body')),
  status varchar(40) NOT NULL CHECK (status IN ('started', 'verifying', 'verified', 'failed', 'quoted', 'expired')),
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE verification_results (  -- نتیجه هر استعلام VER-01..04 (audit)
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  inquiry_id uuid NOT NULL,
  service_code varchar(40) NOT NULL CHECK (service_code IN ('VER-01', 'VER-02', 'VER-03', 'VER-04')),
  status varchar(40) NOT NULL CHECK (status IN ('success', 'failed', 'timeout', 'fallback_queued')),
  request_id varchar(100) NOT NULL,
  response jsonb,
  duration_ms int,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE insurance_history (  -- سابقه بیمه و خسارت (خروجی سنهاب)
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  inquiry_id uuid NOT NULL,
  previous_insurer_id uuid,
  policy_start date,
  policy_end date,
  no_claim_discount_percent numeric(5,2) NOT NULL,
  claims_count int NOT NULL,
  claims_total_amount bigint NOT NULL,
  fetched_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE insurance_companies (  -- شرکت‌های بیمه (مرجع سیستمی)
  id uuid DEFAULT gen_random_uuid(),
  code varchar(50) NOT NULL UNIQUE,
  name varchar(255) NOT NULL,
  api_base_url varchar(255),
  is_active boolean NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE insurance_company_rulesets (  -- قوانین انتقال تخفیف و سال تولید per شرکت
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  insurance_company_id uuid NOT NULL,
  insurance_type varchar(40) NOT NULL CHECK (insurance_type IN ('third_party', 'body')),
  discount_start_percent numeric(5,2) NOT NULL,
  discount_max_percent numeric(5,2) NOT NULL,
  min_vehicle_year int,
  max_vehicle_value bigint,
  max_vehicle_age_years int,
  require_no_claim_on_target boolean NOT NULL,
  required_documents jsonb NOT NULL,
  allowed_vehicle_categories jsonb NOT NULL,
  is_active boolean NOT NULL,
  effective_from date NOT NULL,
  effective_to date,
  created_at timestamptz NOT NULL,
  updated_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE quotes (  -- قیمت‌های پیشنهادی هر شرکت
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  inquiry_id uuid NOT NULL,
  insurance_company_id uuid NOT NULL,
  ruleset_id uuid,
  base_premium bigint NOT NULL,
  discount_percent numeric(5,2) NOT NULL,
  final_premium bigint NOT NULL,
  valid_until timestamptz NOT NULL,
  is_selected boolean NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE orders (  -- سفارش خرید
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  customer_id uuid NOT NULL,
  quote_id uuid NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('draft', 'pending_payment', 'paid', 'pending_review', 'approved', 'issued', 'rejected', 'cancelled')),
  auto_issued boolean NOT NULL,
  assigned_expert_id uuid,
  created_at timestamptz NOT NULL,
  updated_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE payments (  -- پرداخت‌ها
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  order_id uuid NOT NULL,
  amount bigint NOT NULL,
  gateway varchar(50) NOT NULL,
  gateway_ref varchar(100),
  status varchar(40) NOT NULL CHECK (status IN ('pending', 'success', 'failed', 'refunded')),
  paid_at timestamptz,
  PRIMARY KEY (id)
);

CREATE TABLE policies (  -- بیمه‌نامه‌های صادرشده
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  order_id uuid NOT NULL,
  insurance_company_id uuid NOT NULL,
  policy_number varchar(50) NOT NULL,
  start_date date NOT NULL,
  end_date date NOT NULL,
  premium bigint NOT NULL,
  pdf_url varchar(500),
  issued_by uuid,
  issued_at timestamptz NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('active', 'expired', 'cancelled')),
  PRIMARY KEY (id)
);

CREATE TABLE review_tasks (  -- صف کار کارشناس صدور
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  order_id uuid NOT NULL,
  transfer_request_id uuid,
  reason varchar(40) NOT NULL CHECK (reason IN ('postal_fallback', 'identity_mismatch', 'discount_transfer', 'deceased_owner', 'special_vehicle', 'manual')),
  status varchar(40) NOT NULL CHECK (status IN ('open', 'in_review', 'done')),
  assigned_to uuid,
  decision varchar(40) CHECK (decision IN ('approved', 'rejected', 'more_docs')),
  decision_note text,
  created_at timestamptz NOT NULL,
  decided_at timestamptz,
  PRIMARY KEY (id)
);

CREATE TABLE discount_transfer_requests (  -- درخواست انتقال تخفیف
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  customer_id uuid NOT NULL,
  order_id uuid,
  insurance_company_id uuid NOT NULL,
  applied_ruleset_id uuid NOT NULL,
  transferor_national_id varchar(10) NOT NULL,
  transferor_discount_percent numeric(5,2) NOT NULL,
  transferor_claim_history jsonb,
  receiver_national_id varchar(10) NOT NULL,
  relationship varchar(40) NOT NULL CHECK (relationship IN ('spouse', 'parent', 'child', 'self')),
  relationship_verified boolean NOT NULL,
  verification_method varchar(40) NOT NULL CHECK (verification_method IN ('api', 'ocr_manual', 'manual')),
  source_vehicle_id uuid NOT NULL,
  target_vehicle_id uuid NOT NULL,
  validation_results jsonb NOT NULL,
  status varchar(40) NOT NULL CHECK (status IN ('pending_documents', 'pending_review', 'approved', 'rejected', 'expired')),
  rejection_reason text,
  reviewed_by uuid,
  reviewed_at timestamptz,
  created_at timestamptz NOT NULL,
  updated_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE discount_certificates (  -- گواهی حفظ تخفیف
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  transfer_request_id uuid,
  holder_national_id varchar(10) NOT NULL,
  discount_percent numeric(5,2) NOT NULL,
  issuing_insurer_id uuid NOT NULL,
  pdf_url varchar(500) NOT NULL,
  issued_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE documents (  -- مدارک بارگذاری‌شده
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  customer_id uuid NOT NULL,
  order_id uuid,
  transfer_request_id uuid,
  doc_type varchar(40) NOT NULL CHECK (doc_type IN ('national_card', 'birth_certificate', 'death_certificate', 'endorsement', 'plate_history', 'other')),
  storage_url varchar(500) NOT NULL,
  ocr_result jsonb,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

CREATE TABLE notifications (  -- اعلان‌ها (SMS/Email/In-app)
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid NOT NULL,
  customer_id uuid,
  user_id uuid,
  channel varchar(40) NOT NULL CHECK (channel IN ('sms', 'email', 'in_app')),
  template_code varchar(100) NOT NULL,
  payload jsonb,
  status varchar(40) NOT NULL CHECK (status IN ('queued', 'sent', 'failed')),
  sent_at timestamptz,
  PRIMARY KEY (id)
);

CREATE TABLE audit_logs (  -- لاگ ممیزی
  id uuid DEFAULT gen_random_uuid(),
  tenant_id uuid,
  actor_user_id uuid,
  actor_customer_id uuid,
  action varchar(100) NOT NULL,
  entity_type varchar(100) NOT NULL,
  entity_id uuid,
  ip_address varchar(45),
  payload jsonb,
  created_at timestamptz NOT NULL,
  PRIMARY KEY (id)
);

-- Foreign keys
ALTER TABLE tenants ADD CONSTRAINT fk_tenants_subscription_plan_id FOREIGN KEY (subscription_plan_id) REFERENCES subscription_plans(id);
ALTER TABLE tenant_usage ADD CONSTRAINT fk_tenant_usage_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE invoices ADD CONSTRAINT fk_invoices_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE tenant_discounts ADD CONSTRAINT fk_tenant_discounts_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE tenant_discounts ADD CONSTRAINT fk_tenant_discounts_approved_by FOREIGN KEY (approved_by) REFERENCES users(id);
ALTER TABLE tenant_insurer_connections ADD CONSTRAINT fk_tenant_insurer_connections_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE tenant_insurer_connections ADD CONSTRAINT fk_tenant_insurer_connections_insurance_company_id FOREIGN KEY (insurance_company_id) REFERENCES insurance_companies(id);
ALTER TABLE role_permissions ADD CONSTRAINT fk_role_permissions_role_id FOREIGN KEY (role_id) REFERENCES roles(id);
ALTER TABLE role_permissions ADD CONSTRAINT fk_role_permissions_permission_id FOREIGN KEY (permission_id) REFERENCES permissions(id);
ALTER TABLE users ADD CONSTRAINT fk_users_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE users ADD CONSTRAINT fk_users_role_id FOREIGN KEY (role_id) REFERENCES roles(id);
ALTER TABLE customers ADD CONSTRAINT fk_customers_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE vehicles ADD CONSTRAINT fk_vehicles_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE inquiries ADD CONSTRAINT fk_inquiries_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE inquiries ADD CONSTRAINT fk_inquiries_customer_id FOREIGN KEY (customer_id) REFERENCES customers(id);
ALTER TABLE inquiries ADD CONSTRAINT fk_inquiries_vehicle_id FOREIGN KEY (vehicle_id) REFERENCES vehicles(id);
ALTER TABLE verification_results ADD CONSTRAINT fk_verification_results_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE verification_results ADD CONSTRAINT fk_verification_results_inquiry_id FOREIGN KEY (inquiry_id) REFERENCES inquiries(id);
ALTER TABLE insurance_history ADD CONSTRAINT fk_insurance_history_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE insurance_history ADD CONSTRAINT fk_insurance_history_inquiry_id FOREIGN KEY (inquiry_id) REFERENCES inquiries(id);
ALTER TABLE insurance_history ADD CONSTRAINT fk_insurance_history_previous_insurer_id FOREIGN KEY (previous_insurer_id) REFERENCES insurance_companies(id);
ALTER TABLE insurance_company_rulesets ADD CONSTRAINT fk_insurance_company_rulesets_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE insurance_company_rulesets ADD CONSTRAINT fk_insurance_company_rulesets_insurance_company_id FOREIGN KEY (insurance_company_id) REFERENCES insurance_companies(id);
ALTER TABLE quotes ADD CONSTRAINT fk_quotes_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE quotes ADD CONSTRAINT fk_quotes_inquiry_id FOREIGN KEY (inquiry_id) REFERENCES inquiries(id);
ALTER TABLE quotes ADD CONSTRAINT fk_quotes_insurance_company_id FOREIGN KEY (insurance_company_id) REFERENCES insurance_companies(id);
ALTER TABLE quotes ADD CONSTRAINT fk_quotes_ruleset_id FOREIGN KEY (ruleset_id) REFERENCES insurance_company_rulesets(id);
ALTER TABLE orders ADD CONSTRAINT fk_orders_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE orders ADD CONSTRAINT fk_orders_customer_id FOREIGN KEY (customer_id) REFERENCES customers(id);
ALTER TABLE orders ADD CONSTRAINT fk_orders_quote_id FOREIGN KEY (quote_id) REFERENCES quotes(id);
ALTER TABLE orders ADD CONSTRAINT fk_orders_assigned_expert_id FOREIGN KEY (assigned_expert_id) REFERENCES users(id);
ALTER TABLE payments ADD CONSTRAINT fk_payments_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE payments ADD CONSTRAINT fk_payments_order_id FOREIGN KEY (order_id) REFERENCES orders(id);
ALTER TABLE policies ADD CONSTRAINT fk_policies_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE policies ADD CONSTRAINT fk_policies_order_id FOREIGN KEY (order_id) REFERENCES orders(id);
ALTER TABLE policies ADD CONSTRAINT fk_policies_insurance_company_id FOREIGN KEY (insurance_company_id) REFERENCES insurance_companies(id);
ALTER TABLE policies ADD CONSTRAINT fk_policies_issued_by FOREIGN KEY (issued_by) REFERENCES users(id);
ALTER TABLE review_tasks ADD CONSTRAINT fk_review_tasks_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE review_tasks ADD CONSTRAINT fk_review_tasks_order_id FOREIGN KEY (order_id) REFERENCES orders(id);
ALTER TABLE review_tasks ADD CONSTRAINT fk_review_tasks_transfer_request_id FOREIGN KEY (transfer_request_id) REFERENCES discount_transfer_requests(id);
ALTER TABLE review_tasks ADD CONSTRAINT fk_review_tasks_assigned_to FOREIGN KEY (assigned_to) REFERENCES users(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_customer_id FOREIGN KEY (customer_id) REFERENCES customers(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_order_id FOREIGN KEY (order_id) REFERENCES orders(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_insurance_company_id FOREIGN KEY (insurance_company_id) REFERENCES insurance_companies(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_applied_ruleset_id FOREIGN KEY (applied_ruleset_id) REFERENCES insurance_company_rulesets(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_source_vehicle_id FOREIGN KEY (source_vehicle_id) REFERENCES vehicles(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_target_vehicle_id FOREIGN KEY (target_vehicle_id) REFERENCES vehicles(id);
ALTER TABLE discount_transfer_requests ADD CONSTRAINT fk_discount_transfer_requests_reviewed_by FOREIGN KEY (reviewed_by) REFERENCES users(id);
ALTER TABLE discount_certificates ADD CONSTRAINT fk_discount_certificates_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE discount_certificates ADD CONSTRAINT fk_discount_certificates_transfer_request_id FOREIGN KEY (transfer_request_id) REFERENCES discount_transfer_requests(id);
ALTER TABLE discount_certificates ADD CONSTRAINT fk_discount_certificates_issuing_insurer_id FOREIGN KEY (issuing_insurer_id) REFERENCES insurance_companies(id);
ALTER TABLE documents ADD CONSTRAINT fk_documents_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE documents ADD CONSTRAINT fk_documents_customer_id FOREIGN KEY (customer_id) REFERENCES customers(id);
ALTER TABLE documents ADD CONSTRAINT fk_documents_order_id FOREIGN KEY (order_id) REFERENCES orders(id);
ALTER TABLE documents ADD CONSTRAINT fk_documents_transfer_request_id FOREIGN KEY (transfer_request_id) REFERENCES discount_transfer_requests(id);
ALTER TABLE notifications ADD CONSTRAINT fk_notifications_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE notifications ADD CONSTRAINT fk_notifications_customer_id FOREIGN KEY (customer_id) REFERENCES customers(id);
ALTER TABLE notifications ADD CONSTRAINT fk_notifications_user_id FOREIGN KEY (user_id) REFERENCES users(id);
ALTER TABLE audit_logs ADD CONSTRAINT fk_audit_logs_tenant_id FOREIGN KEY (tenant_id) REFERENCES tenants(id);
ALTER TABLE audit_logs ADD CONSTRAINT fk_audit_logs_actor_user_id FOREIGN KEY (actor_user_id) REFERENCES users(id);
ALTER TABLE audit_logs ADD CONSTRAINT fk_audit_logs_actor_customer_id FOREIGN KEY (actor_customer_id) REFERENCES customers(id);

-- Composite / extra unique constraints and indexes
ALTER TABLE customers ADD CONSTRAINT uq_customers_tenant_nid UNIQUE (tenant_id, national_id);
ALTER TABLE vehicles ADD CONSTRAINT uq_vehicles_tenant_plate UNIQUE (tenant_id, plate);
ALTER TABLE policies ADD CONSTRAINT uq_policies_number UNIQUE (insurance_company_id, policy_number);
ALTER TABLE users ADD CONSTRAINT uq_users_mobile UNIQUE (tenant_id, mobile);
ALTER TABLE policies ADD CONSTRAINT uq_policies_order UNIQUE (order_id);
CREATE UNIQUE INDEX uq_one_selected_quote ON quotes(inquiry_id) WHERE is_selected;
CREATE INDEX ix_tenant_usage_tenant ON tenant_usage(tenant_id);
CREATE INDEX ix_invoices_tenant ON invoices(tenant_id);
CREATE INDEX ix_tenant_discounts_tenant ON tenant_discounts(tenant_id);
CREATE INDEX ix_tenant_insurer_connections_tenant ON tenant_insurer_connections(tenant_id);
CREATE INDEX ix_users_tenant ON users(tenant_id);
CREATE INDEX ix_customers_tenant ON customers(tenant_id);
CREATE INDEX ix_vehicles_tenant ON vehicles(tenant_id);
CREATE INDEX ix_inquiries_tenant ON inquiries(tenant_id);
CREATE INDEX ix_verification_results_tenant ON verification_results(tenant_id);
CREATE INDEX ix_insurance_history_tenant ON insurance_history(tenant_id);
CREATE INDEX ix_insurance_company_rulesets_tenant ON insurance_company_rulesets(tenant_id);
CREATE INDEX ix_quotes_tenant ON quotes(tenant_id);
CREATE INDEX ix_orders_tenant ON orders(tenant_id);
CREATE INDEX ix_payments_tenant ON payments(tenant_id);
CREATE INDEX ix_policies_tenant ON policies(tenant_id);
CREATE INDEX ix_review_tasks_tenant ON review_tasks(tenant_id);
CREATE INDEX ix_discount_transfer_requests_tenant ON discount_transfer_requests(tenant_id);
CREATE INDEX ix_discount_certificates_tenant ON discount_certificates(tenant_id);
CREATE INDEX ix_documents_tenant ON documents(tenant_id);
CREATE INDEX ix_notifications_tenant ON notifications(tenant_id);
CREATE INDEX ix_audit_logs_tenant ON audit_logs(tenant_id);
