# فصل ۱۰ — وضعیت‌ها و چرخه عمر (State Machines)

## ۱۰.۱ اصول

- هر تغییر وضعیت از طریق **یک سرویس دامنه** انجام می‌شود، نه `UPDATE status` مستقیم.
- هر گذار مجاز، شرط (guard)، اثر جانبی و رویداد منتشرشده دارد.
- گذار غیرمجاز → `409 ORDER_STATE_INVALID` (یا معادل آن در موجودیت).
- هر گذار در `order_events`/`audit_logs` با actor و payload ثبت می‌شود.
- به‌روزرسانی هم‌زمان با optimistic lock (`version` یا `updated_at`).

## ۱۰.۲ چرخه عمر سفارش (Order)

```text
                 ┌──────────┐
   ایجاد ───────►│  draft   │
                 └────┬─────┘
                      │ accept quote
                 ┌────▼──────────────┐
                 │ pending_payment   │
                 └────┬─────────┬────┘
        پرداخت موفق  │         │ انقضا/انصراف
                 ┌────▼────┐    ▼
                 │  paid   │  cancelled
                 └────┬────┘
        شروط خودکار  │
        ┌────────────┴─────────────┐
        ▼                          ▼
   ┌─────────┐              ┌────────────────┐
   │ issuing │              │ pending_review │
   └────┬────┘              └───┬────────┬───┘
        │                       │        │
        │                    تأیید    درخواست مدرک
        │                       │        ▼
        │                       │  ┌──────────────────┐
        │                       │  │ pending_documents│
        │                       │  └───┬──────────┬───┘
        │                       │      │ مدرک     │ انقضا
        │                       │      ▼          ▼
        │                       │  pending_review expired? → rejected
        │                       ▼
        │                  ┌─────────┐
        └─────────────────►│ issued  │
                           └────┬────┘
                     ابطال/اصلاح│
                                ▼
                        ┌───────────────┐
                        │ cancelled /   │
                        │ refunded      │
                        └───────────────┘
```

### جدول گذارها

| از | به | رویداد/شرط | اثر جانبی |
| --- | --- | --- | --- |
| `draft` | `pending_payment` | `quote.accepted` + quote معتبر | قفل mبلغ، ایجاد تراکنش اختیاری |
| `draft` | `cancelled` | انصراف مشتری یا انقضای Quote | آزادسازی Quote |
| `pending_payment` | `paid` | `payment.verified` | شروع ارزیابی شرایط صدور |
| `pending_payment` | `cancelled` | انقضا (۳۰ دقیقه) یا انصراف | اعلان به مشتری |
| `paid` | `issuing` | شروط ۹.۷ برقرار | فراخوانی adapter صدور |
| `paid` | `pending_review` | نیاز به بررسی (خسارت/استثنا) | تخصیص کارشناس + اعلان |
| `paid` | `refunded` | عدم امکان صدور قطعی | بازگشت وجه + اعلان |
| `issuing` | `issued` | تأیید adapter / ثبت دستی | تولید PDF، پیامک، رویداد `policy.issued` |
| `issuing` | `pending_review` | خطای adapter یا پاسخ نامشخص | تخصیص کارشناس |
| `pending_review` | `issuing` | تأیید کارشناس | فراخوانی صدور |
| `pending_review` | `pending_documents` | درخواست مدرک | اعلان مشتری + مهلت |
| `pending_review` | `rejected` | رد با دلیل | اعلان + بازگشت وجه (اگر پرداخت شده) |
| `pending_review` | `escalated` | ارجاع به سرپرست | اعلان سرپرست |
| `pending_documents` | `pending_review` | آپلود مدرک | اعلان کارشناس |
| `pending_documents` | `rejected` | انقضای مهلت | اعلان + بازگشت وجه |
| `issued` | `cancelled` | ابطال با تأیید سرپرست | الحاقیه + Audit |
| `issued` | `refunded` | بازگشت وجه پس از ابطال | تراکنش بازگشت |

### قواعد ثابت

- پرونده‌ای که پرداخت شده است **هرگز** حذف نمی‌شود؛ فقط وضعیت نهایی می‌گیرد.
- `rejected` و `cancelled` نهایی‌اند (مگر بازاجرای مدیر کل با Audit).
- `issued` تنها با الحاقیه/ابطال تغییر می‌کند، نه بازگشت به مراحل قبل.

## ۱۰.۳ چرخه پرداخت (Payment)

```text
initiated → redirected → verified → (refunded)
     │            │
     │            └→ failed ──(retry)──► initiated (تراکنش جدید)
     └→ cancelled
```

| از | به | شرط | اثر |
| --- | --- | --- | --- |
| `initiated` | `redirected` | دریافت URL درگاه | ذخیره authority |
| `redirected` | `verified` | verify سمت سرور موفق و مبلغ/مرجع مطابق | رویداد `payment.verified` |
| `redirected` | `failed` | پاسخ منفی درگاه یا verify ناموفق | اعلان، امکان تلاش مجدد |
| `redirected` | `cancelled` | انصراف کاربر | — |
| `verified` | `refunded` | درخواست بازگشت تأییدشده | ثبت `refunds` + Audit |

قواعد: هر `verified` دقیقاً به یک سفارش متصل است؛ پرداخت تکراری برای یک سفارش مسدود؛ reconcile دوره‌ای برای `redirected`های کهنه.

