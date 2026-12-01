import { useCallback, useEffect, useState } from "react";

type ReviewItem = {
  requestId: string;
  requestNo: number;
  status: string;
  companyCode: string;
  transferorMasked: string;
  receiverMasked: string;
  sourcePlate: string;
  targetPlate: string;
  discountPercent: number;
  version: number;
  documentCount: number;
  requiredDocumentCount: number;
  createdAt: string;
  expiresAt: string;
  submittedAt: string | null;
  rejectionReasonCode: string | null;
};

type ReviewDocument = {
  id: string;
  documentType: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  scanStatus: string;
  ocrStatus: string;
  ocrFullName: string | null;
  ocrBirthCertificateNo: string | null;
  ocrConfidence: number | null;
  uploadedAt: string;
};

type ReviewDetail = {
  item: ReviewItem;
  relationship: string;
  relationshipVerified: boolean;
  verificationMethod: string;
  ruleSetCode: string;
  ruleSetVersion: number;
  checks: { rule: string; passed: boolean; message: string | null }[];
  requiredDocuments: string[];
  rejectionReason: string | null;
  reviewNote: string | null;
  reviewerName: string | null;
  reviewedAt: string | null;
  documents: ReviewDocument[];
  events: { type: string; from: string | null; to: string; at: string; actorType: string }[];
};

const documentLabels: Record<string, string> = {
  birth_certificate: "شناسنامه",
  national_id_card: "کارت ملی",
  vehicle_card: "کارت خودرو",
  transfer_commitment: "تعهدنامه انتقال تخفیف",
};

const statusLabels: Record<string, string> = {
  pendingdocuments: "در انتظار مدارک",
  pendingreview: "در انتظار بررسی",
  approved: "تأییدشده",
  rejected: "ردشده",
  expired: "منقضی‌شده",
};

const reasonLabels: Record<string, string> = {
  DOCUMENTS_INCOMPLETE: "مدارک ناقص/ناخوانا",
  DOCUMENTS_MISMATCH: "عدم تطابق مدارک با اطلاعات",
  IDENTITY_MISMATCH: "عدم تطابق هویت",
  RULE_VIOLATION: "نقض قواعد شرکت",
  OTHER: "سایر موارد",
};

