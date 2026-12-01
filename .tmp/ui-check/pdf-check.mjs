import fs from "node:fs";
import path from "node:path";
import puppeteer from "puppeteer-core";

const LOG = process.argv[2];
const OUT = process.argv[3];
const PHONE = process.argv[4];
const BASE = "http://localhost:5000/app/";

const browser = await puppeteer.launch({
  executablePath: "C:/Program Files/Google/Chrome/Application/chrome.exe",
  headless: "new",
  args: ["--no-sandbox"],
  defaultViewport: { width: 1280, height: 1000 },
});
const page = await browser.newPage();
const click = async (t) => {
  const ok = await page.evaluate((txt) => {
    const el = [...document.querySelectorAll("button, a")].find((b) => (b.textContent ?? "").includes(txt));
    if (!el) return false;
    el.scrollIntoView({ block: "center" });
    el.click();
    return true;
  }, t);
  if (!ok) throw new Error("missing " + t);
};
const waitText = (t, timeout = 20000) =>
  page.waitForFunction((x) => document.body.innerText.includes(x), { timeout }, t);

await page.goto(BASE, { waitUntil: "networkidle2" });
await page.type("#phone", PHONE);
await click("دریافت کد تأیید");
await page.waitForSelector("#code");
let otp;
for (let i = 0; i < 60 && !otp; i++) {
  const text = fs.existsSync(LOG) ? fs.readFileSync(LOG, "utf8") : "";
  otp = [...text.matchAll(new RegExp("Mock OTP for " + PHONE + ": ([0-9]{5})", "g"))].pop()?.[1];
  if (!otp) await new Promise((r) => setTimeout(r, 300));
}
await page.type("#code", otp);
await click("تأیید و ادامه");
await page.waitForSelector("#plate");
await page.type("#plate", "12ب34567");
await page.type("#ownerNationalId", "0012345679");
await page.$eval("#birthDate", (el) => {
  el.value = "1990-05-12";
  el.dispatchEvent(new Event("input", { bubbles: true }));
  el.dispatchEvent(new Event("change", { bubbles: true }));
});
await page.type("#postalCode", "1234567890");
await click("شروع استعلام");
await waitText("دریافت نرخ شرکت");
await click("دریافت نرخ شرکت");
await waitText("انتخاب این نرخ و ادامه");
await click("انتخاب این نرخ و ادامه");
await waitText("پرداخت آنلاین");
await click("پرداخت آنلاین");
await waitText("شبیه‌سازی پرداخت موفق");
await click("شبیه‌سازی پرداخت موفق");
await waitText("دانلود بیمه‌نامه");

const url = await page.$eval("a[href*='/policies/']", (el) => el.href);
const res = await page.evaluate(async (u) => {
  const r = await fetch(u);
  const buf = new Uint8Array(await r.arrayBuffer());
  let bin = "";
  for (const byte of buf) bin += String.fromCharCode(byte);
  return { status: r.status, type: r.headers.get("content-type"), b64: btoa(bin) };
}, url);
const file = path.join(OUT, "policy.pdf");
fs.writeFileSync(file, Buffer.from(res.b64, "base64"));
console.log(JSON.stringify({ status: res.status, type: res.type, file, size: fs.statSync(file).size }));
await browser.close();
