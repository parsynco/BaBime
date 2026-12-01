# فونت Dana

فونت **Dana** متعلق به FontIran است و لایسنس تجاری دارد؛ فایل‌های باینری آن **در مخزن قرار نمی‌گیرند**
(تصمیم باز O13 در `docs/16-appendix.md`).

فایل‌های لایسنس‌دار را با این نام‌ها در همین پوشه قرار دهید:

```text
dana-extralight.woff2
dana-light.woff2
dana-regular.woff2
dana-medium.woff2
dana-demibold.woff2
dana-bold.woff2
```

سپس:

```bash
pnpm --dir web sync:razor
```

اسکریپت، فونت‌ها را به `src/Babimeh.Web/wwwroot/fonts/dana/` کپی می‌کند تا هم Razor و هم SPAها
(از مسیر مطلق `/fonts/dana/`) آن را سرو کنند. تا وقتی فایل‌ها موجود نباشند، مرورگر به فونت سیستمی
fallback می‌کند و چیدمان نمی‌شکند.

وزن‌های مجاز مطابق سند: 200 / 300 / 400 / 500 / 600 / 700. وزن پیش‌فرض متن 200 (ExtraLight) است.
