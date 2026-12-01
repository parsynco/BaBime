import { useCallback, useEffect, useMemo, useState } from "react";
import { useTenantBranding } from "@babimeh/shared-ui/react";
import DiscountReview from "./DiscountReview";

type Status = "pending_review" | "pending_documents" | "issued" | "rejected" | string;

interface QueueItem {
  orderId: string;
  orderNo: number;
  status: Status;
  companyCode: string;
  companyName: string;
  totalAmount: number;
  vehiclePlateDisplay: string | null;
  maskedNationalId: string | null;
  reviewReasonCode: string | null;
  rejectionReasonCode: string | null;
  assignedExpertName: string | null;
  policyNumber: string | null;
  createdAt: string;
  paidAt: string | null;
  waitingMinutes: number;
  version: number;
  overdue: boolean;
}

interface QueueSummary {
  pendingReview: number;
  pendingDocuments: number;
  issuedToday: number;
  overdue: number;
}

interface CaseDetail {
  item: QueueItem;
  customerPhoneMasked: string | null;
  decision: string | null;
  inquiryCompletedAt: string | null;
  verification: { service: string; status: string; errorCode: string | null }[];
  events: { type: string; from: string | null; to: string; at: string; actorType: string }[];
  reviewNote: string | null;
  assignedExpertId: string | null;
  assignedAt: string | null;
  canIssue: boolean;
  reasonCodes: string[];
}

interface ActionPayload {
  expectedVersion: number;
  note?: string;
  policyNumber?: string;
  trackingCode?: string;
  reasonCode?: string;
}

const statusLabels: Record<string, string> = {
  pending_review: "در انتظار بررسی",
  pending_documents: "نیازمند مدرک",
  pending_payment: "در انتظار پرداخت",
  paid: "پرداخت‌شده",
  issuing: "در حال صدور",
  issued: "صادرشده",
  rejected: "ردشده",
  cancelled: "لغوشده",
};

const statusStyles: Record<string, string> = {
  pending_review: "bg-amber-50 text-amber-700",
  pending_documents: "bg-sky-50 text-sky-700",
  issued: "bg-emerald-50 text-emerald-700",
  rejected: "bg-rose-50 text-rose-700",
};

const reasonLabels: Record<string, string> = {
  DOCUMENTS_MISMATCH: "ناخوانا یا ناسازگار بودن مدارک",
  VEHICLE_MISMATCH: "عدم تطابق پلاک/مالکیت خودرو",
  PREMIUM_MISMATCH: "اختلاف در حق بیمه",
  POLICY_NOT_ISSUABLE: "قابل صدور نبودن در شرکت بیمه",
  DUPLICATE_REQUEST: "درخواست تکراری/بیمه‌نامه فعال",
  OTHER: "سایر موارد",
  ISSUER_DOWN: "در دسترس نبودن سامانه شرکت بیمه",
  ISSUER_UNAVAILABLE: "نبود adapter صدور برای این شرکت",
  ISSUER_FAILED: "خطای صدور در شرکت بیمه",
  ISSUER_INVALID_REQUEST: "رد درخواست صدور توسط شرکت بیمه",
  VERIFICATION_EXPIRED: "منقضی شدن اعتبار استعلام",
  VERIFICATION_NOT_PROCEED: "نتیجه استعلام اجازه صدور خودکار نمی‌دهد",
  VERIFICATION_NOT_COMPLETED: "ناقص بودن استعلام",
  VERIFICATION_MISSING: "نبود نتیجه استعلام",
  VERIFICATION_SERVICE_UNHEALTHY: "خطا در یکی از سرویس‌های استعلام",
  PAYMENT_NOT_VERIFIED: "تأیید نشدن پرداخت",
  POLICY_NUMBER_TAKEN: "تکراری بودن شماره بیمه‌نامه",
};

const decisionLabels: Record<string, string> = {
  approved: "هویت و مدارک تأیید شد",
  needs_correction: "نیازمند اصلاح توسط مشتری",
  referred: "ارجاع به کارشناس",
  rejected: "رد استعلام",
  pending_provider: "در انتظار سرویس بیرونی",
};

