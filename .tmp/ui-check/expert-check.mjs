import fs from "node:fs";
import path from "node:path";
import puppeteer from "puppeteer-core";

const LOG_PATH = path.resolve("app.log");
const BASE = "http://localhost:5000";
const OUT = path.resolve("shots-expert");
const PHONE = process.argv[2] ?? "09127770020";
const TENANT = "demo-broker";

fs.mkdirSync(OUT, { recursive: true });

const shots = [];
const errors = [];
const steps = [];

function log(text) {
  console.log(`[expert] ${text}`);
}

function readLog() {
  try {
    return fs.readFileSync(LOG_PATH, "utf8");
  } catch {
    return "";
  }
}

async function waitForLog(regex, timeout = 20000, since = 0) {
  const started = Date.now();
  while (Date.now() - started < timeout) {
    const match = readLog().slice(since).match(regex);
    if (match) return match[1];
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error(`log pattern not found: ${regex}`);
}

async function api(pathname, { method = "GET", token, body, headers = {} } = {}) {
  const response = await fetch(BASE + pathname, {
    method,
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...headers,
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  if (!response.ok) {
    throw new Error(`${method} ${pathname} -> ${response.status}: ${text.slice(0, 400)}`);
  }
  return data;
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function createReviewOrder(phone = PHONE) {
  const otpMark = readLog().length;
  await api("/api/v1/auth/otp/request", { method: "POST", body: { tenantCode: TENANT, phoneNumber: phone } });
  const code = await waitForLog(new RegExp(`Mock OTP for ${phone}: ([0-9]+)`), 20000, otpMark);
  const verify = await api("/api/v1/auth/otp/verify", {
    method: "POST",
    body: { tenantCode: TENANT, phoneNumber: phone, code },
  });
  const token = verify.data.accessToken;

  const created = await api("/api/v1/inquiries", {
    method: "POST",
    token,
    body: {
      plate: "12ب345-67",
      ownerNationalId: "0012345679",
      birthDate: "1990-05-12",
      mobile: phone,
      postalCode: "1234567890",
    },
  });
  const inquiryId = created.data.id;

  for (let attempt = 0; attempt < 120; attempt += 1) {
    const current = await api(`/api/v1/inquiries/${inquiryId}`, { token });
    if (current.data.status === "completed") break;
    await sleep(100);
  }

  const quoteSet = await api(`/api/v1/inquiries/${inquiryId}/quotes`, { method: "POST", token });
  const quoteId = quoteSet.data.quotes[0].id;
  const order = await api(`/api/v1/quotes/${quoteId}/accept`, { method: "POST", token });
  const orderId = order.data.id;

  const payment = await api(`/api/v1/orders/${orderId}/payments`, {
    method: "POST",
    token,
    headers: { "Idempotency-Key": `expert-ui-${Date.now()}` },
  });
  await api("/api/v1/payments/callback/mock", {
    method: "POST",
    body: { authority: payment.data.authority, status: "OK" },
  });

  const detail = await api(`/api/v1/me/orders/${orderId}`, { token });
  log(`order ${orderId} status=${detail.data.status} reason=${detail.data.reviewReasonCode}`);
  steps.push({ step: "order", orderId, status: detail.data.status });
  if (detail.data.status !== "pendingreview") {
    throw new Error(`expected pendingreview, got ${detail.data.status}`);
  }
  return { orderId, token };
}

const browser = await puppeteer.launch({
  executablePath: "C:/Program Files/Google/Chrome/Application/chrome.exe",
  headless: "new",
  args: ["--no-sandbox", "--lang=fa-IR", "--force-device-scale-factor=1"],
  defaultViewport: { width: 1360, height: 1000, deviceScaleFactor: 1 },
});

try {
  const { orderId, token: customerToken } = await createReviewOrder();

  const page = await browser.newPage();
  page.on("console", (msg) => {
    if (msg.type() === "error") errors.push(`console: ${msg.text()}`);
  });
  page.on("pageerror", (err) => errors.push(`pageerror: ${err.message}`));
  page.on("requestfailed", (req) => errors.push(`requestfailed: ${req.method()} ${req.url()} ${req.failure()?.errorText}`));
  page.on("response", (res) => {
    const url = res.url();
    if (url.includes("/api/")) {
      log(`api ${res.request().method()} ${url.replace(BASE, "")} -> ${res.status()}`);
      if (url.includes("/expert/cases") && res.status() >= 400) {
        res.text().then((body) => errors.push(`api ${res.status()} ${url.replace(BASE, "")}: ${body.slice(0, 300)}`));
      }
    }
  });

  const shot = async (name) => {
    const file = path.join(OUT, `${name}.png`);
    await page.screenshot({ path: file, fullPage: true });
    shots.push(file);
    log(`screenshot ${file}`);
  };

  const waitText = (text, timeout = 20000) =>
    page.waitForFunction((t) => document.body.innerText.includes(t), { timeout }, text);

  const clickText = async (selector, text) => {
    const handle = await page.evaluateHandle(
      (sel, t) => [...document.querySelectorAll(sel)].find((el) => el.innerText.trim().includes(t)),
      selector,
      text,
    );
    const element = handle.asElement();
    if (!element) throw new Error(`clickable not found: ${selector} / ${text}`);
    await element.click();
    await sleep(150);
  };

  await page.goto(`${BASE}/issuer/`, { waitUntil: "networkidle0" });
  await waitText("برای دیدن صف کار وارد شوید");
  await shot("01-unauthorized");

  await page.goto(`${BASE}/admin/login`, { waitUntil: "networkidle0" });
  await page.type("#Input_Email", "tenant@demo.local");
  await page.type("#Input_Password", "Tenant!23456");
  const staffMark = readLog().length;
  await clickText("button", "ورود");
  await page.waitForNavigation({ waitUntil: "networkidle0", timeout: 20000 }).catch(() => {});

  if (await page.evaluate(() => document.body.innerText.includes("تأیید دستگاه جدید"))) {
    const staffCode = await waitForLog(/Mock staff device OTP for tenant@demo[.]local: ([0-9]+)/, 20000, staffMark);
    await page.type("#Input_Code", staffCode);
    await clickText("button", "تأیید");
    await page.waitForNavigation({ waitUntil: "networkidle0", timeout: 20000 }).catch(() => {});
  }

  const loggedIn = page.url();
  log(`after login: ${loggedIn}`);
  steps.push({ step: "staff-login", url: loggedIn });

  await page.goto(`${BASE}/issuer/`, { waitUntil: "networkidle0" });
  await waitText("صف کار کارشناس");
  await waitText("سفارش");
  await shot("02-queue");

  await clickText("li button", "سفارش");
  await waitText("خلاصه پرونده");
  await waitText("سرویس‌های استعلام");
  await shot("03-case-detail");

  await clickText("button", "تخصیص به من");
  await sleep(1500);
  await shot("04a-after-assign-click");
  await waitText("تخصیص یافت");
  steps.push({ step: "assigned" });
  await shot("04-assigned");

  const manualPolicy = `MAN-UI-${Date.now().toString().slice(-6)}`;
  await page.type('input[placeholder="مثلاً 123456789"]', manualPolicy);
  await clickText("button", "تأیید و صدور");
  await waitText("صادر شد", 25000);
  steps.push({ step: "approved" });
  await shot("05-issued");

  await clickText("button", "صادرشده");
  await sleep(800);
  await waitText(manualPolicy);
  await shot("06-issued-filter");

  const customer = await api("/api/v1/me/policies", { token: customerToken });
  const issuedPolicy = customer.data.find((policy) => policy.orderId === orderId);
  steps.push({ step: "customer-policies", count: customer.data.length, issued: issuedPolicy?.policyNumber, manualPolicy });
  log(`customer policies: ${customer.data.length}; issued=${issuedPolicy?.policyNumber}`);

  // جریان رد پرونده + بازگشت خودکار وجه (FR-PAY-004).
  const rejectPhone = process.argv[3] ?? "09127770030";
  const refundMark = readLog().length;
  const rejected = await createReviewOrder(rejectPhone);
  await page.goto(`${BASE}/issuer/`, { waitUntil: "networkidle0" });
  await waitText("صف کار کارشناس");
  await clickText("li button", "سفارش");
  await waitText("خلاصه پرونده");
  await clickText("button", "رد پرونده و بازگشت وجه");
  await waitText("رد شد", 25000);
  await shot("07-rejected");
  const refundLog = await waitForLog(/Refunded payment ([^ ]+) of order/, 15000, refundMark);
  steps.push({ step: "rejected", orderId: rejected.orderId, refundLogged: Boolean(refundLog) });
  log(`rejected ${rejected.orderId}; refund logged`);

  fs.writeFileSync(
    path.join(OUT, "result.json"),
    JSON.stringify({ orderId, steps, shots, errors }, null, 2),
  );
  log("done");
} catch (error) {
  errors.push(`fatal: ${error.message}`);
  fs.writeFileSync(path.join(OUT, "result.json"), JSON.stringify({ steps, shots, errors }, null, 2));
  console.error(error);
  process.exitCode = 1;
} finally {
  await browser.close();
}
