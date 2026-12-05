import io, os
p = 'src/InsuHub.Web/Pages/App/Progress.cshtml'
s = io.open(p, encoding='utf-8').read()
idx = s.rfind('@section Scripts')
if idx == -1:
    print('no scripts section')
    raise SystemExit(1)
head = s[:idx]
new_script = r'''@section Scripts {
<script>
(function(){
  const inquiryId = @Html.Raw(System.Text.Json.JsonSerializer.Serialize(Model.InquiryId));
  const tenantCode = @Html.Raw(System.Text.Json.JsonSerializer.Serialize(Model.TenantCode));
  const servicesEl = document.getElementById('services');
  const decisionEl = document.getElementById('decision');
  const quotesEl = document.getElementById('quotes');
  const statusLabel = document.getElementById('statusLabel');
  const statusTitle = document.getElementById('statusTitle');

  const stateMeta = {
    pending: { icon:'fa-regular fa-clock', cls:'bg-surface-muted text-ink-muted', text:'در انتظار' },
    running: { icon:'fa-solid fa-circle-notch fa-spin', cls:'bg-brand-soft text-brand', text:'در حال بررسی' },
    success: { icon:'fa-solid fa-check', cls:'bg-green-50 text-green-700', text:'موفق' },
    failed: { icon:'fa-solid fa-xmark', cls:'bg-red-50 text-red-600', text:'ناموفق' },
    unavailable: { icon:'fa-solid fa-plug-circle-xmark', cls:'bg-amber-50 text-amber-700', text:'سرویس در دسترس نیست' }
  };
  const outcomeMeta = {
    approved: { icon:'fa-solid fa-circle-check', cls:'bg-green-50 text-green-700', title:'استعلام با موفقیت انجام شد', hint:'پرونده آماده دریافت نرخ از شرکت‌های بیمه است.' },
    needscorrection: { icon:'fa-solid fa-pen-to-square', cls:'bg-amber-50 text-amber-700', title:'نیازمند اصلاح اطلاعات', hint:'یکی از اطلاعات فرم نیاز به اصلاح دارد؛ موارد زیر را بررسی کنید.' },
    referred: { icon:'fa-solid fa-user-clock', cls:'bg-amber-50 text-amber-700', title:'ارجاع به کارشناس', hint:'پرونده برای بررسی کارشناس ثبت شد. نتیجه از طریق پیامک اعلام می‌شود.' },
    rejected: { icon:'fa-solid fa-circle-xmark', cls:'bg-red-50 text-red-600', title:'استعلام رد شد', hint:'ادامه فرایند با اطلاعات فعلی ممکن نیست.' },
    pendingprovider: { icon:'fa-solid fa-cloud-arrow-down', cls:'bg-amber-50 text-amber-700', title:'سرویس استعلام موقتاً در دسترس نیست', hint:'اطلاعات شما ذخیره شده است. چند دقیقه بعد دوباره تلاش کنید.' }
  };

  let pollTimer = null;
  let finished = false;
  let quotes = null;
  let bodyQuotes = null;
  let includeBody = false;
  let quoteSort = 'price_asc';
  let companyFilter = 'all';

  function esc(s){ return String(s||'').replace(/[&<>"']/g, c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c])); }
  function riyal(n){ return new Intl.NumberFormat('fa-IR').format(n); }
  function bodyQuoteFor(companyCode){ return bodyQuotes ? (bodyQuotes.quotes||[]).find(q=>q.companyCode===companyCode) : null; }
  function visibleQuotes(){
    if (!quotes) return [];
    return (quotes.quotes||[])
      .filter(q => companyFilter==='all' || q.companyCode===companyFilter)
      .slice()
      .sort((a,b)=>{
        if (quoteSort==='price_desc') return b.totalAmount-a.totalAmount;
        if (quoteSort==='company') return String(a.companyName).localeCompare(String(b.companyName),'fa');
        if (quoteSort==='discount_desc') return b.discountPercent-a.discountPercent;
        return a.totalAmount-b.totalAmount;
      });
  }

  function renderServices(inquiry){
    servicesEl.innerHTML = (inquiry.services||[]).map(s => {
      const m = stateMeta[s.state] || stateMeta.pending;
      return `<li class="flex items-start gap-3 rounded-sm border border-line px-4 py-3">
        <span class="mt-0.5 grid size-8 shrink-0 place-items-center rounded-sm ${m.cls}"><i class="${m.icon} text-xs" aria-hidden="true"></i></span>
        <div class="min-w-0 flex-1">
          <div class="flex items-center justify-between gap-2"><p class="text-sm font-medium">${esc(s.label)}</p><span class="shrink-0 text-[11px] text-ink-muted">${m.text}</span></div>
          ${s.error ? `<p class="mt-1 text-xs text-red-600">${esc(s.error)}</p>` : ''}
        </div>
      </li>`;
    }).join('');
  }

  function renderDecision(inquiry){
    if (!inquiry.decision) { decisionEl.innerHTML=''; return; }
    const o = outcomeMeta[inquiry.decision.outcome] || outcomeMeta.pendingprovider;
    const reasons = (inquiry.decision.reasons||[]).map(r=>`<li class="flex gap-2"><i class="fa-solid fa-angle-left mt-1.5 text-[9px]" aria-hidden="true"></i><span>${esc(r.message)}</span></li>`).join('');
    const canQuote = inquiry.decision.canContinueToQuotes;
    decisionEl.innerHTML = `
      <div class="flex items-start gap-3 rounded-sm px-4 py-3 ${o.cls}">
        <i class="${o.icon} mt-0.5 text-base" aria-hidden="true"></i>
        <div><p class="text-sm font-medium">${o.title}</p><p class="mt-1 text-xs leading-6">${o.hint}</p></div>
      </div>
      ${reasons ? `<ul class="space-y-2 text-xs leading-6 text-ink-muted">${reasons}</ul>` : ''}
      ${canQuote ? `<div class="flex flex-wrap items-center justify-between gap-3 rounded-sm border border-line bg-surface-muted px-4 py-3">
        <p class="text-xs leading-6 text-ink-muted">تخفیف عدم خسارت: <strong class="text-ink">${inquiry.decision.noClaimDiscountPercent}٪</strong></p>
        <div class="flex flex-wrap gap-2">
          <button id="loadQuotesBtn" type="button" class="rounded-sm border px-4 py-2 text-xs font-medium text-white" style="border-color:#1B2A4A;background:#1B2A4A;">دریافت نرخ شرکت‌ها</button>
          <button id="loadBodyBtn" type="button" class="rounded-sm border border-brand px-4 py-2 text-xs font-medium text-brand">افزودن بیمه بدنه</button>
        </div>
      </div>` : ''}`;
    const btn = document.getElementById('loadQuotesBtn');
    if (btn) btn.addEventListener('click', loadQuotes);
    const bbtn = document.getElementById('loadBodyBtn');
    if (bbtn) bbtn.addEventListener('click', loadBodyQuotes);
  }

  async function loadQuotes(){
    const btn = document.getElementById('loadQuotesBtn');
    if (btn) { btn.disabled=true; btn.textContent='در حال دریافت نرخ...'; }
    try {
      const res = await fetch(`/api/v1/inquiries/${inquiryId}/quotes/guest?tenantCode=${encodeURIComponent(tenantCode)}`, { method:'POST', headers:{'Accept':'application/json'} });
      const json = await res.json().catch(()=>({}));
      if (!res.ok) throw new Error(json?.error?.message || 'دریافت نرخ ممکن نشد.');
      quotes = json.data;
      renderQuotes();
    } catch(e){ console.error(e); }
    finally { if (btn) { btn.disabled=false; btn.textContent='به‌روزرسانی نرخ‌ها'; } }
  }

  async function loadBodyQuotes(){
    const btn = document.getElementById('loadBodyBtn');
    if (btn) { btn.disabled=true; btn.textContent='در حال دریافت نرخ بدنه...'; }
    try {
      const res = await fetch(`/api/v1/inquiries/${inquiryId}/quotes/guest?product=body&tenantCode=${encodeURIComponent(tenantCode)}`, { method:'POST', headers:{'Accept':'application/json'} });
      const json = await res.json().catch(()=>({}));
      if (!res.ok) throw new Error(json?.error?.message || 'دریافت نرخ بدنه ممکن نشد.');
      bodyQuotes = json.data;
      includeBody = true;
      renderQuotes();
    } catch(e){ console.error(e); }
    finally { if (btn) { btn.disabled=false; btn.textContent='به‌روزرسانی نرخ بدنه'; } }
  }

  function renderQuotes(){
    if (!quotes) return;
    const items = visibleQuotes().map(q => {
      const bq = includeBody ? bodyQuoteFor(q.companyCode) : null;
      const total = (q.totalAmount || 0) + (bq ? (bq.totalAmount||0) : 0);
      return `<li class="rounded-sm border border-line p-4">
        <div class="flex flex-wrap items-center justify-between gap-3">
          <div>
            <p class="text-sm font-medium">${esc(q.companyName)}</p>
            <p class="mt-1 text-xs text-ink-muted">تخفیف ${q.discountPercent}٪</p>
            ${bq ? `<p class="mt-1 text-[11px] text-ink-muted">+ بدنه: ${riyal(bq.totalAmount)} ریال</p>` : ''}
          </div>
          <div class="text-left">
            <p class="numeric text-lg font-medium" dir="ltr">${riyal(total)} <span class="text-xs text-ink-muted">ریال</span></p>
          </div>
        </div>
        <form method="post" action="/app/progress?handler=Accept" class="mt-3">
          <input type="hidden" name="inquiryId" value="${esc(inquiryId)}" />
          <input type="hidden" name="tenantCode" value="${esc(tenantCode)}" />
          <input type="hidden" name="quoteId" value="${esc(q.id)}" />
          ${bq && includeBody ? `<input type="hidden" name="additionalQuoteId" value="${esc(bq.id)}" />` : ''}
          <button type="submit" class="w-full rounded-sm border border-navy bg-navy px-4 py-2 text-xs font-medium text-white" style="border-color:#1B2A4A;background:#1B2A4A;">انتخاب و ثبت سفارش</button>
        </form>
      </li>`;
    }).join('');
    quotesEl.innerHTML = `<div class="space-y-3">
      <p class="rounded-sm border border-line bg-surface px-4 py-2.5 text-[11px] leading-6 text-ink-muted">${quotes.expired ? 'این نرخ‌ها منقضی شده‌اند؛ دوباره دریافت کنید.' : `اعتبار نرخ‌ها تا ${new Date(quotes.expiresAt).toLocaleTimeString('fa-IR',{hour:'2-digit',minute:'2-digit'})}`}</p>
      <div class="flex flex-wrap items-center gap-2 rounded-sm border border-line bg-surface px-3 py-2 text-[11px] text-ink-muted">
        <label>ترتیب</label>
        <select id="quoteSortSel" class="rounded border border-line bg-surface px-2 py-1">
          <option value="price_asc">ارزان‌ترین</option>
          <option value="price_desc">گران‌ترین</option>
          <option value="company">نام شرکت</option>
          <option value="discount_desc">بیشترین تخفیف</option>
        </select>
        <label class="ms-2">شرکت</label>
        <select id="companyFilterSel" class="rounded border border-line bg-surface px-2 py-1">
          <option value="all">همه شرکت‌ها</option>
          ${ (quotes.quotes||[]).map(q=>`<option value="${esc(q.companyCode)}">${esc(q.companyName)}</option>`).join('') }
        </select>
        ${ bodyQuotes ? `<label class="ms-2 flex items-center gap-1"><input type="checkbox" id="includeBodyCb" ${includeBody?'checked':''}/> بدنه</label>` : '' }
      </div>
      <ul class="space-y-2">${items || '<li class="text-sm text-ink-muted">نرخی موجود نیست.</li>'}</ul>
    </div>`;
    const qs = document.getElementById('quoteSortSel');
    if (qs){ qs.value = quoteSort; qs.addEventListener('change', (e)=>{ quoteSort = e.target.value; renderQuotes(); }); }
    const cf = document.getElementById('companyFilterSel');
    if (cf){ cf.value = companyFilter; cf.addEventListener('change', (e)=>{ companyFilter = e.target.value; renderQuotes(); }); }
    const cb = document.getElementById('includeBodyCb');
    if (cb){ cb.checked = includeBody; cb.addEventListener('change', (e)=>{ includeBody = e.target.checked; renderQuotes(); }); }
  }

  async function poll(){
    try {
      const res = await fetch(`/api/v1/inquiries/${inquiryId}/guest?tenantCode=${encodeURIComponent(tenantCode)}`, { headers:{'Accept':'application/json'} });
      const json = await res.json().catch(()=>({}));
      if (!res.ok) throw new Error(json?.error?.message || 'خطا در دریافت وضعیت استعلام.');
      const inquiry = json.data;
      renderServices(inquiry);
      if (inquiry.status === 'completed') {
        finished = true;
        statusLabel.textContent = 'استعلام تکمیل شد';
        statusTitle.textContent = 'نتیجه استعلام';
        renderDecision(inquiry);
        return;
      }
    } catch(e){ console.error(e); }
    if (!finished) pollTimer = setTimeout(poll, 800);
  }

  poll();
})();
</script>
}
'''
io.open(p,'w',encoding='utf-8').write(head + new_script)
print('ok')