const dateFormat = new Intl.DateTimeFormat("fa-IR", { dateStyle: "medium", timeStyle: "short" });

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: {
      Accept: "application/json",
      ...(init?.body ? { "Content-Type": "application/json" } : {}),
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

export default function DiscountReview() {
  const [items, setItems] = useState<ReviewItem[]>([]);
  const [detail, setDetail] = useState<ReviewDetail | null>(null);
  const [summary, setSummary] = useState({ pendingReview: 0, pendingDocuments: 0, approvedToday: 0, expired: 0 });
  const [reasonCode, setReasonCode] = useState("DOCUMENTS_INCOMPLETE");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState(true);

  const load = useCallback(async () => {
    try {
      const payload = await request<{ data: ReviewItem[]; summary: typeof summary }>(
        "/api/v1/expert/discount-transfers?status=pending_review&take=50",
      );
      setItems(payload.data);
      setSummary(payload.summary);
      setError(null);
    } catch (err) {
      setItems([]);
      // /.
      setError(err instanceof Error && err.message.includes("نشست") ? err.message : null);
    }
  }, []);

  useEffect(() => { void load(); }, [load]);

  const select = async (requestId: string) => {
    setBusy(`load:${requestId}`);
    setError(null);
    setMessage(null);
    try {
      const payload = await request<{ data: ReviewDetail }>(`/api/v1/expert/discount-transfers/${requestId}`);
      setDetail(payload.data);
      setNote(payload.data.reviewNote ?? "");
    } catch (err) {
      setError(err instanceof Error ? err.message : "پرونده دریافت نشد.");
    } finally {
      setBusy(null);
    }
  };

  const act = async (action: "approve" | "reject" | "request-documents") => {
    if (!detail) return;
    setBusy(action);
    setError(null);
    setMessage(null);
    try {
      const payload = await request<{ data: { version: number; status: string } }>(
        `/api/v1/expert/discount-transfers/${detail.item.requestId}/${action}`,
        {
          method: "POST",
          body: JSON.stringify({
            expectedVersion: detail.item.version,
            note: note || null,
            reasonCode: action === "approve" ? null : reasonCode,
          }),
        },
      );
      await load();
      await select(detail.item.requestId);
      setMessage(
        action === "approve"
          ? `درخواست #${detail.item.requestNo} تأیید شد.`
          : action === "reject"
            ? `درخواست #${detail.item.requestNo} رد شد.`
            : `برای درخواست #${detail.item.requestNo} مدرک بیشتر درخواست شد.`,
      );
      if (payload.data.status !== "pendingreview") {
        setDetail((current) => current ? { ...current, item: { ...current.item, version: payload.data.version } } : current);
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : "اقدام انجام نشد.");
    } finally {
      setBusy(null);
    }
  };

  const openDocument = async (documentId: string) => {
    if (!detail) return;
    setError(null);
    try {
      const response = await fetch(
        `/api/v1/expert/discount-transfers/${detail.item.requestId}/documents/${documentId}`,
      );
      if (!response.ok) throw new Error("دریافت مدرک انجام نشد.");
      const blob = await response.blob();
      const url = URL.createObjectURL(blob);
      const anchor = document.createElement("a");
      anchor.href = url;
      anchor.download = "discount-document";
      anchor.click();
      URL.revokeObjectURL(url);
    } catch (err) {
      setError(err instanceof Error ? err.message : "دریافت مدرک انجام نشد.");
    }
  };

  return (
    <section className="rounded-2xl border border-line bg-surface">
      <button
        type="button"
        onClick={() => setOpen((current) => !current)}
        className="flex w-full items-center justify-between gap-3 px-5 py-4 text-right"
      >
        <span className="flex items-center gap-2 text-sm font-bold">
          <i className="fa-solid fa-right-left text-brand" aria-hidden="true" />
          انتقال تخفیف
          <span className="rounded-full bg-amber-50 px-2 py-0.5 text-[10px] font-semibold text-amber-700">
            {summary.pendingReview} در انتظار بررسی
          </span>
          <span className="rounded-full bg-sky-50 px-2 py-0.5 text-[10px] font-semibold text-sky-700">
            {summary.pendingDocuments} در انتظار مدرک
          </span>
        </span>
        <i className={`fa-solid ${open ? "fa-chevron-up" : "fa-chevron-down"} text-xs text-ink-muted`} aria-hidden="true" />
      </button>

      {open ? (
        <div className="border-t border-line p-5">
          {error ? <p className="mb-3 rounded-xl bg-rose-50 p-3 text-xs text-rose-700">{error}</p> : null}
          {message ? <p className="mb-3 rounded-xl bg-emerald-50 p-3 text-xs text-emerald-700">{message}</p> : null}

          {items.length === 0 ? (
            <p className="text-xs text-ink-muted">درخواستی در انتظار بررسی نیست.</p>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[720px] text-right text-xs">
                <thead className="text-ink-muted">
                  <tr className="border-b border-line">
                    <th className="py-2 font-medium">شماره</th>
                    <th className="py-2 font-medium">شرکت / تخفیف</th>
                    <th className="py-2 font-medium">انتقال‌دهنده ← گیرنده</th>
                    <th className="py-2 font-medium">مدارک</th>
                    <th className="py-2 font-medium">مهلت</th>
                    <th className="py-2" />
                  </tr>
                </thead>
                <tbody>
                  {items.map((item) => (
                    <tr key={item.requestId} className="border-b border-line/60">
                      <td className="py-2.5 font-semibold">{item.requestNo}</td>
                      <td className="py-2.5">{item.companyCode} · {item.discountPercent}٪</td>
                      <td className="py-2.5 leading-6">
                        <span className="dir-ltr block" dir="ltr">{item.sourcePlate} ← {item.targetPlate}</span>
                        <span className="text-[10px] text-ink-muted" dir="ltr">{item.transferorMasked} → {item.receiverMasked}</span>
                      </td>
                      <td className="py-2.5">{item.documentCount}/{item.requiredDocumentCount}</td>
                      <td className="py-2.5">{dateFormat.format(new Date(item.expiresAt))}</td>
                      <td className="py-2.5 text-left">
                        <button
                          type="button"
                          onClick={() => void select(item.requestId)}
                          disabled={busy !== null}
                          className="rounded-lg border border-line px-2.5 py-1.5 text-[11px] font-semibold hover:border-brand hover:text-brand disabled:opacity-50"
                        >
                          {busy === `load:${item.requestId}` ? "…" : "بررسی"}
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          {detail ? (
            <div className="mt-4 rounded-2xl border border-line bg-surface-muted/30 p-4">
              <div className="flex flex-wrap items-start justify-between gap-2">
                <div>
                  <p className="text-sm font-bold">
                    درخواست #{detail.item.requestNo} · {detail.item.companyCode}
                  </p>
                  <p className="mt-1 text-[11px] text-ink-muted">
                    {statusLabels[detail.item.status] ?? detail.item.status} · RuleSet {detail.ruleSetCode} v{detail.ruleSetVersion} · نسخه {detail.item.version}
                  </p>
                </div>
                <button type="button" onClick={() => setDetail(null)} className="text-[11px] text-ink-muted hover:text-brand">
                  بستن
                </button>
              </div>

              <div className="mt-3 grid gap-3 lg:grid-cols-2">
                <div>
                  <p className="text-[11px] font-semibold">نتیجه قواعد (snapshot)</p>
                  <ul className="mt-2 space-y-1 text-[11px] leading-6">
                    {detail.checks.map((check) => (
                      <li key={check.rule} className={check.passed ? "text-ink-muted" : "text-rose-700"}>
                        <i className={`fa-solid ml-1 ${check.passed ? "fa-check text-emerald-600" : "fa-xmark"}`} aria-hidden="true" />
                        {check.passed ? check.rule : check.message ?? check.rule}
                      </li>
                    ))}
                  </ul>
                </div>

                <div>
                  <p className="text-[11px] font-semibold">مدارک و OCR</p>
                  <ul className="mt-2 space-y-1.5 text-[11px]">
                    {detail.documents.map((document) => (
                      <li key={document.id} className="flex items-center justify-between gap-2 rounded-lg bg-surface px-2 py-1.5">
                        <span>
                          {documentLabels[document.documentType] ?? document.documentType}
                          <span className="mx-1 text-ink-muted">· {document.scanStatus}</span>
                          {document.ocrFullName ? <span className="block text-ink-muted">OCR: {document.ocrFullName} / {document.ocrBirthCertificateNo}</span> : null}
                        </span>
                        <button
                          type="button"
                          onClick={() => void openDocument(document.id)}
                          className="rounded border border-line px-2 py-0.5 text-[10px] hover:text-brand"
                        >
                          دانلود
                        </button>
                      </li>
                    ))}
                    {detail.documents.length === 0 ? <li className="text-ink-muted">مدرکی بارگذاری نشده است.</li> : null}
                  </ul>
                </div>
              </div>

              {detail.events.length > 0 ? (
                <div className="mt-3 flex flex-wrap gap-1.5 text-[10px] text-ink-muted">
                  {detail.events.map((event, index) => (
                    <span key={`${event.type}-${index}`} className="rounded-full bg-surface px-2 py-1">
                      {event.type} · {event.actorType}
                    </span>
                  ))}
                </div>
              ) : null}

              {detail.item.status === "pendingreview" ? (
                <div className="mt-4 grid gap-2 sm:grid-cols-[1fr_auto]">
                  <input
                    value={note}
                    onChange={(event) => setNote(event.target.value)}
                    placeholder="یادداشت کارشناس (اختیاری)"
                    className="rounded-xl border border-line bg-surface px-3 py-2 text-xs outline-none focus:border-brand"
                  />
                  <div className="flex flex-wrap items-center gap-2">
                    <button
                      type="button"
                      onClick={() => void act("approve")}
                      disabled={busy !== null}
                      className="rounded-xl bg-emerald-600 px-3 py-2 text-xs font-semibold text-white disabled:opacity-50"
                    >
                      {busy === "approve" ? "…" : "تأیید انتقال"}
                    </button>
                    <select
                      value={reasonCode}
                      onChange={(event) => setReasonCode(event.target.value)}
                      className="rounded-xl border border-line bg-surface px-2 py-2 text-xs"
                    >
                      {Object.entries(reasonLabels).map(([code, label]) => (
                        <option key={code} value={code}>{label}</option>
                      ))}
                    </select>
                    <button
                      type="button"
                      onClick={() => void act("request-documents")}
                      disabled={busy !== null}
                      className="rounded-xl border border-line px-3 py-2 text-xs font-semibold hover:text-brand disabled:opacity-50"
                    >
                      {busy === "request-documents" ? "…" : "درخواست مدرک"}
                    </button>
                    <button
                      type="button"
                      onClick={() => void act("reject")}
                      disabled={busy !== null}
                      className="rounded-xl bg-rose-600 px-3 py-2 text-xs font-semibold text-white disabled:opacity-50"
                    >
                      {busy === "reject" ? "…" : "رد درخواست"}
                    </button>
                  </div>
                </div>
              ) : null}
            </div>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}