const eventLabels: Record<string, string> = {
  "order.created": "ایجاد سفارش",
  "quote.accepted": "پذیرش نرخ",
  "payment.verified": "تأیید پرداخت",
  "policy.issuing": "شروع صدور",
  "order.pending_review": "ارجاع به بررسی",
  "order.assigned": "تخصیص کارشناس",
  "order.pending_documents": "درخواست مدرک",
  "order.rejected": "رد پرونده",
  "policy.issued": "صدور بیمه‌نامه",
  "order.cancelled": "لغو سفارش",
  "expert.sla_breached": "نقض SLA بررسی",
};

const filters: { key: string; label: string }[] = [
  { key: "pending_review", label: "در انتظار بررسی" },
  { key: "pending_documents", label: "نیازمند مدرک" },
  { key: "issued", label: "صادرشده" },
  { key: "rejected", label: "ردشده" },
  { key: "all", label: "همه" },
];

class ApiError extends Error {
  constructor(
    readonly code: string,
    message: string,
    readonly status: number,
  ) {
    super(message);
  }
}

async function api<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: { "Content-Type": "application/json", ...(init?.headers ?? {}) },
    credentials: "same-origin",
  });

  if (!response.ok) {
    let code = `HTTP_${response.status}`;
    let message = "درخواست انجام نشد.";
    try {
      const body = (await response.json()) as { error?: { code?: string; message?: string } };
      code = body.error?.code ?? code;
      message = body.error?.message ?? message;
    } catch {
      // JSON ().
    }

    throw new ApiError(code, message, response.status);
  }

  return (await response.json()) as T;
}

function formatAmount(amount: number): string {
  return new Intl.NumberFormat("fa-IR").format(amount);
}

function formatMinutes(minutes: number): string {
  if (minutes < 60) return `${formatAmount(minutes)} دقیقه`;
  const hours = Math.floor(minutes / 60);
  const rest = minutes % 60;
  return rest === 0 ? `${formatAmount(hours)} ساعت` : `${formatAmount(hours)} ساعت و ${formatAmount(rest)} دقیقه`;
}

function formatTime(value: string): string {
  return new Intl.DateTimeFormat("fa-IR", { dateStyle: "short", timeStyle: "short" }).format(new Date(value));
}

