# Single source of truth for the Babimeh data model.
# col = (name, type, flags)  flags: PK, UQ, NULL, FK=<table>
G = {  # group -> (fa title, header color)
 'platform': ('Platform & Billing — پلتفرم و صورتحساب', '#2F5496'),
 'identity': ('Identity & Access — هویت و دسترسی', '#7030A0'),
 'party':    ('Customer & Vehicle — مشتری و خودرو', '#548235'),
 'inquiry':  ('Inquiry & Verification — استعلام', '#C55A11'),
 'insurer':  ('Insurers & Rules — بیمه‌گر و قوانین', '#00808A'),
 'order':    ('Order & Issuance — سفارش و صدور', '#B8336A'),
 'transfer': ('Discount Transfer — انتقال تخفیف', '#C00000'),
 'support':  ('Support — پشتیبان', '#595959'),
}
TID = ('tenant_id','uuid','FK=tenants')
ID = ('id','uuid','PK')
T = {}
def add(name, group, fa, cols, scoped=True):
    T[name] = dict(group=group, fa=fa, cols=([ID] + ([TID] if scoped else []) + cols), scoped=scoped)

add('subscription_plans','platform','پلن‌های اشتراک (مرجع سیستمی)',[
 ('code','varchar(50)','UQ'),('name','varchar(255)',''),('monthly_price','bigint',''),('annual_price','bigint',''),
 ('included_modules','jsonb',''),('max_users','int',''),('max_cases_per_month','int',''),('ocr_quota','int',''),
 ('sms_quota','int',''),('overage_rates','jsonb',''),('is_active','boolean',''),('created_at','timestamptz','')],scoped=False)
add('tenants','platform','کارگزاری‌ها (tenant)',[
 ('name','varchar(255)',''),('code','varchar(50)','UQ'),('domain','varchar(255)','UQ,NULL'),('branding','jsonb',''),
 ('status','enum(active,suspended,trial)',''),('subscription_plan_id','uuid','FK=subscription_plans'),
 ('auto_renew','boolean',''),('settings','jsonb',''),('created_at','timestamptz','')],scoped=False)
add('tenant_usage','platform','مصرف ماهانه tenant',[
 ('period_start','date',''),('period_end','date',''),('cases_count','int',''),('ocr_count','int',''),
 ('sms_count','int',''),('overage_amount','bigint',''),('calculated_at','timestamptz','')])
add('invoices','platform','صورتحساب‌های SaaS',[
 ('period_start','date',''),('period_end','date',''),('subscription_amount','bigint',''),('overage_amount','bigint',''),
 ('addon_amount','bigint',''),('discount_amount','bigint',''),('vat_amount','bigint',''),('total_amount','bigint',''),
 ('status','enum(draft,issued,paid,overdue,void)',''),('due_date','date',''),('tax_system_ref','varchar(100)','NULL'),('issued_at','timestamptz','NULL')])
add('tenant_discounts','platform','تخفیف‌های tenant',[
 ('type','enum(period,referral,contract,loyalty,setup)',''),('percent','numeric(5,2)',''),
 ('approved_by','uuid','FK=users,NULL'),('valid_from','date',''),('valid_to','date','NULL')])
add('tenant_insurer_connections','platform','اتصال tenant به API شرکت‌های بیمه',[
 ('insurance_company_id','uuid','FK=insurance_companies'),('credentials_ref','varchar(255)',''),
 ('status','enum(active,disabled,error)',''),('connected_at','timestamptz','')])
add('feature_flags','platform','فلگ‌های انتشار تدریجی',[
 ('key','varchar(100)','UQ'),('description','text','NULL'),('rollout_percent','int',''),('is_enabled','boolean','')],scoped=False)

add('roles','identity','نقش‌ها (مرجع)',[('code','varchar(50)','UQ'),('name','varchar(100)','')],scoped=False)
add('permissions','identity','مجوزها (مرجع)',[('code','varchar(100)','UQ'),('description','text','NULL')],scoped=False)
T['role_permissions']=dict(group='identity',fa='نگاشت نقش به مجوز',scoped=False,cols=[
 ('role_id','uuid','PK,FK=roles'),('permission_id','uuid','PK,FK=permissions')])
