# WCAG 2.1 AA Audit (NFR-UX-002)

Scope: `web/customer` and `web/issuer` SPAs (React 19 + Tailwind) and the Razor
admin/staff pages.

## Applied fixes
- **Language & direction**: `index.html` sets `<html lang="fa" dir="rtl">`; all
  LTR values (phone, national ID, amounts, codes) use `dir="ltr"`.
- **Skip link**: both SPAs render a "پرش به محتوای اصلی" link as the first
  focusable element; it becomes visible on focus and targets `#main`.
- **Landmarks**: `<header>`, `<nav aria-label="…">`, `<main id="main" tabIndex={-1}>`
  and `<footer>` are present and labelled.
- **Forms**: every input has a programmatic `<label htmlFor>`; required and
  pattern constraints are exposed to assistive tech; validation errors use
  `role="alert"`.
- **Dynamic updates**: inquiry progress uses `aria-live="polite"`; status
  messages use `role="status"`.
- **Buttons**: non-submit buttons declare `type="button"` to avoid accidental
  form submission; icon-only decoration is `aria-hidden="true"`.
- **Disclosure**: quote rows use `aria-expanded`.
- **Focus visibility**: interactive elements use `focus:ring-4` / `focus:border`
  so keyboard focus is always visible (no `outline:none` without a replacement).
- **Colour**: status chips pair colour with text labels (not colour alone);
  contrast targets Tailwind `*-700` on `*-50` backgrounds.

## Manual checklist (run per release)
- [ ] Keyboard-only pass: tab order, no traps, skip link reachable.
- [ ] Screen reader pass (NVDA/VoiceOver): form labels, error announcements,
      progress updates.
- [ ] 200% zoom / 320px width: no horizontal scroll, no clipped controls.
- [ ] Reduced motion: spinners still understandable (`fa-spin` only decorative).
- [ ] Contrast check with axe DevTools on each screen ≥ AA.

## Known remaining
- Contrast of muted `text-ink-muted` on `bg-surface-muted` should be verified
  with axe on the built bundle.
- Automated axe/Cypress run is not wired into CI yet; the manual checklist is
  the release gate.
