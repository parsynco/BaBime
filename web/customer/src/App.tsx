import { useCallback, useEffect, useState, type FormEvent } from "react";
import { useTenantBranding } from "@babimeh/shared-ui/react";

import DiscountTransfer from "./DiscountTransfer";

type AuthUser = { id: string; tenantCode: string; phoneNumber: string };
type AuthState = { accessToken: string; user: AuthUser } | null;
type Step = "loading" | "phone" | "code" | "inquiry" | "progress";

type ServiceState = "pending" | "running" | "success" | "failed" | "unavailable";
type InquiryService = {
  kind: string;
  label: string;
  state: ServiceState;
  provider: string | null;
  durationMs: number;
  error: string | null;
};
type DecisionOutcome = "approved" | "needscorrection" | "referred" | "rejected" | "pendingprovider";
type InquiryDecision = {
  outcome: DecisionOutcome;
  canContinueToQuotes: boolean;
  canRetryLater: boolean;
  noClaimDiscountPercent: number;
  reasons: { code: string; message: string }[];
};
type Inquiry = {
  id: string;
  status: "running" | "completed";
  services: InquiryService[];
  decision: InquiryDecision | null;
};

type QuoteBreakdown = {
  premiumBase: number;
  discountAmount: number;
  penaltyAmount: number;
  extrasAmount: number;
  leviesAmount: number;
  roundingAdjustment: number;
  totalAmount: number;
};
type Quote = {
  id: string;
  companyCode: string;
  companyName: string;
  discountPercent: number;
  breakdown: QuoteBreakdown;
  totalAmount: number;
  status: string;
  validUntil: string;
  payable: boolean;
};
type QuoteSet = {
  inquiryId: string;
  expiresAt: string;
  expired: boolean;
  quotes: Quote[];
  excluded: { companyCode: string; companyName: string; reason: string }[];
};

type OrderPolicy = {
  id: string;
  policyNumber: string;
  trackingCode: string | null;
  companyName: string;
  vehiclePlate: string | null;
  vehiclePlateDisplay: string | null;
  startsAt: string;
  endsAt: string;
  documentUrl: string;
};
type Order = {
  id: string;
  orderNo: number;
  status: string;
  companyName: string;
  totalAmount: number;
  createdAt: string;
  paymentDeadline: string | null;
  paidAt: string | null;
  paymentId: string | null;
  reviewReasonCode: string | null;
  policy: OrderPolicy | null;
};
type PaymentStart = {
  paymentId: string;
  status: string;
  amount: number;
  gateway: string;
  authority: string;
  redirectUrl: string;
};

type OrderStatusLabel = { text: string; className: string };

const orderStatuses: Record<string, OrderStatusLabel> = {
  draft: { text: "پیش‌نویس", className: "bg-surface-muted text-ink-muted" },
  pendingpayment: { text: "در انتظار پرداخت", className: "bg-amber-50 text-amber-700" },
  paid: { text: "پرداخت‌شده — در صف صدور", className: "bg-emerald-50 text-emerald-700" },
  issuing: { text: "در حال صدور بیمه‌نامه", className: "bg-amber-50 text-amber-700" },
  pendingreview: { text: "نیازمند بررسی کارشناس", className: "bg-amber-50 text-amber-800" },
  issued: { text: "بیمه‌نامه صادر شد", className: "bg-emerald-50 text-emerald-700" },
  cancelled: { text: "لغو‌شده", className: "bg-surface-muted text-ink-muted" },
};

const riyal = new Intl.NumberFormat("fa-IR");

// Form draft persistence (NFR-UX-006): keep the inquiry form recoverable on reload.
const inquiryDraftKey = "babimeh.customer.inquiry.draft";
const inquiryDraftFields = ["plate", "ownerNationalId", "birthDate", "mobile", "postalCode"] as const;
type InquiryDraft = Partial<Record<(typeof inquiryDraftFields)[number], string>>;

function readInquiryDraft(): InquiryDraft {
  try {
    const raw = window.localStorage.getItem(inquiryDraftKey);
    return raw ? (JSON.parse(raw) as InquiryDraft) : {};
  } catch {
    return {};
  }
}

function writeInquiryDraft(form: HTMLFormElement) {
  try {
    const fd = new FormData(form);
    const draft: InquiryDraft = {};
    for (const field of inquiryDraftFields) {
      const value = fd.get(field);
      if (typeof value === "string" && value.trim().length > 0) draft[field] = value;
    }
    window.localStorage.setItem(inquiryDraftKey, JSON.stringify(draft));
  } catch {
    /* storage may be unavailable */
  }
}

function clearInquiryDraft() {
  try {
    window.localStorage.removeItem(inquiryDraftKey);
  } catch {
    /* ignore */
  }
}

const noticeFromUrl = new URLSearchParams(window.location.search).get("notice");

async function api<T>(path: string, init?: RequestInit, token?: string): Promise<T> {
  const headers = new Headers(init?.headers);
  headers.set("Accept", "application/json");
  if (init?.body) headers.set("Content-Type", "application/json");
  if (token) headers.set("Authorization", `Bearer ${token}`);
  const res = await fetch(path, { ...init, headers, credentials: "same-origin" });
  const json = await res.json().catch(() => ({}));
  if (!res.ok) {
    const err = (json as { error?: { code?: string; message?: string } }).error;
    throw new Error(err?.message || "خطا در ارتباط با سرور.");
  }
  return json as T;
}

const stateMeta: Record<ServiceState, { icon: string; className: string; text: string }> = {
  pending: { icon: "fa-regular fa-clock", className: "bg-surface-muted text-ink-muted", text: "در انتظار" },
  running: { icon: "fa-solid fa-circle-notch fa-spin", className: "bg-brand-soft text-brand", text: "در حال بررسی" },
  success: { icon: "fa-solid fa-check", className: "bg-green-50 text-green-700", text: "موفق" },
  failed: { icon: "fa-solid fa-xmark", className: "bg-red-50 text-red-600", text: "ناموفق" },
  unavailable: { icon: "fa-solid fa-plug-circle-xmark", className: "bg-amber-50 text-amber-700", text: "سرویس در دسترس نیست" },
};