add('users','identity','کاربران داخلی (کارشناس، مدیر کارگزاری، مدیر کل)',[
 ('role_id','uuid','FK=roles'),('full_name','varchar(255)',''),('mobile','varchar(20)',''),('email','varchar(255)','NULL'),
 ('password_hash','varchar(255)',''),('status','enum(active,disabled)',''),('last_login_at','timestamptz','NULL'),('created_at','timestamptz','')])
T['users']['cols'][1]=('tenant_id','uuid','FK=tenants,NULL')   # platform admin has no tenant

add('customers','party','مشتریان (بیمه‌گذار / مالک)',[
 ('national_id','varchar(10)',''),('birth_date','date',''),('full_name','varchar(255)',''),('mobile','varchar(20)',''),
 ('postal_code','varchar(10)',''),('identity_verified','boolean',''),('created_at','timestamptz','')])
add('vehicles','party','خودروها',[
 ('plate','varchar(20)',''),('category','enum(passenger,motorcycle,autocar,cargo)',''),('make_model','varchar(100)','NULL'),
 ('manufacture_year','int',''),('value','bigint','NULL'),('created_at','timestamptz','')])

add('inquiries','inquiry','جلسه استعلام',[
 ('customer_id','uuid','FK=customers'),('vehicle_id','uuid','FK=vehicles'),('insurance_type','enum(third_party,body)',''),
 ('status','enum(started,verifying,verified,failed,quoted,expired)',''),('created_at','timestamptz','')])
add('verification_results','inquiry','نتیجه هر استعلام VER-01..04 (audit)',[
 ('inquiry_id','uuid','FK=inquiries'),('service_code','enum(VER-01,VER-02,VER-03,VER-04)',''),
 ('status','enum(success,failed,timeout,fallback_queued)',''),('request_id','varchar(100)',''),
 ('response','jsonb','NULL'),('duration_ms','int','NULL'),('created_at','timestamptz','')])
add('insurance_history','inquiry','سابقه بیمه و خسارت (خروجی سنهاب)',[
 ('inquiry_id','uuid','FK=inquiries'),('previous_insurer_id','uuid','FK=insurance_companies,NULL'),
 ('policy_start','date','NULL'),('policy_end','date','NULL'),('no_claim_discount_percent','numeric(5,2)',''),
 ('claims_count','int',''),('claims_total_amount','bigint',''),('fetched_at','timestamptz','')])

add('insurance_companies','insurer','شرکت‌های بیمه (مرجع سیستمی)',[
 ('code','varchar(50)','UQ'),('name','varchar(255)',''),('api_base_url','varchar(255)','NULL'),('is_active','boolean','')],scoped=False)
add('insurance_company_rulesets','insurer','قوانین انتقال تخفیف و سال تولید per شرکت',[
 ('insurance_company_id','uuid','FK=insurance_companies'),('insurance_type','enum(third_party,body)',''),
 ('discount_start_percent','numeric(5,2)',''),('discount_max_percent','numeric(5,2)',''),('min_vehicle_year','int','NULL'),
 ('max_vehicle_value','bigint','NULL'),('max_vehicle_age_years','int','NULL'),('require_no_claim_on_target','boolean',''),
 ('required_documents','jsonb',''),('allowed_vehicle_categories','jsonb',''),('is_active','boolean',''),
 ('effective_from','date',''),('effective_to','date','NULL'),('created_at','timestamptz',''),('updated_at','timestamptz','')])

add('quotes','order','قیمت‌های پیشنهادی هر شرکت',[
 ('inquiry_id','uuid','FK=inquiries'),('insurance_company_id','uuid','FK=insurance_companies'),
 ('ruleset_id','uuid','FK=insurance_company_rulesets,NULL'),('base_premium','bigint',''),('discount_percent','numeric(5,2)',''),
 ('final_premium','bigint',''),('valid_until','timestamptz',''),('is_selected','boolean','')])
add('orders','order','سفارش خرید',[
 ('customer_id','uuid','FK=customers'),('quote_id','uuid','FK=quotes'),
 ('status','enum(draft,pending_payment,paid,pending_review,approved,issued,rejected,cancelled)',''),
 ('auto_issued','boolean',''),('assigned_expert_id','uuid','FK=users,NULL'),('created_at','timestamptz',''),('updated_at','timestamptz','')])
add('payments','order','پرداخت‌ها',[
 ('order_id','uuid','FK=orders'),('amount','bigint',''),('gateway','varchar(50)',''),('gateway_ref','varchar(100)','NULL'),
 ('status','enum(pending,success,failed,refunded)',''),('paid_at','timestamptz','NULL')])
