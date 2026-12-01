import { useEffect, useState, type FormEvent } from "react";

type Check = { rule: string; passed: boolean; message: string | null; method: string | null };
type RuleSet = { code: string; version: number; companyCode: string };
type Precheck = {
  eligible: boolean;
  discountPercent: number;
  rejectionReasonCode: string | null;
  ruleSet: RuleSet;
  checks: Check[];
  requiredDocuments: string[];
};

type DocumentInfo = {
  id: string;
  documentType: string;
  fileName: string;
  scanStatus: string;
  ocrStatus: string;
  ocrFullName: string | null;
  ocrBirthCertificateNo: string | null;
  ocrConfidence: number | null;
  uploadedAt: string;
};

type TransferDetail = {
  id: string;
  requestNo: number;
  status: string;
  version: number;
  discountPercent: number;
  requiredDocuments: string[];
  documents: DocumentInfo[];
  expiresAt: string;
  rejectionReasonCode: string | null;
  rejectionReason: string | null;
  reviewNote: string | null;
  reviewerName: string | null;
};

const companies = [
  { code: "alborz", name: "بیمه البرز" },
  { code: "asia", name: "بیمه آسیا" },
  { code: "iran", name: "بیمه ایران" },
];

const relationships = [
  { code: "self", name: "خودم (خودروی دیگر)" },
  { code: "spouse", name: "همسر" },
  { code: "parent", name: "والد" },
  { code: "child", name: "فرزند" },
  { code: "ownerdeath", name: "انتقال پس از فوت مالک به وارث" },
];

const categories = [
  { code: "sedan", name: "سواری" },
  { code: "suv", name: "شاسی‌بلند" },
];

const documentLabels: Record<string, string> = {
  birth_certificate: "شناسنامه",
  national_id_card: "کارت ملی",
  vehicle_card: "کارت خودرو",
  transfer_commitment: "تعهدنامه انتقال تخفیف",
  death_certificate: "گواهی فوت مالک",
  inheritance_document: "گواهی انحصار وراثت",
};

const statusLabels: Record<string, string> = {
  pendingdocuments: "در انتظار مدارک",
  pendingreview: "در انتظار بررسی کارشناس",
  approved: "تأییدشده",
  rejected: "ردشده",
  expired: "منقضی‌شده",
};

const statusHints: Record<string, string> = {
  pendingdocuments: "مدارک لازم را بارگذاری کنید؛ پس از کامل شدن، درخواست به صف کارشناس می‌رود.",
  pendingreview: "مدارک دریافت شد و درخواست در صف بررسی کارشناس است.",
  approved: "تخفیف تأیید شد و هنگام صدور بیمه‌نامه قابل اعمال است.",
  rejected: "درخواست رد شد؛ در صورت رفع مشکل می‌توانید درخواست تازه ثبت کنید.",
  expired: "مهلت درخواست پایان یافته است؛ ثبت درخواست تازه ممکن است.",
};

const dateFormat = new Intl.DateTimeFormat("fa-IR", { dateStyle: "medium" });

async function api<T>(path: string, token: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: {
      Accept: "application/json",
      ...(init?.body instanceof FormData ? {} : { "Content-Type": "application/json" }),
      Authorization: `Bearer ${token}`,
      ...init?.headers,
    },
  });
  const json = await response.json().catch(() => ({}));
  if (!response.ok) {
    const error = (json as { error?: { message?: string } }).error;
    throw new Error(error?.message || "درخواست انجام نشد.");
  }
  return json as T;
}