const outcomeMeta: Record<DecisionOutcome, { icon: string; className: string; title: string; hint: string }> = {
  approved: {
    icon: "fa-solid fa-circle-check",
    className: "bg-green-50 text-green-700",
    title: "استعلام با موفقیت انجام شد",
    hint: "پرونده آماده دریافت نرخ از شرکت‌های بیمه است.",
  },
  needscorrection: {
    icon: "fa-solid fa-pen-to-square",
    className: "bg-amber-50 text-amber-700",
    title: "نیازمند اصلاح اطلاعات",
    hint: "یکی از اطلاعات فرم نیاز به اصلاح دارد؛ موارد زیر را بررسی کنید.",
  },
  referred: {
    icon: "fa-solid fa-user-clock",
    className: "bg-amber-50 text-amber-700",
    title: "ارجاع به کارشناس",
    hint: "پرونده برای بررسی کارشناس ثبت شد. نتیجه از طریق پیامک اعلام می‌شود.",
  },
  rejected: {
    icon: "fa-solid fa-circle-xmark",
    className: "bg-red-50 text-red-600",
    title: "استعلام رد شد",
    hint: "ادامه فرایند با اطلاعات فعلی ممکن نیست.",
  },
  pendingprovider: {
    icon: "fa-solid fa-cloud-arrow-down",
    className: "bg-amber-50 text-amber-700",
    title: "سرویس استعلام موقتاً در دسترس نیست",
    hint: "اطلاعات شما ذخیره شده است. چند دقیقه بعد دوباره تلاش کنید؛ نیازی به ورود مجدد نیست.",
  },
};

function Notice() {
  if (noticeFromUrl !== "broker_not_found") return null;
  return (
    <div role="status" className="mb-6 flex items-start gap-3 rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-800">
      <i className="fa-solid fa-circle-info mt-0.5" aria-hidden="true" />
      <p>کارگزاری انتخاب‌شده پیدا نشد؛ به پنل پیش‌فرض هدایت شدید. می‌توانید ادامه دهید.</p>
    </div>
  );
}