add('policies','order','بیمه‌نامه‌های صادرشده',[
 ('order_id','uuid','FK=orders,UQ'),('insurance_company_id','uuid','FK=insurance_companies'),('policy_number','varchar(50)',''),
 ('start_date','date',''),('end_date','date',''),('premium','bigint',''),('pdf_url','varchar(500)','NULL'),
 ('issued_by','uuid','FK=users,NULL'),('issued_at','timestamptz',''),('status','enum(active,expired,cancelled)','')])
add('review_tasks','order','صف کار کارشناس صدور',[
 ('order_id','uuid','FK=orders'),('transfer_request_id','uuid','FK=discount_transfer_requests,NULL'),
 ('reason','enum(postal_fallback,identity_mismatch,discount_transfer,deceased_owner,special_vehicle,manual)',''),
 ('status','enum(open,in_review,done)',''),('assigned_to','uuid','FK=users,NULL'),
 ('decision','enum(approved,rejected,more_docs)','NULL'),('decision_note','text','NULL'),('created_at','timestamptz',''),('decided_at','timestamptz','NULL')])

add('discount_transfer_requests','transfer','درخواست انتقال تخفیف',[
 ('customer_id','uuid','FK=customers'),('order_id','uuid','FK=orders,NULL'),('insurance_company_id','uuid','FK=insurance_companies'),
 ('applied_ruleset_id','uuid','FK=insurance_company_rulesets'),('transferor_national_id','varchar(10)',''),
 ('transferor_discount_percent','numeric(5,2)',''),('transferor_claim_history','jsonb','NULL'),
 ('receiver_national_id','varchar(10)',''),('relationship','enum(spouse,parent,child,self)',''),
 ('relationship_verified','boolean',''),('verification_method','enum(api,ocr_manual,manual)',''),
 ('source_vehicle_id','uuid','FK=vehicles'),('target_vehicle_id','uuid','FK=vehicles'),('validation_results','jsonb',''),
 ('status','enum(pending_documents,pending_review,approved,rejected,expired)',''),('rejection_reason','text','NULL'),
 ('reviewed_by','uuid','FK=users,NULL'),('reviewed_at','timestamptz','NULL'),('created_at','timestamptz',''),('updated_at','timestamptz','')])
add('discount_certificates','transfer','گواهی حفظ تخفیف',[
 ('transfer_request_id','uuid','FK=discount_transfer_requests,NULL'),('holder_national_id','varchar(10)',''),
 ('discount_percent','numeric(5,2)',''),('issuing_insurer_id','uuid','FK=insurance_companies'),
 ('pdf_url','varchar(500)',''),('issued_at','timestamptz','')])

add('documents','support','مدارک بارگذاری‌شده',[
 ('customer_id','uuid','FK=customers'),('order_id','uuid','FK=orders,NULL'),
 ('transfer_request_id','uuid','FK=discount_transfer_requests,NULL'),
 ('doc_type','enum(national_card,birth_certificate,death_certificate,endorsement,plate_history,other)',''),
 ('storage_url','varchar(500)',''),('ocr_result','jsonb','NULL'),('created_at','timestamptz','')])
add('notifications','support','اعلان‌ها (SMS/Email/In-app)',[
 ('customer_id','uuid','FK=customers,NULL'),('user_id','uuid','FK=users,NULL'),
 ('channel','enum(sms,email,in_app)',''),('template_code','varchar(100)',''),('payload','jsonb','NULL'),
 ('status','enum(queued,sent,failed)',''),('sent_at','timestamptz','NULL')])
add('audit_logs','support','لاگ ممیزی',[
 ('actor_user_id','uuid','FK=users,NULL'),('actor_customer_id','uuid','FK=customers,NULL'),('action','varchar(100)',''),
 ('entity_type','varchar(100)',''),('entity_id','uuid','NULL'),('ip_address','varchar(45)','NULL'),
 ('payload','jsonb','NULL'),('created_at','timestamptz','')])
T['audit_logs']['cols'][1]=('tenant_id','uuid','FK=tenants,NULL')

def fks():
    for t,d in T.items():
        for n,ty,f in d['cols']:
            for tok in f.split(','):
                if tok.startswith('FK='):
                    yield t,n,tok[3:],('NULL' in f.split(',')),('UQ' in f.split(','))
