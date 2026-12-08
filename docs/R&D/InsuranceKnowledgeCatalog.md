# بیمه — کاتالوگ دانش (Insurance Knowledge Catalog)

این کاتالوگ تمام فایل‌های دانش قوانین بیمه را به‌صورت ساختاریافته برای استفاده در توسعه ابزارهای پلتفرم (به‌تفکیک شرکت بیمه و رشته بیمه) فهرست می‌کند.

- نسخه: ۱.۰
- تعداد ورودی‌ها: ۲۴۹ (۳۳ شرکت × ۹ رشته، با همپوشانی شرکت‌های تخصصی عمر)
- نسخه ماشین‌خوان: `docs/R&D/InsuranceKnowledgeCatalog.json`
- قوانین بیمه مرکزی (کامل): `docs/R&D/Skills/bimeh-markazi-bylaws.md` + `*-full.md` (carinsurance, ashkhas, vaseteh)
- شرکت‌های بیمه (پایگاه داده): `src/InsuHub.Infrastructure/Pricing/InsuranceCompanySeedData.cs`

## رشته‌های بیمه (Insurance Types)

| کد | رشته | کد سیستمی |
|----|------|-----------|
| 1 | بیمه شخص ثالث | `third_party` |
| 2 | بیمه آتش‌سوزی | `fire` |
| 3 | بیمه سرقت | `theft` |
| 4 | بیمه تکمیلی درمان | `supp_health` |
| 5 | بیمه تکمیلی گروهی | `supp_group` |
| 6 | بیمه تکمیلی انفرادی | `supp_individual` |
| 7 | بیمه حوادث | `accident` |
| 8 | بیمه عمر | `life` |
| 9 | بیمه بدنه خودرو | `body` |

## شرکت‌های بیمه مستقیم (27)

| کد | نام | foundedYear | branchCount | logo |
|----|-----|-------------|-------------|------|
| iran | بیمه ایران | 1314 | 54 | `/images/companies/iran.png` |
| asia | بیمه آسیا | 1337 | 111 | `/images/companies/asia.png` |
| alborz | بیمه البرز | 1338 | 61 | `/images/companies/alborz.svg` |
| dana | بیمه دانا | 1352 | 86 | `/images/companies/dana.svg` |
| moallem | بیمه معلم | 1382 | 63 | `/images/companies/moallem.png` |
| karafarin | بیمه کارآفرین | 1381 | 56 | `/images/companies/karafarin.svg` |
| parsian | بیمه پارسیان | 1382 | 73 | `/images/companies/parsian.png` |
| hekmat-saba | بیمه حکمت صبا | 1390 | — | `/images/companies/hekmat-saba.svg` |
| sina | بیمه سینا | 1383 | 63 | `/images/companies/sina.png` |
| saman | بیمه سامان | 1383 | 35 | `/images/companies/saman.png` |
| razi | بیمه رازی | 1382 | 45 | `/images/companies/razi.svg` |
| novin | بیمه نوین | 1384 | 65 | `/images/companies/novin.png` |
| day | بیمه دی | 1383 | 53 | `/images/companies/day.png` |
| mellat | بیمه ملت | 1383 | 27 | `/images/companies/mellat.svg` |
| hafez | بیمه حافظ | 1386 | — | `/images/companies/hafez.svg` |
| iran-moein | بیمه ایران معین | 1390 | — | `/images/companies/iran-moein.svg` |
| arman | بیمه آرمان | 1387 | 37 | `/images/companies/arman.svg` |
| pasargad | بیمه پاسارگاد | 1385 | 88 | `/images/companies/pasargad.png` |
| sarmad | بیمه سرمد | 1391 | 37 | `/images/companies/sarmad.svg` |
| kowsar | بیمه کوثر | 1389 | 41 | `/images/companies/kowsar.svg` |
| asmari | بیمه آسماری | 1392 | — | `/images/companies/asmari.svg` |
| taavon | بیمه تعاون | 1392 | 38 | `/images/companies/taavon.svg` |
| ma | بیمه ما | 1390 | 46 | `/images/companies/ma.svg` |
| mihan | بیمه میهن | 1386 | 43 | `/images/companies/mihan.svg` |
| tosee | بیمه توسعة | 1383 | — | `/images/companies/tosee.svg` |
| pardis | بیمه پردیس | 1394 | — | `/images/companies/pardis.svg` |
| hooshmand-farda | بیمه هوشمند فردا | 1397 | — | `/images/companies/hooshmand-farda.svg` |
| tejarat-no | بیمه تجارت نو | 1383 | 37 | `/images/companies/tejarat-no.svg` |

## شرکت‌های تخصصی عمر (6)

| کد | نام | رشته |
|----|-----|------|
| life-khavarmianeh | بیمه زندگی خاورمیانه | life |
| life-baran | بیمه زندگی باران | life |
| life-agah | بیمه زندگی آگاه | life |
| life-karizma | بیمه زندگی کاریزما | life |
| life-hamrez | بیمه زندگی هامرز | life |
| life-mofid | بیمه زندگی مفید | life |

## نام‌گذاری فایل‌های دانش

`docs/R&D/InsuranceRules/{نام شرکت} - {رشته بیمه}.md`

مثال: `docs/R&D/InsuranceRules/بیمه آسیا - بیمه شخص ثالث.md`

## ساختار هر فایل دانش

1. معرفی شرکت
2. مبنای قانونی
3. موضوع/شمول بیمه
4. پوشش‌ها
5. سقف تعهدات / سرمایه
6. مستثنیات
7. حق بیمه و عوامل تعیین‌کننده
8. فرآیند صدور
9. فرآیند اعلام خسارت
10. مدارک لازم
11. ملاحظات حقوقی و شکایت
12. منابع

## استفاده برای توسعه ابزارهای پلتفرم (per company)

- **موتور استعلام/قیمت‌گذاری:** از فایل دانش هر شرکت (`{company} - بیمه شخص ثالث.md` / `بیمه بدنه خودرو.md`) برای پوشش‌ها، سقف تعهدات، حق بیمه و عوامل تعیین‌کننده.
- **Rule Engine (قوانین):** از بخش «مستثنیات» و «ملاحظات حقوقی» برای ساخت rule set per شرکت.
- **فرآیند صدور/خسارت:** از بخش‌های ۸ و ۹ برای workflow هر شرکت.
- **مدارک:** از بخش ۱۰ برای checklist مدارک در پنل کارشناس.
- **لوگو/برندینگ:** از `logo_path` در کاتالوگ JSON.
- **قوانین بیمه مرکزی:** از `docs/R&D/Skills/bimeh-markazi-bylaws.md` و فایل‌های `*-full.md`.

## لینک به فایل‌های قوانین

کل ۲۴۹ فایل در `docs/R&D/InsuranceRules/`. فهرست کامل: `docs/R&D/InsuranceRules/INDEX.md`. نسخه JSON ماشین‌خوان: `docs/R&D/InsuranceKnowledgeCatalog.json`.
