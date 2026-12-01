import fs from "node:fs";
import path from "node:path";
import puppeteer from "puppeteer-core";

const LOG_PATH = process.argv[2];
const OUT = process.argv[3];
const PHONE = process.argv[4] ?? "09127770001";
const BASE = "http://localhost:5000/app/";

const shots = [];
const errors = [];

function log(text) {
  console.log(`[ui] ${text}`);
}

const browser = await puppeteer.launch({
  executablePath: "C:/Program Files/Google/Chrome/Application/chrome.exe",
  headless: "new",
  args: ["--no-sandbox", "--lang=fa-IR", "--force-device-scale-factor=1"],
  defaultViewport: { width: 1280, height: 1000, deviceScaleFactor: 1 },
});

try {
  const page = await browser.newPage();
  page.on("console", (msg) => {
    if (msg.type() === "error") errors.push(`console: ${msg.text()}`);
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
  };

  const otpFromLog = async () => {
    for (let attempt = 0; attempt < 60; attempt++) {
      const text = fs.existsSync(LOG_PATH) ? fs.readFileSync(LOG_PATH, "utf8") : "";
      const match = [...text.matchAll(new RegExp(`Mock OTP for ${PHONE}: (\\d{5})`, "g"))].pop();
      if (match) return match[1];
      await new Promise((r) => setTimeout(r, 300));
    }
    throw new Error("OTP not found in application log");
  };

  await page.goto(BASE, { waitUntil: "networkidle2" });
  await page.waitForSelector("#phone", { timeout: 20000 });
  await shot("01-phone");

  await page.type("#phone", PHONE);
  await clickText("دریافت کد تأیید");
  await page.waitForSelector("#code", { timeout: 20000 });

  const code = await otpFromLog();
  log(`otp ${code}`);
  await page.type("#code", code);
  await clickText("تأیید و ادامه");
  await page.waitForSelector("#plate", { timeout: 20000 });

  await page.type("#plate", "12ب345-67");
  await page.type("#ownerNationalId", "0012345679");
  await page.$eval("#birthDate", (el) => {
    el.value = "1990-05-12";
    el.dispatchEvent(new Event("input", { bubbles: true }));
    el.dispatchEvent(new Event("change", { bubbles: true }));
  });
  await page.type("#postalCode", "1234567890");
  await shot("02-inquiry-form");

  await clickText("شروع استعلام");
  await waitText("دریافت نرخ شرکت");
  await shot("03-approved");

  await clickText("دریافت نرخ شرکت");
  await waitText("انتخاب این نرخ و ادامه");
  await shot("04-quotes");

  await waitText("مبلغ قابل پرداخت");
  await shot("05-quote-breakdown");

  await clickText("انتخاب این نرخ و ادامه");
  await waitText("پرداخت آنلاین");
  await shot("06-order");

  await clickText("پرداخت آنلاین");
  await waitText("شبیه‌سازی پرداخت موفق");
  await shot("07-gateway");

  await clickText("شبیه‌سازی پرداخت موفق");
  await waitText("دانلود بیمه‌نامه");
  await shot("08-issued");

  const documentUrl = await page.$eval("a[href*='/policies/']", (el) => el.href);
  log(`policy document ${documentUrl}`);

  // سند با Content-Disposition: attachment ارسال می‌شود (دانلود)، پس برای بازبینی
  // بصری، همان HTML گرفته و رندر می‌شود.
  const html = await page.evaluate(async (url) => (await fetch(url)).text(), documentUrl);
  const documentPage = await browser.newPage();
  await documentPage.setViewport({ width: 900, height: 1200 });
  await documentPage.setContent(html, { waitUntil: "load" });
  await documentPage.screenshot({ path: path.join(OUT, "09-policy-document.png"), fullPage: true });
  shots.push(path.join(OUT, "09-policy-document.png"));

  fs.writeFileSync(
    path.join(OUT, "result.json"),
    JSON.stringify({ ok: true, shots, errors, documentUrl }, null, 2));
  log("done");
} catch (error) {
  errors.push(String(error));
  fs.writeFileSync(path.join(OUT, "result.json"), JSON.stringify({ ok: false, shots, errors }, null, 2));
  console.error(error);
  process.exitCode = 1;
} finally {
  await browser.close();
}