export default function DiscountTransfer({ token }: { token: string }) {
  const [form, setForm] = useState({
    companyCode: "alborz",
    transferorNationalId: "",
    receiverNationalId: "",
    relationship: "parent",
    sourcePlate: "",
    targetPlate: "",
    targetVehicleCategory: "sedan",
    targetVehicleYear: "1395",
    targetVehicleValue: "8500000000",
    targetClaimCount: "0",
  });
  const [precheck, setPrecheck] = useState<Precheck | null>(null);
  const [request, setRequest] = useState<TransferDetail | null>(null);
  const [legalAccepted, setLegalAccepted] = useState(false);
  const [busy, setBusy] = useState<"precheck" | "create" | string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const result = await api<{ data: TransferDetail[] }>("/api/v1/discount-transfers", token);
        if (!cancelled && result.data.length > 0) {
          setRequest(result.data[0]);
        }
      } catch {
        // /.
      }
    })();
    return () => { cancelled = true; };
  }, [token]);

  const update = (key: keyof typeof form, value: string) => {
    setForm((current) => ({ ...current, [key]: value }));
    setPrecheck(null);
    setLegalAccepted(false);
  };

  const payload = () => ({
    ...form,
    targetVehicleYear: Number(form.targetVehicleYear),
    targetVehicleValue: Number(form.targetVehicleValue),
    targetClaimCount: Number(form.targetClaimCount),
  });

  async function refresh(requestId: string) {
    const result = await api<{ data: TransferDetail }>(`/api/v1/discount-transfers/${requestId}`, token);
    setRequest(result.data);
  }

  async function runPrecheck(event: FormEvent) {
    event.preventDefault();
    setError(null);
    setLegalAccepted(false);
    setBusy("precheck");
    try {
      const result = await api<{ data: Precheck }>("/api/v1/discount-transfers/precheck", token, {
        method: "POST",
        body: JSON.stringify(payload()),
      });
      setPrecheck(result.data);
    } catch (err) {
      setPrecheck(null);
      setError(err instanceof Error ? err.message : "پیش‌بررسی انجام نشد.");
    } finally {
      setBusy(null);
    }
  }

  async function createRequest() {
    setError(null);
    setBusy("create");
    try {
      const result = await api<{ data: TransferDetail }>("/api/v1/discount-transfers", token, {
        method: "POST",
        body: JSON.stringify({ ...payload(), legalAccepted }),
      });
      setRequest(result.data);
      setPrecheck(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "ثبت درخواست انجام نشد.");
    } finally {
      setBusy(null);
    }
  }

  async function upload(documentType: string, file: File) {
    if (!request) return;
    setError(null);
    setBusy(`upload:${documentType}`);
    try {
      const body = new FormData();
      body.append("file", file);
      body.append("documentType", documentType);
      await api(`/api/v1/discount-transfers/${request.id}/documents`, token, {
        method: "POST",
        body,
      });
      await refresh(request.id);
    } catch (err) {
      setError(err instanceof Error ? err.message : "بارگذاری مدرک انجام نشد.");
    } finally {
      setBusy(null);
    }
  }

  return (
    <section className="mt-6 rounded-3xl border border-line bg-surface p-6 shadow-card sm:p-8">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="text-xs font-semibold text-brand">انتقال تخفیف عدم خسارت</p>
          <h2 className="mt-2 text-xl font-bold">تخفیف خودروی قبلی را به خودروی جدید منتقل کنید</h2>
          <p className="mt-2 text-sm leading-6 text-ink-muted">
            ابتدا شرایط انتقال با قواعد شرکت بیمه بررسی می‌شود؛ نتیجه هر بررسی و دلیل رد نمایش داده می‌شود.
          </p>
        </div>
        <span className="rounded-full bg-brand-soft px-3 py-1 text-[11px] font-semibold text-brand">پیش‌بررسی رایگان</span>
      </div>

      {request ? (
        <RequestPanel
          request={request}
          busy={busy}
          onRefresh={() => void refresh(request.id)}
          onUpload={(type, file) => void upload(type, file)}
        />
      ) : null}

      <form className="mt-5 grid gap-4 sm:grid-cols-2 lg:grid-cols-3" onSubmit={runPrecheck}>
        <label className="text-xs font-semibold">
          شرکت بیمه
          <select
            value={form.companyCode}
            onChange={(event) => update("companyCode", event.target.value)}
            className="mt-2 w-full rounded-xl border border-line bg-surface px-3 py-2.5 text-sm font-normal outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft"
          >
            {companies.map((company) => (
              <option key={company.code} value={company.code}>{company.name}</option>
            ))}
          </select>
        </label>

        <label className="text-xs font-semibold">
          نسبت با انتقال‌دهنده
          <select
            value={form.relationship}
            onChange={(event) => update("relationship", event.target.value)}
            className="mt-2 w-full rounded-xl border border-line bg-surface px-3 py-2.5 text-sm font-normal outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft"
          >
            {relationships.map((item) => (
              <option key={item.code} value={item.code}>{item.name}</option>
            ))}
          </select>
        </label>

        <label className="text-xs font-semibold">
          گروه خودروی مقصد
          <select
            value={form.targetVehicleCategory}
            onChange={(event) => update("targetVehicleCategory", event.target.value)}
            className="mt-2 w-full rounded-xl border border-line bg-surface px-3 py-2.5 text-sm font-normal outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft"
          >
            {categories.map((category) => (
              <option key={category.code} value={category.code}>{category.name}</option>
            ))}
          </select>
        </label>

        <Field label="کد ملی انتقال‌دهنده" value={form.transferorNationalId} onChange={(value) => update("transferorNationalId", value)} maxLength={10} />
        <Field label="کد ملی گیرنده" value={form.receiverNationalId} onChange={(value) => update("receiverNationalId", value)} maxLength={10} />
        <Field label="ارزش خودروی مقصد (ریال)" value={form.targetVehicleValue} onChange={(value) => update("targetVehicleValue", value)} />
        <Field label="پلاک خودروی مبدأ" value={form.sourcePlate} onChange={(value) => update("sourcePlate", value)} placeholder="45ج678-90" />
        <Field label="پلاک خودروی مقصد" value={form.targetPlate} onChange={(value) => update("targetPlate", value)} placeholder="12ب345-67" />
        <Field label="سال ساخت مقصد (شمسی)" value={form.targetVehicleYear} onChange={(value) => update("targetVehicleYear", value)} />
        <Field label="تعداد خسارت خودروی مقصد" value={form.targetClaimCount} onChange={(value) => update("targetClaimCount", value)} />

        <div className="flex items-end">
          <button
            type="submit"
            disabled={busy !== null}
            className="w-full rounded-xl bg-brand px-4 py-2.5 text-sm font-semibold text-white transition hover:opacity-90 disabled:opacity-50"
          >
            {busy === "precheck" ? "در حال بررسی…" : "پیش‌بررسی شرایط"}
          </button>
        </div>
      </form>

      {error ? <p role="alert" className="mt-4 text-sm text-red-600">{error}</p> : null}

      {precheck ? (
        <div className="mt-5 rounded-2xl border border-line p-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className={`text-sm font-bold ${precheck.eligible ? "text-green-700" : "text-red-600"}`}>
              {precheck.eligible
                ? `قابل انتقال است؛ تخفیف ${precheck.discountPercent}٪`
                : "شرایط انتقال برقرار نیست"}
            </p>
            <span className="text-[11px] text-ink-muted">
              RuleSet {precheck.ruleSet.code} · نسخه {precheck.ruleSet.version}
            </span>
          </div>

          <ul className="mt-3 space-y-2 text-xs">
            {precheck.checks.map((check) => (
              <li key={check.rule} className="flex gap-2 leading-6">
                <i
                  className={`fa-solid mt-1 ${check.passed ? "fa-circle-check text-green-600" : "fa-circle-xmark text-red-500"}`}
                  aria-hidden="true"
                />
                <span className={check.passed ? "text-ink-muted" : "text-red-700"}>
                  {check.passed ? ruleLabel(check.rule) : check.message}
                </span>
              </li>
            ))}
          </ul>

          {precheck.eligible ? (
            <>
              <div className="mt-4 rounded-xl bg-amber-50 p-3 text-xs leading-6 text-amber-900">
                با تأیید این درخواست، اعلام می‌کنم اطلاعات و مدارک ارائه‌شده صحیح است و مسئولیت هرگونه اظهار خلاف
                واقع بر عهده من است. انتقال تخفیف فقط یک‌بار و طبق ماده ۷ قانون بیمه شخص ثالث ممکن است.
              </div>
              <label className="mt-3 flex items-start gap-2 text-xs leading-6">
                <input
                  type="checkbox"
                  checked={legalAccepted}
                  onChange={(event) => setLegalAccepted(event.target.checked)}
                  className="mt-1"
                />
                هشدار حقوقی را خواندم و تأیید می‌کنم.
              </label>
              <div className="mt-3 flex flex-wrap items-center gap-3">
                <button
                  type="button"
                  disabled={!legalAccepted || busy !== null}
                  onClick={() => void createRequest()}
                  className="rounded-xl bg-brand px-4 py-2.5 text-sm font-semibold text-white transition hover:opacity-90 disabled:opacity-50"
                >
                  {busy === "create" ? "در حال ثبت…" : "ثبت درخواست انتقال"}
                </button>
                <span className="text-[11px] text-ink-muted">
                  مدارک لازم: {precheck.requiredDocuments.map((doc) => documentLabels[doc] ?? doc).join("، ")}
                </span>
              </div>
            </>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}

function RequestPanel(props: {
  request: TransferDetail;
  busy: string | null;
  onRefresh: () => void;
  onUpload: (documentType: string, file: File) => void;
}) {
  const { request } = props;
  const documents = request.documents ?? [];
  const byType = new Map(documents.map((document) => [document.documentType, document]));
  const canUpload = request.status === "pendingdocuments";
  const tone = request.status === "approved"
    ? "border-green-200 bg-green-50 text-green-900"
    : request.status === "rejected"
      ? "border-red-200 bg-red-50 text-red-900"
      : request.status === "expired"
        ? "border-amber-200 bg-amber-50 text-amber-900"
        : "border-line bg-surface-muted/40";

  return (
    <div className={`mt-5 rounded-2xl border p-4 ${tone}`}>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <p className="text-sm font-bold">
            درخواست #{request.requestNo} · تخفیف {request.discountPercent}٪
          </p>
          <p className="mt-1 text-xs leading-6">
            وضعیت: {statusLabels[request.status] ?? request.status} — {statusHints[request.status] ?? ""}
          </p>
          <p className="mt-1 text-[11px] opacity-80">
            مهلت: {dateFormat.format(new Date(request.expiresAt))}
            {request.reviewerName ? ` · کارشناس: ${request.reviewerName}` : ""}
          </p>
        </div>
        <button
          type="button"
          onClick={props.onRefresh}
          className="rounded-lg border border-current/20 px-3 py-1.5 text-[11px] font-semibold"
        >
          <i className="fa-solid fa-rotate ml-1" aria-hidden="true" />
          به‌روزرسانی وضعیت
        </button>
      </div>

      {request.rejectionReason ? (
        <p className="mt-3 rounded-xl bg-white/60 p-3 text-xs leading-6">
          <span className="font-semibold">دلیل: </span>
          {request.rejectionReason}
          {request.rejectionReasonCode ? <span className="numeric mx-1 opacity-70">({request.rejectionReasonCode})</span> : null}
        </p>
      ) : null}

      <div className="mt-4 grid gap-2">
        {request.requiredDocuments.map((type) => {
          const document = byType.get(type);
          const uploading = props.busy === `upload:${type}`;
          return (
            <div key={type} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface px-3 py-2.5">
              <div className="min-w-0">
                <p className="text-xs font-semibold">{documentLabels[type] ?? type}</p>
                {document ? (
                  <p className="mt-1 text-[11px] text-ink-muted">
                    {document.fileName}
                    {document.scanStatus === "quarantined"
                      ? " · قرنطینه‌شده (فایل آلوده)"
                      : document.ocrFullName
                        ? ` · OCR: ${document.ocrFullName}${document.ocrBirthCertificateNo ? ` / ${document.ocrBirthCertificateNo}` : ""}`
                        : " · بارگذاری شد"}
                  </p>
                ) : (
                  <p className="mt-1 text-[11px] text-ink-muted">هنوز بارگذاری نشده است.</p>
                )}
              </div>

              {canUpload ? (
                <label className={`cursor-pointer rounded-lg border border-line px-3 py-1.5 text-[11px] font-semibold ${uploading ? "opacity-50" : "hover:border-brand hover:text-brand"}`}>
                  {uploading ? "در حال بارگذاری…" : document ? "جایگزینی فایل" : "انتخاب و بارگذاری"}
                  <input
                    type="file"
                    accept=".pdf,.jpg,.jpeg,.png,application/pdf,image/jpeg,image/png"
                    className="hidden"
                    disabled={uploading}
                    onChange={(event) => {
                      const file = event.target.files?.[0];
                      event.target.value = "";
                      if (file) props.onUpload(type, file);
                    }}
                  />
                </label>
              ) : document ? (
                <span className="rounded-full bg-emerald-50 px-3 py-1 text-[11px] font-semibold text-emerald-700">
                  {document.scanStatus === "quarantined" ? "قرنطینه" : "دریافت شد"}
                </span>
              ) : null}
            </div>
          );
        })}
      </div>

      <p className="mt-3 text-[11px] leading-6 opacity-80">
        فرمت PDF/JPG/PNG تا ۱۰ مگابایت. برای OCR شناسنامه، نام فایل را به شکل «نام‌و‌نام‌خانوادگی__شماره‌شناسنامه» بگذارید.
      </p>
    </div>
  );
}

function ruleLabel(rule: string): string {
  const labels: Record<string, string> = {
    transferor_discount: "تخفیف فعال انتقال‌دهنده تأیید شد",
    relationship: "نسبت برای انتقال مجاز است",
    relationship_verified: "رابطه انتقال‌دهنده و گیرنده تأیید شد",
    same_vehicle_category: "گروه خودروی مبدأ و مقصد یکسان است",
    no_previous_transfer: "سابقه انتقال قبلی وجود ندارد",
    min_vehicle_year: "سال ساخت خودروی مقصد مجاز است",
    max_vehicle_value: "ارزش خودروی مقصد در سقف مجاز است",
    max_vehicle_age: "عمر خودروی مقصد مجاز است",
    no_claims_on_target: "خودروی مقصد سابقه خسارت ندارد",
    no_active_request: "درخواست فعال دیگری وجود ندارد",
  };
  return labels[rule] ?? rule;
}

function Field(props: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  maxLength?: number;
}) {
  return (
    <label className="text-xs font-semibold">
      {props.label}
      <input
        value={props.value}
        onChange={(event) => props.onChange(event.target.value)}
        placeholder={props.placeholder}
        maxLength={props.maxLength}
        inputMode="numeric"
        dir="ltr"
        className="numeric mt-2 w-full rounded-xl border border-line bg-surface px-3 py-2.5 text-left text-sm font-normal outline-none placeholder:text-ink-muted focus:border-brand focus:ring-4 focus:ring-brand-soft"
      />
    </label>
  );
}
