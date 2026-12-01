import fs from "node:fs";
import path from "node:path";
import puppeteer from "puppeteer-core";

const LOG_PATH = process.argv[2];
const OUT = process.argv[3];
const PHONE = process.argv[4] ?? "09127770101";
const BASE = "http://localhost:5000/app/";

const shots = [];
const errors = [];

const log = (text) => console.log(`[discount] ${text}`);
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

const browser = await puppeteer.launch({
  executablePath: "C:/Program Files/Google/Chrome/Application/chrome.exe",
  headless: "new",
  args: ["--no-sandbox", "--lang=fa-IR", "--force-device-scale-factor=1"],
  defaultViewport: { width: 1360, height: 1200, deviceScaleFactor: 1 },
});

try {
  const page = await browser.newPage();
  page.on("console", (msg) => {
    if (msg.type() === "error" && !msg.text().includes("404")) errors.push(`console: ${msg.text()}`);
  });
  page.on("pageerror", (err) => errors.push(`pageerror: ${err.message}`));

  const shot = async (name) => {
    const file = path.join(OUT, `${name}.png`);
    await page.screenshot({ path: file, fullPage: true });
    shots.push(file);
    log(`screenshot ${file}`);
  };

  const waitText = (text, timeout = 20000) =>
    page.waitForFunction((t) => document.body.innerText.includes(t), { timeout }, text);

  const clickText = async (text) => {
    const clicked = await page.evaluate((t) => {
      const target = [...document.querySelectorAll("button, a")].find((el) =>
        (el.textContent ?? "").includes(t));
      if (!target) return false;
      target.scrollIntoView({ block: "center" });
      target.click();
      return true;
    }, text);
    if (!clicked) throw new Error(`No clickable element containing "${text}"`);
    await sleep(250);
  };

  const fieldByLabel = async (label) => {
    const handle = await page.evaluateHandle((text) => {
      const wrapper = [...document.querySelectorAll("label")].find((el) =>
        (el.textContent ?? "").includes(text));
      return wrapper?.querySelector("input, select") ?? null;
    }, label);
    const element = handle.asElement();
    if (!element) throw new Error(`No field for label "${label}"`);
    return element;
  };

  const typeByLabel = async (label, value) => {
    const field = await fieldByLabel(label);
    await field.click({ clickCount: 3 });
    await field.type(value);
  };

  const selectByLabel = async (label, value) => {
    const field = await fieldByLabel(label);
    await field.evaluate((element, next) => {
      element.value = next;
      element.dispatchEvent(new Event("change", { bubbles: true }));
    }, value);
  };

  const otpFromLog = async () => {
    const pattern = new RegExp(`Mock OTP for ${PHONE}: (\\d{5})`, "g");
    for (let attempt = 0; attempt < 80; attempt++) {
      const text = fs.existsSync(LOG_PATH) ? fs.readFileSync(LOG_PATH, "utf8") : "";
      const match = [...text.matchAll(pattern)].pop();
      if (match) return match[1];
      await sleep(250);
    }
    throw new Error("OTP not found in application log");
  };

  await page.goto(BASE, { waitUntil: "networkidle2" });
  await page.waitForSelector("#phone", { timeout: 20000 });
  await page.type("#phone", PHONE);
  await clickText("دریافت کد تأیید");
  await page.waitForSelector("#code", { timeout: 20000 });
  const code = await otpFromLog();
  await page.type("#code", code);
  await clickText("تأیید و ادامه");
  await page.waitForSelector("#plate", { timeout: 20000 });
  await waitText("انتقال تخفیف عدم خسارت");
  await shot("10-discount-panel");

  await typeByLabel("کد ملی انتقال‌دهنده", "0087654321");
  await typeByLabel("کد ملی گیرنده", "0012345679");
  await typeByLabel("پلاک خودروی مبدأ", "45ج678-90");
  await typeByLabel("پلاک خودروی مقصد", "12ب345-67");
  await selectByLabel("نسبت با انتقال‌دهنده", "parent");

  await clickText("پیش‌بررسی شرایط");
  await waitText("قابل انتقال است", 20000);
  await shot("11-precheck-eligible");

  await page.click('input[type="checkbox"]');
  await clickText("ثبت درخواست انتقال");
  await waitText("ثبت شد", 20000);
  await shot("12-created");

  // درخواست دوم برای همان انتقال‌دهنده باید 409 بگیرد (FR-DT-011).
  await clickText("پیش‌بررسی شرایط");
  await waitText("قابل انتقال است", 20000);
  await page.click('input[type="checkbox"]');
  await clickText("ثبت درخواست انتقال");
  await waitText("درخواست انتقال فعال موجود است", 20000);
  await shot("13-active-exists");

  // سال ساخت قدیمی: دلیل رد با نام قاعده باید نمایش داده شود (FR-DT-006).
  await typeByLabel("سال ساخت مقصد (شمسی)", "1385");
  await clickText("پیش‌بررسی شرایط");
  await waitText("شرایط انتقال برقرار نیست", 20000);
  await waitText("سال ساخت");
  await shot("14-ineligible");

  fs.writeFileSync(
    path.join(OUT, "discount-result.json"),
    JSON.stringify({ shots, errors }, null, 2));
  log("done");
} catch (error) {
  errors.push(String(error));
  fs.writeFileSync(
    path.join(OUT, "discount-result.json"),
    JSON.stringify({ shots, errors }, null, 2));
  console.error(error);
  process.exitCode = 1;
} finally {
  await browser.close();
}
