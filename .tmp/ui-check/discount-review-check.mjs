import fs from "node:fs";
import path from "node:path";
import puppeteer from "puppeteer-core";

const LOG_PATH = process.argv[2];
const OUT = process.argv[3];
const PHONE = process.argv[4] ?? "09127770301";
const BASE = "http://localhost:5000";
const TENANT = "demo-broker";
const FIXTURES = path.resolve("fixtures");

const shots = [];
const errors = [];
const log = (text) => console.log(`[review] ${text}`);
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const readLog = () => fs.existsSync(LOG_PATH) ? fs.readFileSync(LOG_PATH, "utf8") : "";

async function waitForLog(regex, since = 0, timeout = 20000) {
  const start = Date.now();
  while (Date.now() - start < timeout) {
    const match = readLog().slice(since).match(regex);
    if (match) return match[1];
    await sleep(250);
  }
  throw new Error(`log pattern not found: ${regex}`);
}

async function api(pathname, { method = "GET", token, body } = {}) {
  const response = await fetch(BASE + pathname, {
    method,
    headers: {
      Accept: "application/json",
      ...(body && !(body instanceof FormData) ? { "Content-Type": "application/json" } : {}),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
    },
    body: body instanceof FormData ? body : body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  const json = text ? JSON.parse(text) : null;
  if (!response.ok) throw new Error(`${method} ${pathname} -> ${response.status}: ${text.slice(0, 300)}`);
  return json;
}

async function setupRequest() {
  const mark = readLog().length;
  await api("/api/v1/auth/otp/request", {
    method: "POST",
    body: { tenantCode: TENANT, phoneNumber: PHONE },
  });
  const code = await waitForLog(new RegExp(`Mock OTP for ${PHONE}: (\\d{5})`), mark);
  const verify = await api("/api/v1/auth/otp/verify", {
    method: "POST",
    body: { tenantCode: TENANT, phoneNumber: PHONE, code },
  });
  const token = verify.data.accessToken;

  const created = await api("/api/v1/discount-transfers", {
    method: "POST",
    token,
    body: {
      companyCode: "alborz",
      transferorNationalId: "0087654321",
      receiverNationalId: "0012345679",
      relationship: "parent",
      sourcePlate: "45ج678-90",
      targetPlate: "12ب345-67",
      targetVehicleCategory: "sedan",
      targetVehicleYear: 1395,
      targetVehicleValue: 8500000000,
      targetClaimCount: 0,
      legalAccepted: true,
    },
  });
  const id = created.data.id;

  const files = [
    ["birth_certificate", "علی رضایی__123456.pdf", "application/pdf"],
    ["national_id_card", "card.jpg", "image/jpeg"],
    ["vehicle_card", "vehicle.jpg", "image/jpeg"],
    ["transfer_commitment", "commitment.png", "image/png"],
  ];

  for (const [type, fileName, contentType] of files) {
    const form = new FormData();
    form.append("file", new Blob([fs.readFileSync(path.join(FIXTURES, fileName))], { type: contentType }), fileName);
    form.append("documentType", type);
    await api(`/api/v1/discount-transfers/${id}/documents`, { method: "POST", token, body: form });
  }

  const detail = await api(`/api/v1/discount-transfers/${id}`, { token });
  log(`customer request ${detail.data.requestNo} status=${detail.data.status}`);
  if (detail.data.status !== "pendingreview") {
    throw new Error(`expected pendingreview, got ${detail.data.status}`);
  }
  return { id, token, requestNo: detail.data.requestNo };
}

const browser = await puppeteer.launch({
  executablePath: "C:/Program Files/Google/Chrome/Application/chrome.exe",
  headless: "new",
  args: ["--no-sandbox", "--lang=fa-IR", "--force-device-scale-factor=1"],
  defaultViewport: { width: 1440, height: 1100, deviceScaleFactor: 1 },
});

try {
  const setup = await setupRequest();

  const page = await browser.newPage();
  page.on("console", (msg) => {
    if (msg.type() === "error") errors.push(`console: ${msg.text()}`);
  });
  page.on("pageerror", (err) => errors.push(`pageerror: ${err.message}`));
  page.on("response", (res) => {
    if (res.url().includes("/api/v1/expert/discount-transfers")) {
      log(`api ${res.request().method()} ${res.url().replace(BASE, "")} -> ${res.status()}`);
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
    await sleep(250);
  };

  await page.goto(`${BASE}/admin/login`, { waitUntil: "networkidle0" });
  await page.type("#Input_Email", "tenant@demo.local");
  await page.type("#Input_Password", "Tenant!23456");
  const staffMark = readLog().length;
  await clickText("button", "ورود");
  await page.waitForNavigation({ waitUntil: "networkidle0", timeout: 20000 }).catch(() => {});

  if (await page.evaluate(() => document.body.innerText.includes("تأیید دستگاه جدید"))) {
    const staffCode = await waitForLog(/Mock staff device OTP for tenant@demo[.]local: ([0-9]+)/, staffMark);
    await page.type("#Input_Code", staffCode);
    await clickText("button", "تأیید");
    await page.waitForNavigation({ waitUntil: "networkidle0", timeout: 20000 }).catch(() => {});
  }

  await page.goto(`${BASE}/issuer/`, { waitUntil: "networkidle0" });
  await waitText("انتقال تخفیف");
  await waitText(String(setup.requestNo));
  await shot("30-discount-queue");

  const opened = await page.evaluate(() => {
    const section = [...document.querySelectorAll("section")].find((el) =>
      el.innerText.includes("انتقال تخفیف"));
    const button = section && [...section.querySelectorAll("button")].find((el) =>
      el.innerText.trim() === "بررسی");
    if (!button) return false;
    button.click();
    return true;
  });
  if (!opened) throw new Error("Discount review button not found");

  await waitText("نتیجه قواعد", 20000);
  await waitText("مدارک و OCR");
  await shot("31-discount-detail");

  const note = "مدارک و OCR شناسنامه تأیید شد.";
  await page.type('input[placeholder="یادداشت کارشناس (اختیاری)"]', note);
  await clickText("button", "تأیید انتقال");
  await sleep(1200);
  await shot("32-after-approve-click");
  try {
    await waitText("تأیید", 5000);
  } catch (error) {
    await shot("32-approve-failed");
    throw error;
  }
  await sleep(800);
  await shot("32-discount-approved");

  const customer = await api(`/api/v1/discount-transfers/${setup.id}`, { token: setup.token });
  if (customer.data.status !== "approved") {
    throw new Error(`expected approved, got ${customer.data.status}`);
  }
  log(`customer sees ${customer.data.status} by ${customer.data.reviewerName}`);

  fs.writeFileSync(
    path.join(OUT, "review-result.json"),
    JSON.stringify({ requestId: setup.id, requestNo: setup.requestNo, shots, errors }, null, 2));
  log("done");
} catch (error) {
  errors.push(String(error));
  fs.writeFileSync(
    path.join(OUT, "review-result.json"),
    JSON.stringify({ shots, errors }, null, 2));
  console.error(error);
  process.exitCode = 1;
} finally {
  await browser.close();
}