export default function App() {
  const branding = useTenantBranding(import.meta.env.VITE_TENANT_CODE);
  const tenantCode = branding.code !== "babimeh" ? branding.code : (import.meta.env.VITE_TENANT_CODE || branding.code);
  const [auth, setAuth] = useState<AuthState>(null);
  const [step, setStep] = useState<Step>("loading");
  const [phone, setPhone] = useState("");
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [inquiry, setInquiry] = useState<Inquiry | null>(null);
  const [quotes, setQuotes] = useState<QuoteSet | null>(null);
  const [bodyQuotes, setBodyQuotes] = useState<QuoteSet | null>(null);
  const [includeBody, setIncludeBody] = useState(false);
  const [bodyBusy, setBodyBusy] = useState(false);
  const [quotesBusy, setQuotesBusy] = useState(false);
  const [expandedQuote, setExpandedQuote] = useState<string | null>(null);
  const [quoteSort, setQuoteSort] = useState<"price_asc" | "price_desc" | "company" | "discount_desc">("price_asc");
  const [companyFilter, setCompanyFilter] = useState("all");
  const [order, setOrder] = useState<Order | null>(null);
  const [payment, setPayment] = useState<PaymentStart | null>(null);
  const [payBusy, setPayBusy] = useState(false);
  const [idempotencyKey, setIdempotencyKey] = useState("");
  const [resumeNo, setResumeNo] = useState("");
  const [resumeBusy, setResumeBusy] = useState(false);
  const [resumeMessage, setResumeMessage] = useState<string | null>(null);
  const [inquiryDraft, setInquiryDraft] = useState<InquiryDraft>(() => readInquiryDraft());

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const r = await api<{ data: { accessToken: string; user: AuthUser } }>("/api/v1/auth/refresh", { method: "POST" });
        if (!cancelled) { setAuth(r.data); setStep("inquiry"); }
      } catch {
        if (!cancelled) setStep("phone");
      }
    })();
    return () => { cancelled = true; };
  }, []);

  const pollInquiry = useCallback(async (id: string, token: string) => {
    const r = await api<{ data: Inquiry }>(`/api/v1/inquiries/${id}`, undefined, token);
    return r.data;
  }, []);

  useEffect(() => {
    if (step !== "progress" || !auth || !inquiry || inquiry.status === "completed") return;

    let cancelled = false;
    let timer: number | undefined;

    const tick = async () => {
      try {
        const next = await pollInquiry(inquiry.id, auth.accessToken);
        if (cancelled) return;
        setInquiry(next);
        if (next.status === "running") {
          timer = window.setTimeout(tick, 700);
        }
      } catch (err) {
        if (!cancelled) setError(err instanceof Error ? err.message : "خطا در دریافت وضعیت استعلام.");
      }
    };

    timer = window.setTimeout(tick, 500);
    return () => { cancelled = true; if (timer) window.clearTimeout(timer); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [step, auth, inquiry?.id, inquiry?.status, pollInquiry]);

  async function requestOtp(e: FormEvent) {
    e.preventDefault();
    setError(null); setBusy(true);
    try {
      await api("/api/v1/auth/otp/request", { method: "POST", body: JSON.stringify({ tenantCode, phoneNumber: phone }) });
      setStep("code");
    } catch (err) { setError(err instanceof Error ? err.message : "خطا"); }
    finally { setBusy(false); }
  }

  async function verifyOtp(e: FormEvent) {
    e.preventDefault();
    setError(null); setBusy(true);
    try {
      const r = await api<{ data: { accessToken: string; user: AuthUser } }>("/api/v1/auth/otp/verify", {
        method: "POST", body: JSON.stringify({ tenantCode, phoneNumber: phone, code }),
      });
      setAuth(r.data); setStep("inquiry");
    } catch (err) { setError(err instanceof Error ? err.message : "خطا"); }
    finally { setBusy(false); }
  }

  async function submitInquiry(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!auth) return;
    setError(null); setBusy(true);
    const fd = new FormData(e.currentTarget);
    try {
      const r = await api<{ data: Inquiry }>("/api/v1/inquiries", {
        method: "POST",
        body: JSON.stringify({
          plate: fd.get("plate"), ownerNationalId: fd.get("ownerNationalId"),
          birthDate: fd.get("birthDate"), mobile: fd.get("mobile"), postalCode: fd.get("postalCode"),
        }),
      }, auth.accessToken);
      setInquiry(r.data);
      setQuotes(null);
      setBodyQuotes(null);
      setIncludeBody(false);
      setExpandedQuote(null);
      setOrder(null);
      setPayment(null);
      clearInquiryDraft();
      setInquiryDraft({});
      setStep("progress");
    } catch (err) { setError(err instanceof Error ? err.message : "خطا"); }
    finally { setBusy(false); }
  }

  async function resumeCase(e: FormEvent) {
    e.preventDefault();
    if (!auth) return;
    setError(null); setResumeBusy(true); setResumeMessage(null);
    try {
      const r = await api<{ data: Order }>(
        `/api/v1/me/cases/${resumeNo.trim()}`,
        { method: "GET" },
        auth.accessToken);
      setOrder(r.data);
      setPayment(null);
      setIdempotencyKey(crypto.randomUUID());
      setResumeMessage(`پرونده #${r.data.orderNo} بازیابی شد.`);
    } catch (err) {
      setError(err instanceof Error ? err.message : "بازیابی پرونده ممکن نشد.");
    } finally {
      setResumeBusy(false);
    }
  }

  async function logout() {
    try { await api("/api/v1/auth/logout", { method: "POST" }); } catch { /* ignore */ }
    setAuth(null); setCode(""); setInquiry(null); setQuotes(null); setBodyQuotes(null);
    setIncludeBody(false); setExpandedQuote(null);
    setOrder(null); setPayment(null); setStep("phone");
  }

  async function loadQuotes() {
    if (!auth || !inquiry) return;
    setError(null); setQuotesBusy(true);
    try {
      const r = await api<{ data: QuoteSet }>(`/api/v1/inquiries/${inquiry.id}/quotes`, { method: "POST" }, auth.accessToken);
      setQuotes(r.data);
      setExpandedQuote(r.data.quotes[0]?.id ?? null);
    } catch (err) {
      setError(err instanceof Error ? err.message : "دریافت نرخ شرکت‌ها ممکن نشد.");
    } finally {
      setQuotesBusy(false);
    }
  }

  async function loadBodyQuotes() {
    if (!auth || !inquiry) return;
    setError(null); setBodyBusy(true);
    try {
      const r = await api<{ data: QuoteSet }>(
        `/api/v1/inquiries/${inquiry.id}/quotes?product=body`,
        { method: "POST" },
        auth.accessToken);
      setBodyQuotes(r.data);
      setIncludeBody(true);
    } catch (err) {
      setError(err instanceof Error ? err.message : "دریافت نرخ بیمه بدنه ممکن نشد.");
    } finally {
      setBodyBusy(false);
    }
  }

  function bodyQuoteFor(companyCode: string) {
    return bodyQuotes?.quotes.find((quote) => quote.companyCode === companyCode) ?? null;
  }

  async function acceptQuote(quote: Quote) {
    if (!auth) return;
    const bodyQuote = includeBody ? bodyQuoteFor(quote.companyCode) : null;
    if (includeBody && !bodyQuote) {
      setError("برای شرکت انتخاب‌شده نرخ بدنه موجود نیست؛ شرکت دیگری را انتخاب کنید.");
      return;
    }

    setError(null); setPayBusy(true);
    try {
      const query = bodyQuote ? `?additionalQuoteId=${bodyQuote.id}` : "";
      const r = await api<{ data: Order }>(`/api/v1/quotes/${quote.id}/accept${query}`, { method: "POST" }, auth.accessToken);
      setOrder(r.data);
      setPayment(null);
      setIdempotencyKey(crypto.randomUUID());
    } catch (err) {
      setError(err instanceof Error ? err.message : "ثبت سفارش ممکن نشد.");
    } finally {
      setPayBusy(false);
    }
  }

  async function startPayment() {
    if (!auth || !order) return;
    setError(null); setPayBusy(true);
    try {
      const r = await api<{ data: PaymentStart }>(
        `/api/v1/orders/${order.id}/payments`,
        { method: "POST", headers: { "Idempotency-Key": idempotencyKey || crypto.randomUUID() } },
        auth.accessToken);
      setPayment(r.data);
      //:.
      if (r.data.gateway !== "mock") {
        window.location.assign(r.data.redirectUrl);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : "اتصال به درگاه پرداخت ممکن نشد.");
    } finally {
      setPayBusy(false);
    }
  }

  // callback.
  async function simulatePayment() {
    if (!auth || !order || !payment) return;
    setError(null); setPayBusy(true);
    try {
      await api<{ data: { status: string } }>("/api/v1/payments/callback/mock", {
        method: "POST",
        body: JSON.stringify({ authority: payment.authority, status: "OK" }),
      });
      const r = await api<{ data: Order }>(`/api/v1/me/orders/${order.id}`, { method: "GET" }, auth.accessToken);
      setOrder(r.data);
    } catch (err) {
      setError(err instanceof Error ? err.message : "تأیید پرداخت ممکن نشد.");
    } finally {
      setPayBusy(false);
    }
  }

  const finished = inquiry?.status === "completed";
  const outcome = inquiry?.decision ? outcomeMeta[inquiry.decision.outcome] : null;
  const visibleQuotes = quotes
    ? quotes.quotes
        .filter((quote) => companyFilter === "all" || quote.companyCode === companyFilter)
        .slice()
        .sort((left, right) => {
          if (quoteSort === "price_desc") return right.totalAmount - left.totalAmount;
          if (quoteSort === "company") return left.companyName.localeCompare(right.companyName, "fa");
          if (quoteSort === "discount_desc") return right.discountPercent - left.discountPercent;
          return left.totalAmount - right.totalAmount;
        })
    : [];

  return (
    <div className="flex min-h-screen flex-col bg-surface-muted">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:start-2 focus:top-2 focus:z-50 focus:rounded-lg focus:bg-brand focus:px-3 focus:py-1.5 focus:text-sm focus:font-bold focus:text-white">
        پرش به محتوای اصلی
      </a>
      <header className="border-b border-line bg-surface">
        <div className="mx-auto flex h-16 w-full max-w-6xl items-center justify-between gap-4 px-4 sm:px-6">
          <div className="flex items-center gap-2.5">
            {branding.logoUrl ? (
              <img src={branding.logoUrl} alt={branding.displayName} className="h-9 w-9 rounded-xl object-contain" />
            ) : (
              <span className="grid size-9 place-items-center rounded-xl bg-brand text-white shadow-card">
                <i className="fa-solid fa-shield-halved" aria-hidden="true" />
              </span>
            )}
            <div>
              <p className="text-sm font-bold leading-5">{branding.displayName}</p>
              <p className="text-[11px] text-ink-muted">پنل مشتری بابیمه</p>
            </div>
          </div>
          <div className="flex items-center gap-3 text-xs">
            {auth ? (
              <>
                <span className="hidden text-ink-muted sm:inline" dir="ltr">{auth.user.phoneNumber}</span>
                <button type="button" onClick={logout} className="text-ink-muted transition hover:text-brand">خروج</button>
              </>
            ) : (
              <span className="inline-flex items-center gap-1.5 rounded-full bg-brand-soft px-2.5 py-1 font-semibold text-brand">
                <i className="fa-solid fa-mobile-screen text-[10px]" aria-hidden="true" /> ورود با موبایل
              </span>
            )}
          </div>
        </div>
      </header>

      <main id="main" className="mx-auto w-full max-w-6xl flex-1 px-4 py-8 sm:px-6 sm:py-12" tabIndex={-1}>
        <Notice />
        <div className="grid gap-6 lg:grid-cols-[1.25fr_0.75fr]">
          <section className="rounded-3xl border border-line bg-surface p-6 shadow-card sm:p-8">
            {step === "loading" && <p className="text-sm text-ink-muted">در حال بررسی نشست...</p>}

            {step === "phone" && (
              <form className="space-y-5" onSubmit={requestOtp}>
                <div>
                  <p className="text-xs font-semibold text-brand">ورود / ثبت‌نام مشتری</p>
                  <h1 className="mt-2 text-2xl font-bold">شماره موبایل خود را وارد کنید</h1>
                  <p className="mt-2 text-sm text-ink-muted">کد تأیید ۵ رقمی برای شما پیامک می‌شود.</p>
                </div>
                <div>
                  <label htmlFor="phone" className="mb-2 block text-sm font-semibold">شماره موبایل</label>
                  <input id="phone" required inputMode="numeric" pattern="09[0-9]{9}" maxLength={11} dir="ltr"
                    value={phone} onChange={(e) => setPhone(e.target.value)}
                    placeholder="0912xxxxxxx"
                    className="numeric w-full rounded-xl border border-line px-4 py-3 text-left text-sm outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft" />
                </div>
                {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
                <button disabled={busy} type="submit" className="w-full rounded-xl bg-brand px-5 py-3.5 text-sm font-bold text-white disabled:opacity-60">
                  {busy ? "در حال ارسال..." : "دریافت کد تأیید"}
                </button>
              </form>
            )}

            {step === "code" && (
              <form className="space-y-5" onSubmit={verifyOtp}>
                <div>
                  <p className="text-xs font-semibold text-brand">تأیید شماره موبایل</p>
                  <h1 className="mt-2 text-2xl font-bold">کد تأیید را وارد کنید</h1>
                  <p className="mt-2 text-sm text-ink-muted">کد ۵ رقمی به <span dir="ltr">{phone}</span> ارسال شد.</p>
                </div>
                <div>
                  <label htmlFor="code" className="mb-2 block text-sm font-semibold">کد تأیید</label>
                  <input id="code" required inputMode="numeric" pattern="[0-9]{5}" maxLength={5} dir="ltr"
                    value={code} onChange={(e) => setCode(e.target.value)}
                    className="numeric w-full rounded-xl border border-line px-4 py-3 text-left text-sm tracking-[0.3em] outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft" />
                </div>
                {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
                <button disabled={busy} type="submit" className="w-full rounded-xl bg-brand px-5 py-3.5 text-sm font-bold text-white disabled:opacity-60">
                  {busy ? "در حال بررسی..." : "تأیید و ادامه"}
                </button>
                <button type="button" onClick={() => { setStep("phone"); setCode(""); setError(null); }} className="w-full text-sm text-ink-muted hover:text-brand">
                  تغییر شماره موبایل
                </button>
              </form>
            )}

            {step === "inquiry" && (
              <>
              <form className="space-y-5" onSubmit={submitInquiry} onInput={(e) => writeInquiryDraft(e.currentTarget)}>
                <div>
                  <p className="text-xs font-semibold text-brand">فرم استعلام بیمه شخص ثالث</p>
                  <h1 className="mt-2 text-2xl font-bold">اطلاعات خودرو و مالک</h1>
                  <p className="mt-2 text-sm text-ink-muted">پس از ثبت، سه سرویس استعلام (هویت مالک، کدپستی و سابقه بیمه) هم‌زمان اجرا می‌شوند.</p>
                </div>
                <div className="grid gap-4 sm:grid-cols-2">
                  <Field id="plate" label="پلاک خودرو" placeholder="۱۲ب۳۴۵-۶۷" dir="ltr" required defaultValue={inquiryDraft.plate} />
                  <Field id="ownerNationalId" label="کد ملی مالک" placeholder="۱۰ رقم" dir="ltr" inputMode="numeric" pattern="[0-9]{10}" maxLength={10} required defaultValue={inquiryDraft.ownerNationalId} />
                  <Field id="birthDate" label="تاریخ تولد (میلادی)" type="date" dir="ltr" required defaultValue={inquiryDraft.birthDate} />
                  <Field id="mobile" label="موبایل مالک" placeholder="0912xxxxxxx" dir="ltr" inputMode="numeric" pattern="09[0-9]{9}" maxLength={11} defaultValue={inquiryDraft.mobile ?? auth?.user.phoneNumber} required />
                  <Field id="postalCode" label="کد پستی" placeholder="۱۰ رقم" dir="ltr" inputMode="numeric" pattern="[0-9]{10}" maxLength={10} required className="sm:col-span-2" defaultValue={inquiryDraft.postalCode} />
                </div>
                {error && <p role="alert" className="text-sm text-red-600">{error}</p>}
                <button disabled={busy} type="submit" className="w-full rounded-xl bg-brand px-5 py-3.5 text-sm font-bold text-white disabled:opacity-60">
                  {busy ? "در حال ثبت..." : "شروع استعلام"}
                </button>
              </form>

              <div className="mt-6 border-t border-line pt-5">
                {!order && (
                  <form onSubmit={resumeCase} className="space-y-3" data-resume-case>
                    <div>
                      <p className="text-sm font-semibold">ادامه پرونده نیمه‌کاره</p>
                      <p className="mt-1 text-xs leading-6 text-ink-muted">
                        شماره سفارش خود را وارد کنید؛ پرونده‌های دارای پرداخت ناتمام تا ۷۲ ساعت قابل بازیابی هستند.
                      </p>
                    </div>
                    <div className="flex gap-2">
                      <input
                        required
                        inputMode="numeric"
                        pattern="[0-9]+"
                        value={resumeNo}
                        onChange={(event) => setResumeNo(event.target.value)}
                        placeholder="مثلاً 1024"
                        aria-label="شماره سفارش"
                        dir="ltr"
                        className="numeric min-w-0 flex-1 rounded-xl border border-line bg-surface px-4 py-2.5 text-left text-sm outline-none focus:border-brand focus:ring-4 focus:ring-brand-soft"
                      />
                      <button disabled={resumeBusy} type="submit" className="rounded-xl border border-brand px-4 py-2.5 text-xs font-bold text-brand disabled:opacity-60">
                        {resumeBusy ? "در حال بازیابی..." : "بازیابی"}
                      </button>
                    </div>
                  </form>
                )}

                {order && resumeMessage && (
                  <div className="space-y-3 rounded-2xl border border-line bg-surface-muted px-4 py-4" data-resumed-order>
                    <div className="flex flex-wrap items-center justify-between gap-2">
                      <p className="text-sm font-bold">
                        سفارش <span className="numeric" dir="ltr">{order.orderNo}</span> — {order.companyName}
                      </p>
                      <span className={`rounded-full px-3 py-1 text-[11px] font-semibold ${(orderStatuses[order.status] ?? orderStatuses.draft).className}`}>
                        {(orderStatuses[order.status] ?? orderStatuses.draft).text}
                      </span>
                    </div>
                    <p className="text-xs text-ink-muted">{resumeMessage}</p>
                    <p className="flex justify-between text-xs text-ink-muted">
                      <span>مبلغ سفارش</span>
                      <span className="numeric font-bold text-ink" dir="ltr">{riyal.format(order.totalAmount)}</span>
                    </p>
                    {order.policy && (
                      <a href={order.policy.documentUrl} target="_blank" rel="noreferrer" className="inline-flex items-center gap-2 rounded-xl bg-brand px-4 py-2 text-[11px] font-bold text-white">
                        <i className="fa-solid fa-file-arrow-down" aria-hidden="true" />
                        دانلود بیمه‌نامه
                      </a>
                    )}
                    {order.status === "pendingpayment" && (
                      <div className="space-y-2">
                        <p className="text-[11px] text-ink-muted">
                          {order.paymentDeadline
                            ? `مهلت پرداخت تا ${new Date(order.paymentDeadline).toLocaleTimeString("fa-IR", { hour: "2-digit", minute: "2-digit" })}`
                            : "پرداخت این سفارش تکمیل نشده است."}
                        </p>
                        <button type="button" onClick={startPayment} disabled={payBusy} className="w-full rounded-xl bg-brand px-4 py-2.5 text-xs font-bold text-white disabled:opacity-60">
                          {payBusy ? "در حال اتصال به درگاه..." : "پرداخت آنلاین"}
                        </button>
                        {payment && (
                          <button type="button" onClick={simulatePayment} disabled={payBusy} className="w-full rounded-xl border border-brand px-3 py-2 text-[11px] font-bold text-brand disabled:opacity-60">
                            شبیه‌سازی پرداخت موفق (محیط آزمایشی)
                          </button>
                        )}
                      </div>
                    )}
                    <button type="button" onClick={() => { setOrder(null); setPayment(null); setResumeMessage(null); setResumeNo(""); }} className="text-[11px] text-ink-muted hover:text-brand">
                      بستن پرونده بازیابی‌شده
                    </button>
                  </div>
                )}
              </div>
              </>
            )}

            {step === "progress" && inquiry && (
              <div className="space-y-5">
                <div>
                  <p className="text-xs font-semibold text-brand">
                    {finished ? "استعلام تکمیل شد" : "استعلام در جریان است"}
                  </p>
                  <h1 className="mt-2 text-2xl font-bold">
                    {finished ? "نتیجه استعلام" : "در حال بررسی اطلاعات شما"}
                  </h1>
                  <p className="mt-2 text-sm text-ink-muted" dir="ltr">
                    #{inquiry.id.slice(0, 8)}
                  </p>
                </div>

                <ul aria-live="polite" className="space-y-3">
                  {inquiry.services.map((service) => {
                    const meta = stateMeta[service.state] ?? stateMeta.pending;
                    return (
                      <li key={service.kind} className="flex items-start gap-3 rounded-2xl border border-line px-4 py-3">
                        <span className={`mt-0.5 grid size-8 shrink-0 place-items-center rounded-xl ${meta.className}`}>
                          <i className={`${meta.icon} text-xs`} aria-hidden="true" />
                        </span>
                        <div className="min-w-0 flex-1">
                          <div className="flex items-center justify-between gap-2">
                            <p className="text-sm font-semibold">{service.label}</p>
                            <span className="shrink-0 text-[11px] text-ink-muted">{meta.text}</span>
                          </div>
                          {service.error && <p className="mt-1 text-xs text-red-600">{service.error}</p>}
                          {service.state === "success" && service.durationMs > 0 && (
                            <p className="mt-1 text-[11px] text-ink-muted" dir="ltr">{service.durationMs} ms</p>
                          )}
                        </div>
                      </li>
                    );
                  })}
                </ul>

                {finished && inquiry.decision && outcome && (
                  <div className="space-y-3">
                    <div className={`flex items-start gap-3 rounded-2xl px-4 py-3 ${outcome.className}`}>
                      <i className={`${outcome.icon} mt-0.5 text-base`} aria-hidden="true" />
                      <div>
                        <p className="text-sm font-bold">{outcome.title}</p>
                        <p className="mt-1 text-xs leading-6">{outcome.hint}</p>
                      </div>
                    </div>
                    {inquiry.decision.reasons.length > 0 && (
                      <ul className="space-y-2 text-xs leading-6 text-ink-muted">
                        {inquiry.decision.reasons.map((reason) => (
                          <li key={reason.code} className="flex gap-2">
                            <i className="fa-solid fa-angle-left mt-1.5 text-[9px]" aria-hidden="true" />
                            <span>{reason.message}</span>
                          </li>
                        ))}
                      </ul>
                    )}
                    {inquiry.decision.canContinueToQuotes && (
                      <div className="space-y-3">
                        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-line bg-surface-muted px-4 py-3">
                          <p className="text-xs leading-6 text-ink-muted">
                            تخفیف عدم خسارت: <strong className="text-ink">{inquiry.decision.noClaimDiscountPercent}٪</strong>
                          </p>
                          <div className="flex flex-wrap gap-2">
                            <button
                              type="button"
                              onClick={loadQuotes}
                              disabled={quotesBusy}
                              className="rounded-xl bg-brand px-4 py-2 text-xs font-bold text-white disabled:opacity-60"
                            >
                              {quotesBusy ? "در حال دریافت نرخ..." : quotes ? "به‌روزرسانی نرخ‌ها" : "دریافت نرخ شرکت‌ها"}
                            </button>
                            <button
                              type="button"
                              onClick={loadBodyQuotes}
                              disabled={bodyBusy}
                              className="rounded-xl border border-brand px-4 py-2 text-xs font-bold text-brand disabled:opacity-60"
                            >
                              {bodyBusy ? "در حال دریافت نرخ بدنه..." : bodyQuotes ? "به‌روزرسانی نرخ بدنه" : "افزودن بیمه بدنه"}
                            </button>
                          </div>
                        </div>

                        {quotes && (
                          <div className="space-y-3">
                            <p
                              role="status"
                              className={`rounded-xl px-4 py-2.5 text-[11px] leading-6 ${quotes.expired
                                ? "border border-amber-200 bg-amber-50 text-amber-800"
                                : "border border-line bg-surface text-ink-muted"}`}
                            >
                              {quotes.expired
                                ? "این نرخ‌ها منقضی شده‌اند؛ برای ادامه، نرخ‌ها را دوباره دریافت کنید."
                                : `اعتبار نرخ‌ها تا ${new Date(quotes.expiresAt).toLocaleTimeString("fa-IR", { hour: "2-digit", minute: "2-digit" })}`}
                            </p>
                            <div className="flex flex-wrap items-center gap-2 rounded-xl border border-line bg-surface px-3 py-2 text-[11px] text-ink-muted">
                              <label htmlFor="quoteSort" className="font-medium">ترتیب</label>
                              <select
                                id="quoteSort"
                                value={quoteSort}
                                onChange={(event) => setQuoteSort(event.target.value as typeof quoteSort)}
                                className="rounded-lg border border-line bg-surface px-2 py-1.5 outline-none focus:border-brand"
                              >
                                <option value="price_asc">ارزان‌ترین</option>
                                <option value="price_desc">گران‌ترین</option>
                                <option value="company">نام شرکت</option>
                                <option value="discount_desc">بیشترین تخفیف</option>
                              </select>
                              <label htmlFor="companyFilter" className="ms-2 font-medium">شرکت</label>
                              <select
                                id="companyFilter"
                                value={companyFilter}
                                onChange={(event) => setCompanyFilter(event.target.value)}
                                className="rounded-lg border border-line bg-surface px-2 py-1.5 outline-none focus:border-brand"
                              >
                                <option value="all">همه شرکت‌ها</option>
                                {quotes.quotes.map((quote) => (
                                  <option key={quote.companyCode} value={quote.companyCode}>{quote.companyName}</option>
                                ))}
                              </select>
                            </div>
                            {bodyQuotes && (
                              <label className="flex items-start gap-2 rounded-xl border border-line bg-surface px-3 py-2.5 text-[11px] leading-6 text-ink-muted">
                                <input
                                  type="checkbox"
                                  checked={includeBody}
                                  onChange={(event) => setIncludeBody(event.target.checked)}
                                  className="mt-1 size-4 rounded border-line"
                                />
                                <span>
                                  پرداخت هم‌زمان شخص ثالث و بدنه؛ نرخ بدنه هم‌شرکت با نرخ انتخاب‌شده به مبلغ سفارش اضافه می‌شود.
                                </span>
                              </label>
                            )}
                            <ul className="space-y-2">
                              {visibleQuotes.map((quote) => (
                                <li key={quote.id} className="overflow-hidden rounded-2xl border border-line">
                                  <button
                                    type="button"
                                    onClick={() => setExpandedQuote(expandedQuote === quote.id ? null : quote.id)}
                                    className="flex w-full items-center justify-between gap-3 px-4 py-3 text-right transition hover:bg-surface-muted"
                                    aria-expanded={expandedQuote === quote.id}
                                  >
                                    <span className="block">
                                      <span className="block text-sm font-semibold">{quote.companyName}</span>
                                      <span className="mt-1 block text-[11px] text-ink-muted">
                                        {quote.discountPercent}٪ تخفیف عدم خسارت
                                      </span>
                                    </span>
                                    <span className="block text-left">
                                      <span className="numeric block text-sm font-bold" dir="ltr">{riyal.format(quote.totalAmount)}</span>
                                      <span className="block text-[10px] text-ink-muted">ریال</span>
                                    </span>
                                  </button>
                                  {expandedQuote === quote.id && (
                                    <div className="space-y-1.5 border-t border-line bg-surface px-4 py-3 text-[11px] text-ink-muted">
                                      <AmountRow label="حق بیمه پایه" value={quote.breakdown.premiumBase} />
                                      <AmountRow label="تخفیف عدم خسارت" value={-quote.breakdown.discountAmount} />
                                      {quote.breakdown.penaltyAmount > 0 && (
                                        <AmountRow label="جریمه خسارت" value={quote.breakdown.penaltyAmount} />
                                      )}
                                      {quote.breakdown.extrasAmount > 0 && (
                                        <AmountRow label="پوشش‌های اضافی" value={quote.breakdown.extrasAmount} />
                                      )}
                                      {quote.breakdown.leviesAmount > 0 && (
                                        <AmountRow label="عوارض قانونی" value={quote.breakdown.leviesAmount} />
                                      )}
                                      {quote.breakdown.roundingAdjustment !== 0 && (
                                        <AmountRow label="تعدیل گرد کردن" value={quote.breakdown.roundingAdjustment} />
                                      )}
                                      {includeBody && bodyQuoteFor(quote.companyCode) && (
                                        <AmountRow
                                          label="بیمه بدنه (پرداخت هم‌زمان)"
                                          value={bodyQuoteFor(quote.companyCode)!.totalAmount}
                                        />
                                      )}
                                      <div className="flex justify-between border-t border-line pt-1.5 font-bold text-ink">
                                        <span>مبلغ قابل پرداخت</span>
                                        <span className="numeric" dir="ltr">
                                          {riyal.format(quote.totalAmount + (includeBody ? (bodyQuoteFor(quote.companyCode)?.totalAmount ?? 0) : 0))}
                                        </span>
                                      </div>
                                      {quote.payable && !quotes.expired && !order && (
                                        <button
                                          type="button"
                                          onClick={() => acceptQuote(quote)}
                                          disabled={payBusy}
                                          className="mt-2 w-full rounded-xl bg-brand px-4 py-2 text-xs font-bold text-white disabled:opacity-60"
                                        >
                                          {payBusy
                                            ? "در حال ثبت سفارش..."
                                            : includeBody && bodyQuoteFor(quote.companyCode)
                                              ? "انتخاب شخص ثالث و بدنه و ادامه"
                                              : "انتخاب این نرخ و ادامه"}
                                        </button>
                                      )}
                                      {includeBody && !bodyQuoteFor(quote.companyCode) && (
                                        <p className="mt-2 rounded-lg bg-amber-50 px-3 py-2 text-[11px] text-amber-800">
                                          این شرکت نرخ بدنه ارائه نکرده است؛ برای پرداخت هم‌زمان شرکت دیگری را انتخاب کنید.
                                        </p>
                                      )}
                                    </div>
                                  )}
                                </li>
                              ))}
                            </ul>
                            {visibleQuotes.length === 0 && (
                              <p className="rounded-xl border border-line bg-surface px-4 py-3 text-[11px] text-ink-muted">
                                برای این فیلتر نرخی وجود ندارد؛ فیلتر شرکت را تغییر دهید.
                              </p>
                            )}
                            {quotes.excluded.length > 0 && (
                              <ul className="space-y-1 text-[11px] leading-6 text-ink-muted">
                                {quotes.excluded.map((item) => (
                                  <li key={item.companyCode} className="flex gap-2">
                                    <i className="fa-solid fa-circle-info mt-1.5 text-[9px]" aria-hidden="true" />
                                    <span>{item.companyName}: {item.reason}</span>
                                  </li>
                                ))}
                              </ul>
                            )}
                          </div>
                        )}

                        {order && (
                          <div className="space-y-3 rounded-2xl border border-line px-4 py-4">
                            <div className="flex flex-wrap items-center justify-between gap-2">
                              <p className="text-sm font-bold">
                                سفارش <span className="numeric" dir="ltr">{order.orderNo}</span> — {order.companyName}
                              </p>
                              <span className={`rounded-full px-3 py-1 text-[11px] font-semibold ${(orderStatuses[order.status] ?? orderStatuses.draft).className}`}>
                                {(orderStatuses[order.status] ?? orderStatuses.draft).text}
                              </span>
                            </div>

                            <div className="flex justify-between text-xs text-ink-muted">
                              <span>مبلغ سفارش</span>
                              <span className="numeric font-bold text-ink" dir="ltr">{riyal.format(order.totalAmount)}</span>
                            </div>

                            {order.status === "pendingpayment" && (
                              <p className="text-[11px] leading-6 text-ink-muted">
                                {order.paymentDeadline
                                  ? `مهلت پرداخت تا ${new Date(order.paymentDeadline).toLocaleTimeString("fa-IR", { hour: "2-digit", minute: "2-digit" })}`
                                  : null}
                              </p>
                            )}

                            {order.status === "paid" && (
                              <p role="status" className="rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-[11px] leading-6 text-emerald-800">
                                پرداخت تأیید شد؛ بیمه‌نامه در حال صدور است.
                              </p>
                            )}

                            {order.status === "pendingreview" && (
                              <p role="status" className="rounded-xl border border-amber-200 bg-amber-50 px-4 py-3 text-[11px] leading-6 text-amber-800">
                                پرداخت شما ثبت شد. پرونده برای بررسی کارشناس ارجاع شده و نتیجه پیامک می‌شود.
                              </p>
                            )}

                            {order.policy && (
                              <div className="space-y-2 rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-[11px] leading-6 text-emerald-900">
                                <p>
                                  بیمه‌نامه <strong className="numeric" dir="ltr">{order.policy.policyNumber}</strong> صادر شد.
                                </p>
                                {order.policy.vehiclePlate && (
                                  <p>
                                    پلاک خودرو:{" "}
                                    <strong>{order.policy.vehiclePlateDisplay ?? order.policy.vehiclePlate}</strong>
                                  </p>
                                )}
                                <p>
                                  اعتبار از {new Date(order.policy.startsAt).toLocaleDateString("fa-IR")} تا{" "}
                                  {new Date(order.policy.endsAt).toLocaleDateString("fa-IR")}
                                </p>
                                <a
                                  href={order.policy.documentUrl}
                                  target="_blank"
                                  rel="noreferrer"
                                  className="inline-flex items-center gap-2 rounded-xl bg-brand px-4 py-2 text-[11px] font-bold text-white"
                                >
                                  <i className="fa-solid fa-file-arrow-down" aria-hidden="true" />
                                  دانلود بیمه‌نامه
                                </a>
                              </div>
                            )}

                            {order.status === "pendingpayment" && (
                              <div className="space-y-2">
                                <button
                                  type="button"
                                  onClick={startPayment}
                                  disabled={payBusy}
                                  className="w-full rounded-xl bg-brand px-4 py-2.5 text-xs font-bold text-white disabled:opacity-60"
                                >
                                  {payBusy ? "در حال اتصال به درگاه..." : "پرداخت آنلاین"}
                                </button>
                                {payment && (
                                  <div className="space-y-2 rounded-xl border border-dashed border-line bg-surface px-3 py-3 text-[11px] leading-6 text-ink-muted">
                                    <p>
                                      درگاه آزمایشی: کد پیگیری <span className="numeric" dir="ltr">{payment.authority}</span>
                                    </p>
                                    <button
                                      type="button"
                                      onClick={simulatePayment}
                                      disabled={payBusy}
                                      className="w-full rounded-xl border border-brand px-3 py-2 text-[11px] font-bold text-brand disabled:opacity-60"
                                    >
                                      شبیه‌سازی پرداخت موفق (محیط آزمایشی)
                                    </button>
                                  </div>
                                )}
                              </div>
                            )}
                          </div>
                        )}
                      </div>
                    )}
                  </div>
                )}

                {!finished && error && <p role="alert" className="text-sm text-red-600">{error}</p>}

                {finished && (
                  <button
                    type="button"
                    onClick={() => { setInquiry(null); setError(null); setStep("inquiry"); }}
                    className="rounded-xl border border-line px-4 py-2.5 text-sm font-medium text-ink-muted hover:text-brand"
                  >
                    استعلام جدید
                  </button>
                )}
              </div>
            )}
          </section>

          <aside className="space-y-4">
            <div className="rounded-2xl border border-line bg-surface p-5">
              <h2 className="text-sm font-bold">مراحل استعلام</h2>
              <ul className="mt-4 space-y-3 text-xs leading-6 text-ink-muted">
                <li className="flex gap-2"><i className="fa-solid fa-check mt-1 text-brand" aria-hidden="true" />ورود مشتری با OTP موبایل</li>
                <li className="flex gap-2"><i className="fa-solid fa-check mt-1 text-brand" aria-hidden="true" />اجرای هم‌زمان سه سرویس استعلام</li>
                <li className="flex gap-2"><i className={`fa-solid mt-1 ${quotes ? "fa-check text-brand" : "fa-clock text-ink-muted"}`} aria-hidden="true" />دریافت و مقایسه نرخ شرکت‌ها</li>
              </ul>
            </div>
            {branding.supportPhone ? (
              <div className="rounded-2xl border border-line bg-surface p-5 text-xs text-ink-muted">
                <p className="font-semibold text-ink">پشتیبانی</p>
                <a href={`tel:${branding.supportPhone.replace(/[^\d+]/g, "")}`} dir="ltr" className="mt-2 inline-block text-brand">{branding.supportPhone}</a>
              </div>
            ) : null}
          </aside>
        </div>

        {auth && (step === "inquiry" || step === "progress") ? (
          <DiscountTransfer token={auth.accessToken} />
        ) : null}
      </main>

      <footer className="border-t border-line bg-surface">
        <div className="mx-auto flex w-full max-w-6xl flex-col gap-2 px-4 py-4 text-[11px] text-ink-muted sm:flex-row sm:items-center sm:justify-between sm:px-6">
          <p>© ۱۴۰۵ بابیمه — پنل مشتری</p>
          <nav aria-label="پیوندهای عمومی" className="flex flex-wrap items-center gap-x-4 gap-y-2">
            <a href="/about" className="transition hover:text-brand">درباره بابیمه</a>
            <a href="/terms" className="transition hover:text-brand">شرایط استفاده</a>
            <a href="/privacy" className="transition hover:text-brand">حریم خصوصی</a>
            <a href="/" className="transition hover:text-brand">بازگشت به سایت بابیمه</a>
          </nav>
        </div>
      </footer>
    </div>
  );
}

function AmountRow({ label, value }: { label: string; value: number }) {
  return (
    <div className="flex justify-between gap-3">
      <span>{label}</span>
      <span className="numeric" dir="ltr">{riyal.format(value)}</span>
    </div>
  );
}

function Field(props: {
  id: string;
  label: string;
  placeholder?: string;
  type?: string;
  dir?: string;
  required?: boolean;
  inputMode?: "numeric" | "text";
  pattern?: string;
  maxLength?: number;
  defaultValue?: string;
  className?: string;
}) {
  return (
    <div className={props.className}>
      <label htmlFor={props.id} className="mb-2 block text-sm font-semibold">{props.label}</label>
      <input id={props.id} name={props.id} type={props.type} required={props.required} placeholder={props.placeholder} dir={props.dir}
        inputMode={props.inputMode} pattern={props.pattern} maxLength={props.maxLength} defaultValue={props.defaultValue}
        className="numeric w-full rounded-xl border border-line bg-surface px-4 py-3 text-left text-sm outline-none transition placeholder:text-ink-muted focus:border-brand focus:ring-4 focus:ring-brand-soft" />
    </div>
  );
}