export default function App() {
  const branding = useTenantBranding(import.meta.env.VITE_TENANT_CODE);

  const [status, setStatus] = useState("pending_review");
  const [search, setSearch] = useState("");
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<QueueItem[]>([]);
  const [summary, setSummary] = useState<QueueSummary | null>(null);
  const [queueState, setQueueState] = useState<"loading" | "ready" | "unauthorized" | "error">("loading");
  const [queueError, setQueueError] = useState<string | null>(null);

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [detail, setDetail] = useState<CaseDetail | null>(null);
  const [detailState, setDetailState] = useState<"idle" | "loading" | "error">("idle");

  const [note, setNote] = useState("");
  const [policyNumber, setPolicyNumber] = useState("");
  const [trackingCode, setTrackingCode] = useState("");
  const [reasonCode, setReasonCode] = useState("DOCUMENTS_MISMATCH");
  const [busy, setBusy] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);
  const [actionNotice, setActionNotice] = useState<string | null>(null);

  const loadQueue = useCallback(async (currentStatus: string, term: string) => {
    setQueueState("loading");
    setQueueError(null);
    try {
      const params = new URLSearchParams({ status: currentStatus, take: "100" });
      if (term.trim()) params.set("search", term.trim());
      const payload = await api<{ data: QueueItem[]; summary: QueueSummary }>(`/api/v1/expert/queue?${params}`);
      setItems(payload.data);
      setSummary(payload.summary);
      setQueueState("ready");
    } catch (error) {
      if (error instanceof ApiError && (error.status === 401 || error.status === 403)) {
        setQueueState("unauthorized");
        return;
      }

      setQueueError(error instanceof Error ? error.message : "خطا در دریافت صف.");
      setQueueState("error");
    }
  }, []);

  useEffect(() => {
    void loadQueue(status, query);
  }, [loadQueue, status, query]);

  useEffect(() => {
    const handle = window.setTimeout(() => setQuery(search), 300);
    return () => window.clearTimeout(handle);
  }, [search]);

  const loadDetail = useCallback(async (orderId: string) => {
    setDetailState("loading");
    setActionError(null);
    try {
      const payload = await api<{ data: CaseDetail }>(`/api/v1/expert/cases/${orderId}`);
      setDetail(payload.data);
      setDetailState("idle");
      setNote(payload.data.reviewNote ?? "");
      setPolicyNumber("");
      setTrackingCode("");
      setReasonCode(payload.data.reasonCodes[0] ?? "DOCUMENTS_MISMATCH");
    } catch (error) {
      setDetail(null);
      setDetailError(error);
      setDetailState("error");
    }
  }, []);

  function setDetailError(error: unknown) {
    setActionError(error instanceof Error ? error.message : "خطا در دریافت پرونده.");
  }

  async function selectCase(item: QueueItem) {
    setSelectedId(item.orderId);
    setActionNotice(null);
    setActionError(null);
    await loadDetail(item.orderId);
  }

  async function runAction(
    action: "assign" | "approve" | "reject" | "documents",
    build: (version: number) => ActionPayload,
  ) {
    if (!detail) return;

    setBusy(action);
    setActionError(null);
    setActionNotice(null);
    try {
      const payload = await api<{ data: { policyNumber: string | null; version: number | null } }>(
        `/api/v1/expert/cases/${detail.item.orderId}/${action}`,
        { method: "POST", body: JSON.stringify(build(detail.item.version)) },
      );

      const labels: Record<typeof action, string> = {
        assign: "پرونده به شما تخصیص یافت.",
        approve: payload.data.policyNumber
          ? `بیمه‌نامه ${payload.data.policyNumber} صادر شد.`
          : "پرونده تأیید شد.",
        reject: "پرونده رد شد.",
        documents: "درخواست مدرک ثبت شد.",
      };
      setActionNotice(labels[action]);
      await Promise.all([loadDetail(detail.item.orderId), loadQueue(status, query)]);
    } catch (error) {
      setActionError(error instanceof Error ? error.message : "اقدام انجام نشد.");
    } finally {
      setBusy(null);
    }
  }

  const isOpen =
    detail !== null &&
    (detail.item.status === "pending_review" || detail.item.status === "pending_documents");

  const cards = useMemo(
    () => [
      { label: "در انتظار بررسی", value: summary?.pendingReview ?? 0, icon: "fa-inbox" },
      { label: "نیازمند مدارک", value: summary?.pendingDocuments ?? 0, icon: "fa-file-circle-question" },
      { label: "صدور امروز", value: summary?.issuedToday ?? 0, icon: "fa-file-circle-check" },
      { label: "بیش از ۳۰ دقیقه", value: summary?.overdue ?? 0, icon: "fa-hourglass-half" },
    ],
    [summary],
  );

  return (
    <div className="flex min-h-screen bg-surface-muted">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:start-2 focus:top-2 focus:z-50 focus:rounded-lg focus:bg-brand focus:px-3 focus:py-1.5 focus:text-sm focus:font-bold focus:text-white">
        پرش به محتوای اصلی
      </a>
      <aside className="hidden w-64 shrink-0 flex-col border-l border-line bg-surface lg:flex">
        <div className="flex h-16 items-center gap-2.5 border-b border-line px-5">
          {branding.logoUrl ? (
            <img src={branding.logoUrl} alt={branding.displayName} className="h-9 w-9 rounded-xl object-contain" />
          ) : (
            <span className="grid size-9 place-items-center rounded-xl bg-brand text-white">
              <i className="fa-solid fa-shield-halved" aria-hidden="true" />
            </span>
          )}
          <div>
            <p className="text-sm font-bold leading-5">{branding.displayName}</p>
            <p className="text-[11px] text-ink-muted">پنل کارشناس</p>
          </div>
        </div>

        <nav className="flex-1 space-y-1 p-3" aria-label="منوی کارشناس">
          <span className="flex items-center gap-3 rounded-lg bg-brand-soft px-3 py-2.5 text-sm font-semibold text-brand">
            <i className="fa-solid fa-inbox w-4 text-center" aria-hidden="true" />
            صف کار
          </span>
        </nav>

        <div className="border-t border-line p-4 text-[11px] leading-6 text-ink-muted">
          <p className="font-semibold text-ink">Sprint 9 — مدارک و انتقال تخفیف</p>
          <p>بررسی سفارش و انتقال تخفیف با قفل نسخه.</p>
        </div>
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-16 items-center justify-between gap-4 border-b border-line bg-surface px-4 sm:px-6">
          <div className="flex items-center gap-3">
            <span className="grid size-9 place-items-center rounded-lg bg-brand text-white lg:hidden">
              <i className="fa-solid fa-shield-halved" aria-hidden="true" />
            </span>
            <div>
              <p className="text-sm font-bold">صف کار کارشناس</p>
              <p className="text-[11px] text-ink-muted">موارد ارجاعی و نیازمند بررسی</p>
            </div>
          </div>

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={() => void loadQueue(status, query)}
              className="rounded-lg border border-line px-3 py-2 text-xs font-medium text-ink-muted transition hover:text-brand"
            >
              <i className="fa-solid fa-rotate ml-1 text-[10px]" aria-hidden="true" />
              به‌روزرسانی
            </button>
            <a
              href="/admin"
              className="hidden rounded-lg border border-line px-3 py-2 text-xs font-medium text-ink-muted transition hover:text-brand sm:inline-block"
            >
              پنل مدیریت
            </a>
          </div>
        </header>

        <main id="main" className="flex-1 p-4 sm:p-6 lg:p-8" tabIndex={-1}>
          {queueState === "unauthorized" ? (
            <div className="mx-auto max-w-lg rounded-2xl border border-line bg-surface p-8 text-center">
              <span className="mx-auto grid size-14 place-items-center rounded-2xl bg-amber-50 text-amber-600">
                <i className="fa-solid fa-lock text-xl" aria-hidden="true" />
              </span>
              <h1 className="mt-4 text-sm font-bold">برای دیدن صف کار وارد شوید</h1>
              <p className="mt-2 text-xs leading-6 text-ink-muted">
                این پنل فقط برای کارشناسان همان کارگزاری قابل استفاده است. با حساب کارشناس وارد شوید و به این صفحه
                برگردید.
              </p>
              <a
                href="/admin/login?returnUrl=/issuer/"
                className="mt-4 inline-flex items-center gap-2 rounded-xl bg-brand px-4 py-2.5 text-xs font-semibold text-white"
              >
                <i className="fa-solid fa-right-to-bracket" aria-hidden="true" />
                ورود کارشناس
              </a>
            </div>
          ) : (
            <div className="mx-auto max-w-6xl space-y-5">
              <DiscountReview />

              <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
                {cards.map((card) => (
                  <div key={card.label} className="rounded-2xl border border-line bg-surface p-5">
                    <div className="flex items-center justify-between text-xs text-ink-muted">
                      <span>{card.label}</span>
                      <i className={`fa-solid ${card.icon} text-brand/70`} aria-hidden="true" />
                    </div>
                    <p className="mt-2 text-2xl font-bold">{formatAmount(card.value)}</p>
                  </div>
                ))}
              </div>

              <section className="rounded-2xl border border-line bg-surface">
                <div className="flex flex-col gap-3 border-b border-line px-5 py-4 sm:flex-row sm:items-center sm:justify-between">
                  <div className="flex flex-wrap items-center gap-1.5">
                    {filters.map((filter) => (
                      <button
                        key={filter.key}
                        type="button"
                        onClick={() => setStatus(filter.key)}
                        className={`rounded-full px-3 py-1.5 text-[11px] font-semibold transition ${
                          status === filter.key
                            ? "bg-brand text-white"
                            : "bg-surface-muted text-ink-muted hover:text-brand"
                        }`}
                      >
                        {filter.label}
                      </button>
                    ))}
                  </div>

                  <label className="flex items-center gap-2 rounded-xl border border-line px-3 py-2">
                    <i className="fa-solid fa-magnifying-glass text-[11px] text-ink-muted" aria-hidden="true" />
                    <input
                      value={search}
                      onChange={(event) => setSearch(event.target.value)}
                      placeholder="پلاک، کد ملی یا شماره سفارش"
                      className="w-48 bg-transparent text-xs outline-none placeholder:text-ink-muted/70"
                    />
                  </label>
                </div>

                {queueState === "error" ? (
                  <div className="px-6 py-12 text-center text-xs text-rose-600">{queueError}</div>
                ) : queueState === "loading" && items.length === 0 ? (
                  <div className="px-6 py-12 text-center text-xs text-ink-muted">
                    <i className="fa-solid fa-circle-notch fa-spin ml-2" aria-hidden="true" />
                    در حال دریافت پرونده‌ها…
                  </div>
                ) : items.length === 0 ? (
                  <div className="flex flex-col items-center justify-center px-6 py-16 text-center">
                    <span className="grid size-14 place-items-center rounded-2xl bg-brand-soft text-brand">
                      <i className="fa-solid fa-inbox text-xl" aria-hidden="true" />
                    </span>
                    <p className="mt-4 text-sm font-bold">پرونده‌ای با این فیلتر نیست</p>
                    <p className="mt-2 max-w-sm text-xs leading-6 text-ink-muted">
                      پرونده‌های ارجاعی پس از پرداخت و در صورت نیاز به بررسی، با خلاصه پرونده در این فهرست قرار می‌گیرند.
                    </p>
                  </div>
                ) : (
                  <ul className="divide-y divide-line">
                    {items.map((item) => (
                      <li key={item.orderId}>
                        <button
                          type="button"
                          onClick={() => void selectCase(item)}
                          className={`flex w-full flex-col gap-3 px-5 py-4 text-right transition hover:bg-surface-muted/60 sm:flex-row sm:items-center ${
                            selectedId === item.orderId ? "bg-brand-soft/40" : ""
                          }`}
                        >
                          <div className="min-w-0 flex-1 space-y-1.5">
                            <div className="flex flex-wrap items-center gap-2">
                              <span className="text-sm font-bold">سفارش {formatAmount(item.orderNo)}</span>
                              <span
                                className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                                  statusStyles[item.status] ?? "bg-surface-muted text-ink-muted"
                                }`}
                              >
                                {statusLabels[item.status] ?? item.status}
                              </span>
                              {item.overdue ? (
                                <span className="rounded-full bg-rose-50 px-2 py-0.5 text-[10px] font-semibold text-rose-600">
                                  خارج از SLA
                                </span>
                              ) : null}
                            </div>
                            <p className="truncate text-xs text-ink-muted">
                              {item.companyName} · پلاک {item.vehiclePlateDisplay ?? "—"} · کد ملی{" "}
                              <span dir="ltr">{item.maskedNationalId ?? "—"}</span>
                            </p>
                            <p className="text-[11px] text-ink-muted">
                              {item.assignedExpertName ? `کارشناس: ${item.assignedExpertName}` : "بدون تخصیص"}
                              {item.policyNumber ? ` · بیمه‌نامه ${item.policyNumber}` : ""}
                            </p>
                          </div>

                          <div className="flex items-center gap-4 sm:flex-col sm:items-end sm:gap-1">
                            <span className="text-xs font-semibold">{formatAmount(item.totalAmount)} ریال</span>
                            <span className={`text-[11px] ${item.overdue ? "text-rose-600" : "text-ink-muted"}`}>
                              {formatMinutes(item.waitingMinutes)} در صف
                            </span>
                          </div>
                        </button>
                      </li>
                    ))}
                  </ul>
                )}
              </section>

              {selectedId ? (
                <section className="rounded-2xl border border-line bg-surface">
                  <div className="flex items-center justify-between border-b border-line px-5 py-4">
                    <h2 className="flex items-center gap-2 text-sm font-bold">
                      <i className="fa-solid fa-folder-open text-brand" aria-hidden="true" />
                      خلاصه پرونده
                    </h2>
                    {detail ? (
                      <div className="flex flex-wrap items-center gap-2">
                        <span
                          className={`rounded-full px-2 py-0.5 text-[10px] font-semibold ${
                            statusStyles[detail.item.status] ?? "bg-surface-muted text-ink-muted"
                          }`}
                        >
                          {statusLabels[detail.item.status] ?? detail.item.status}
                        </span>
                        {detail.item.overdue ? (
                          <span className="rounded-full bg-rose-50 px-2 py-0.5 text-[10px] font-semibold text-rose-600">
                            خارج از SLA
                          </span>
                        ) : null}
                      </div>
                    ) : null}
                    <button
                      type="button"
                      onClick={() => {
                        setSelectedId(null);
                        setDetail(null);
                        setDetailState("idle");
                      }}
                      className="text-[11px] text-ink-muted hover:text-brand"
                    >
                      بستن
                    </button>
                  </div>

                  {detailState === "loading" ? (
                    <div className="px-6 py-12 text-center text-xs text-ink-muted">
                      <i className="fa-solid fa-circle-notch fa-spin ml-2" aria-hidden="true" />
                      در حال دریافت پرونده…
                    </div>
                  ) : detailState === "error" ? (
                    <div className="px-6 py-12 text-center text-xs text-rose-600">{actionError}</div>
                  ) : detail ? (
                    <div className="grid gap-5 p-5 lg:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)]">
                      <div className="space-y-4">
                        <dl className="grid gap-3 sm:grid-cols-2">
                          <Field label="مشتری" value={detail.customerPhoneMasked ?? "—"} dir="ltr" />
                          <Field label="نتیجه استعلام" value={detail.decision ? decisionLabels[detail.decision] ?? detail.decision : "—"} />
                          <Field label="شرکت بیمه" value={detail.item.companyName} />
                          <Field label="حق بیمه" value={`${formatAmount(detail.item.totalAmount)} ریال`} />
                          <Field label="پلاک" value={detail.item.vehiclePlateDisplay ?? "—"} />
                          <Field label="کد ملی" value={detail.item.maskedNationalId ?? "—"} dir="ltr" />
                          <Field
                            label="علت ارجاع"
                            value={
                              detail.item.reviewReasonCode
                                ? reasonLabels[detail.item.reviewReasonCode] ?? detail.item.reviewReasonCode
                                : "—"
                            }
                          />
                          <Field
                            label="کارشناس"
                            value={detail.item.assignedExpertName ?? "تخصیص نیافته"}
                          />
                        </dl>

                        <div>
                          <h3 className="text-xs font-bold text-ink-muted">سرویس‌های استعلام</h3>
                          <ul className="mt-2 flex flex-wrap gap-2">
                            {detail.verification.map((service) => (
                              <li
                                key={service.service}
                                className={`rounded-lg px-2.5 py-1.5 text-[11px] ${
                                  service.status === "success"
                                    ? "bg-emerald-50 text-emerald-700"
                                    : "bg-amber-50 text-amber-700"
                                }`}
                              >
                                {service.service}: {service.status}
                                {service.errorCode ? ` (${service.errorCode})` : ""}
                              </li>
                            ))}
                          </ul>
                        </div>

                        <div>
                          <h3 className="text-xs font-bold text-ink-muted">رویدادهای پرونده</h3>
                          <ol className="mt-2 space-y-2 border-r border-line pr-4">
                            {detail.events.map((event, index) => (
                              <li key={`${event.type}-${index}`} className="relative text-[11px] text-ink-muted">
                                <span className="absolute -right-[21px] top-1.5 size-2 rounded-full bg-brand" />
                                <span className="font-semibold text-ink">{eventLabels[event.type] ?? event.type}</span> ·{" "}
                                {statusLabels[event.to] ?? event.to} ·{" "}
                                {formatTime(event.at)} · {event.actorType}
                              </li>
                            ))}
                          </ol>
                        </div>
                      </div>

                      <div className="space-y-4">
                        {actionNotice ? (
                          <p className="rounded-xl bg-emerald-50 px-3 py-2 text-[11px] text-emerald-700">{actionNotice}</p>
                        ) : null}
                        {actionError ? (
                          <div className="rounded-xl bg-rose-50 px-3 py-2 text-[11px] leading-6 text-rose-700">
                            {actionError}
                            <button
                              type="button"
                              onClick={() => void loadDetail(detail.item.orderId)}
                              className="mr-2 font-semibold underline"
                            >
                              بارگذاری دوباره
                            </button>
                          </div>
                        ) : null}

                        <div className="rounded-xl border border-line p-4">
                          <div className="flex items-center justify-between">
                            <p className="text-xs font-bold">تخصیص و اقدام</p>
                            <span className="text-[10px] text-ink-muted">نسخه {formatAmount(detail.item.version)}</span>
                          </div>

                          <button
                            type="button"
                            disabled={busy !== null || !isOpen}
                            onClick={() => void runAction("assign", (version) => ({ expectedVersion: version }))}
                            className="mt-3 w-full rounded-lg border border-line px-3 py-2 text-xs font-semibold text-ink transition hover:border-brand hover:text-brand disabled:opacity-50"
                          >
                            {busy === "assign" ? "در حال تخصیص…" : "تخصیص به من"}
                          </button>

                          <label className="mt-4 block text-[11px] font-semibold text-ink-muted">
                            شماره بیمه‌نامه شرکت (اختیاری)
                          </label>
                          <input
                            value={policyNumber}
                            onChange={(event) => setPolicyNumber(event.target.value)}
                            placeholder="مثلاً 123456789"
                            dir="ltr"
                            className="mt-1 w-full rounded-lg border border-line bg-surface px-3 py-2 text-xs outline-none focus:border-brand"
                          />

                          <label className="mt-3 block text-[11px] font-semibold text-ink-muted">
                            کد رهگیری (اختیاری)
                          </label>
                          <input
                            value={trackingCode}
                            onChange={(event) => setTrackingCode(event.target.value)}
                            dir="ltr"
                            className="mt-1 w-full rounded-lg border border-line bg-surface px-3 py-2 text-xs outline-none focus:border-brand"
                          />

                          <label className="mt-3 block text-[11px] font-semibold text-ink-muted">یادداشت</label>
                          <textarea
                            value={note}
                            onChange={(event) => setNote(event.target.value)}
                            rows={2}
                            className="mt-1 w-full rounded-lg border border-line bg-surface px-3 py-2 text-xs outline-none focus:border-brand"
                          />

                          <button
                            type="button"
                            disabled={busy !== null || !detail.canIssue}
                            onClick={() =>
                              void runAction("approve", (version) => ({
                                expectedVersion: version,
                                note: note.trim() || undefined,
                                policyNumber: policyNumber.trim() || undefined,
                                trackingCode: trackingCode.trim() || undefined,
                              }))
                            }
                            className="mt-3 w-full rounded-lg bg-brand px-3 py-2.5 text-xs font-semibold text-white transition hover:bg-brand/90 disabled:opacity-50"
                          >
                            {busy === "approve" ? "در حال صدور…" : "تأیید و صدور"}
                          </button>
                        </div>

                        <div className="rounded-xl border border-line p-4">
                          <label className="block text-[11px] font-semibold text-ink-muted">دلیل</label>
                          <select
                            value={reasonCode}
                            onChange={(event) => setReasonCode(event.target.value)}
                            className="mt-1 w-full rounded-lg border border-line bg-surface px-3 py-2 text-xs outline-none focus:border-brand"
                          >
                            {detail.reasonCodes.map((code) => (
                              <option key={code} value={code}>
                                {reasonLabels[code] ?? code}
                              </option>
                            ))}
                          </select>

                          <div className="mt-3 grid gap-2 sm:grid-cols-2">
                            <button
                              type="button"
                              disabled={busy !== null || !isOpen}
                              onClick={() =>
                                void runAction("documents", (version) => ({
                                  expectedVersion: version,
                                  reasonCode,
                                  note: note.trim() || undefined,
                                }))
                              }
                              className="rounded-lg border border-sky-200 bg-sky-50 px-3 py-2 text-[11px] font-semibold text-sky-700 transition hover:bg-sky-100 disabled:opacity-50"
                            >
                              {busy === "documents" ? "…" : "درخواست مدرک"}
                            </button>
                            <button
                              type="button"
                              disabled={busy !== null || !isOpen}
                              onClick={() =>
                                void runAction("reject", (version) => ({
                                  expectedVersion: version,
                                  reasonCode,
                                  note: note.trim() || undefined,
                                }))
                              }
                              className="rounded-lg border border-rose-200 bg-rose-50 px-3 py-2 text-[11px] font-semibold text-rose-700 transition hover:bg-rose-100 disabled:opacity-50"
                            >
                              {busy === "reject" ? "…" : "رد پرونده و بازگشت وجه"}
                            </button>
                          </div>
                          <p className="mt-2 text-[10px] leading-5 text-ink-muted">
                            با رد پرونده، وجه پرداخت‌شده به‌صورت خودکار به مشتری بازگردانده می‌شود؛ اگر بازگشت وجه
                            ناموفق باشد پرونده رد نمی‌شود.
                          </p>
                        </div>
                      </div>
                    </div>
                  ) : null}
                </section>
              ) : null}
            </div>
          )}
        </main>

        <footer className="border-t border-line bg-surface px-4 py-3 text-[11px] text-ink-muted sm:px-6">
          © ۱۴۰۵ بابیمه — پنل کارشناس
        </footer>
      </div>
    </div>
  );
}

function Field({ label, value, dir }: { label: string; value: string; dir?: "ltr" }) {
  return (
    <div className="rounded-lg bg-surface-muted/60 px-3 py-2">
      <dt className="text-[10px] text-ink-muted">{label}</dt>
      <dd className="mt-0.5 text-xs font-semibold" dir={dir}>
        {value}
      </dd>
    </div>
  );
}