## ۱۰.۴ چرخه بیمه‌نامه (Policy)

```text
active ──(endorsement)──► endorsed
   │
   ├──(cancel)──► cancelled
   └──(زمان)───► expired
```

- `active`: صادرشده و در بازه اعتبار.
- `endorsed`: الحاقیه صادرشده (تغییر پوشش/مشخصات)؛ نسخه قبلی حفظ می‌شود.
- `cancelled`: ابطال با دلیل و تأیید سرپرست + محاسبه بازگشت وجه (در صورت وجود).
- `expired`: پایان `ends_at` (job روزانه).

## ۱۰.۵ چرخه درخواست انتقال تخفیف

```text
draft → pending_documents ⇄ pending_review → approved
                            │                   │
                            └→ rejected         └→ (مصرف‌شده در سفارش)
                 (۷ روز بی‌پاسخ) → expired
```

| از | به | شرط |
| --- | --- | --- |
| `draft` | `pending_documents` | مدارک لازم تعریف شده و آپلود نشده |
| `draft` | `pending_review` | همه مدارک موجود یا لازم نیست |
| `pending_documents` | `pending_review` | همه مدارک آپلود شد |
| `pending_documents` | `expired` | ۷ روز بدون آپلود |
| `pending_review` | `approved` | تأیید کارشناس + همه قواعد پاس |
| `pending_review` | `rejected` | نقض قاعده یا رد کارشناس با دلیل |
| `approved` | (مصرف) | سفارش با اعمال تخفیف صادر شد |
| هر حالت باز | `expired` | انقضای اعتبار / انصراف مشتری |

قواعد: فقط یک درخواست فعال per انتقال‌دهنده (FR-DT-011)؛ `approved` بدون تأیید رابطه معتبر نیست؛ تغییر RuleSet پس از `approved` باعث بازبینی مجدد نمی‌شود (snapshot حفظ می‌شود).

## ۱۰.۶ چرخه اشتراک tenant

```text
trial → active ⇄ suspended → terminated
          ↑          │
          └──────────┘ (پرداخت موفق)
```

| از | به | شرط | اثر |
| --- | --- | --- | --- |
| — | `trial` | ایجاد tenant | محدودیت دوره آزمون |
| `trial` | `active` | تکمیل onboarding + پرداخت/قرارداد | دسترسی کامل |
| `trial` | `suspended` | پایان دوره بدون تبدیل | مسدودسازی صدور |
| `active` | `suspended` | ۳ پرداخت ناموفق / تخلف / درخواست | مسدودسازی، داده حفظ |
| `suspended` | `active` | پرداخت موفق یا تأیید مدیر کل | بازگشت دسترسی |
| هر حالت | `terminated` | پایان قرارداد | غیرفعال‌سازی نهایی، بایگانی داده طبق سیاست |

`S3` در مستندات قبلی به همین وضعیت `suspended` اشاره دارد.

## ۱۰.۷ چرخه اجرای استعلام (Verification Run)

```text
running → completed   (همه سرویس‌ها پاسخ دادند)
        → partial     (بعضی سرویس‌ها unavailable/timeout)
        → failed      (هیچ نتیجه معتبری نیست)
```

- `completed` با تصمیم `PROCEED` یا `REJECT`/`CORRECT_INPUT` همراه است.
- `partial` همیشه `requires_review` یا مسیر جایگزین دارد.
- اجرای مجدد یک `run` جدید می‌سازد؛ رکورد قبلی تغییر نمی‌کند (تاریخچه حفظ).

## ۱۰.۸ چرخه Quote

```text
active → consumed   (تبدیل به سفارش)
       → expired    (۱۵ دقیقه یا تغییر تعرفه/قاعده)
       → void       (ابطال دستی مدیر کل)
```

## ۱۰.۹ پیاده‌سازی

```csharp
public sealed record Transition(
    OrderStatus From,
    OrderStatus To,
    OrderEvent Event,
    Func<OrderContext, bool>? Guard = null,
    Func<OrderContext, CancellationToken, Task>? Effect = null);

public static class OrderStateMachine
{
    public static readonly IReadOnlyList<Transition> Transitions =
    [
        new(OrderStatus.Paid, OrderStatus.Issuing, OrderEvent.AutoIssueAllowed,
            Guard: AutoIssueAllowed, Effect: EnqueueIssuanceAsync),
        new(OrderStatus.Paid, OrderStatus.PendingReview, OrderEvent.ReviewRequired,
            Guard: RequiresReview, Effect: AssignExpertAsync),
        // ...
    ];

    public static OrderStatus Transition(Order order, OrderEvent @event, OrderContext ctx)
    {
        var t = Transitions.SingleOrDefault(x => x.From == order.Status && x.Event == @event)
            ?? throw new AppException(ErrorCodes.OrderTransitionNotAllowed);

        if (t.Guard is not null && !t.Guard(ctx))
            throw new AppException(ErrorCodes.OrderGuardFailed);

        return t.To;
    }
}
```

- پیاده‌سازی به‌صورت جدول گذار + تابع `transition(entity, event, ctx)`؛ هر گذار ناموجود خطا می‌دهد.
- تست: همه گذارهای مجاز و حداقل یک گذار غیرمجاز per وضعیت.
- نمودار وضعیت قابل تولید از همین جدول (منبع واحد مستندات و کد).
