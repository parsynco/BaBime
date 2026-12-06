(function () {
    const carPlate = document.getElementById('heroCarPlate');
    const motoPlate = document.getElementById('heroMotoPlate');
    function updatePlates() {
        const v = document.querySelector('input[name="vehicleType"]:checked')?.value;
        if (v === 'moto') { carPlate.classList.add('hidden'); motoPlate.classList.remove('hidden'); }
        else { motoPlate.classList.add('hidden'); carPlate.classList.remove('hidden'); }
    }
    document.querySelectorAll('input[name="vehicleType"]').forEach(r => r.addEventListener('change', updatePlates));
    updatePlates();

    function div(a, b) { return ~~(a / b); }
    function mod(a, b) { return a - ~~(a / b) * b; }
    const BREAKS = [-61, 9, 38, 199, 426, 686, 756, 818, 1111, 1181, 1210, 1635, 2060, 2097, 2192, 2262, 2324, 2394, 2456, 3178];
    function jalCal(jy, withoutLeap) {
        const bl = BREAKS.length;
        const gy = jy + 621;
        let leapJ = -14, jp = BREAKS[0], jm, jump, leap, leapG, march, n, i;
        if (jy < jp || jy >= BREAKS[bl - 1]) throw new Error('Invalid Jalaali year ' + jy);
        for (i = 1; i < bl; i += 1) {
            jm = BREAKS[i]; jump = jm - jp;
            if (jy < jm) break;
            leapJ = leapJ + div(jump, 33) * 8 + div(mod(jump, 33), 4);
            jp = jm;
        }
        n = jy - jp;
        leapJ = leapJ + div(n, 33) * 8 + div(mod(n, 33) + 3, 4);
        if (mod(jump, 33) === 4 && jump - n === 4) leapJ += 1;
        leapG = div(gy, 4) - div((div(gy, 100) + 1) * 3, 4) - 150;
        march = 20 + leapJ - leapG;
        if (withoutLeap) return { gy: gy, march: march };
        if (jump - n < 6) n = n - jump + div(jump + 4, 33) * 33;
        leap = mod(mod(n + 1, 33) - 1, 4);
        if (leap === -1) leap = 4;
        return { leap: leap, gy: gy, march: march };
    }
    function g2d(gy, gm, gd) {
        let d = div((gy + div(gm - 8, 6) + 100100) * 1461, 4) + div(153 * mod(gm + 9, 12) + 2, 5) + gd - 34840408;
        d = d - div(div(gy + 100100 + div(gm - 8, 6), 100) * 3, 4) + 752;
        return d;
    }
    function d2g(jdn) {
        let j = 4 * jdn + 139361631;
        j = j + div(div(4 * jdn + 183187720, 146097) * 3, 4) * 4 - 3908;
        const i = div(mod(j, 1461), 4) * 5 + 308;
        const gd = div(mod(i, 153), 5) + 1;
        const gm = mod(div(i, 153), 12) + 1;
        const gy = div(j, 1461) - 100100 + div(8 - gm, 6);
        return { gy: gy, gm: gm, gd: gd };
    }
    function j2d(jy, jm, jd) {
        const r = jalCal(jy, true);
        return g2d(r.gy, 3, r.march) + (jm - 1) * 31 - div(jm, 7) * (jm - 7) + jd - 1;
    }
    function d2j(jdn) {
        const gy = d2g(jdn).gy;
        const jy = gy - 621;
        const r = jalCal(jy, false);
        const jdn1f = g2d(gy, 3, r.march);
        let k = jdn - jdn1f;
        let jd, jm, y = jy;
        if (k >= 0) {
            if (k <= 185) {
                jm = 1 + div(k, 31);
                jd = mod(k, 31) + 1;
                return { jy: y, jm: jm, jd: jd };
            } else {
                k -= 186;
            }
        } else {
            y -= 1;
            k += 179;
            if (r.leap === 1) k += 1;
        }
        jm = 7 + div(k, 30);
        jd = mod(k, 30) + 1;
        return { jy: y, jm: jm, jd: jd };
    }
    function toJalaali(gy, gm, gd) { return d2j(g2d(gy, gm, gd)); }
    function toGregorian(jy, jm, jd) { const d = d2g(j2d(jy, jm, jd)); return { gy: d.gy, gm: d.gm, gd: d.gd }; }
    function jalaaliMonthLength(jy, jm) {
        if (jm <= 6) return 31;
        if (jm <= 11) return 30;
        let leap;
        try { leap = jalCal(jy, false).leap === 0; } catch (e) { leap = false; }
        return leap ? 30 : 29;
    }
    function isValidJalaaliDate(jy, jm, jd) {
        return jy >= -61 && jy <= 3177 && jm >= 1 && jm <= 12 && jd >= 1 && jd <= jalaaliMonthLength(jy, jm);
    }

    const SHAMSI_MONTHS = ['فروردین','اردیبهشت','خرداد','تیر','مرداد','شهریور','مهر','آبان','آذر','دی','بهمن','اسفند'];

    const birthDay = document.getElementById('heroBirthDay');
    const birthMonthHidden = document.getElementById('heroBirthMonth');
    const birthMonthLabel = document.getElementById('heroBirthMonthLabel');
    const birthMonthPanel = document.getElementById('heroBirthMonthPanel');
    const birthMonthGrid = birthMonthPanel.querySelector('.grid');
    const birthYear = document.getElementById('heroBirthYear');
    const birthDateHidden = document.getElementById('heroBirthDate');
    const birthGregorian = document.getElementById('heroBirthGregorian');
    const monthWrap = document.getElementById('heroMonthWrap');
    const dpWrap = document.getElementById('heroDpWrap');
    const dpPanel = document.getElementById('heroDpPanel');
    const dpMonthSelect = document.getElementById('heroDpMonth');
    const dpYearInput = document.getElementById('heroDpYear');
    const dpDays = document.getElementById('heroDpDays');
    const openDpBtn = document.getElementById('heroOpenDp');

    function pad2(n) { return String(n).padStart(2, '0'); }

    SHAMSI_MONTHS.forEach((name, idx) => {
        const b = document.createElement('button');
        b.type = 'button';
        b.textContent = name;
        b.className = 'rounded-lg px-2 py-1.5 text-xs text-ink hover:bg-brand-soft hover:text-brand transition focus:bg-brand-soft focus:text-brand focus:outline-none focus:ring-2 focus:ring-brand-100';
        b.addEventListener('click', function (e) {
            e.stopPropagation();
            birthMonthHidden.value = idx + 1;
            birthMonthLabel.textContent = name;
            birthMonthPanel.classList.add('hidden');
            updateHiddenBirthDate();
        });
        birthMonthGrid.appendChild(b);
    });

    document.getElementById('heroBirthMonthBtn').addEventListener('click', function (e) {
        e.stopPropagation();
        birthMonthPanel.classList.toggle('hidden');
        dpPanel.classList.add('hidden');
    });

    function updateHiddenBirthDate() {
        const y = parseInt(birthYear.value, 10);
        const m = parseInt(birthMonthHidden.value, 10);
        const d = parseInt(birthDay.value, 10);
        if (!y || !m || !d) { birthDateHidden.value = ''; birthGregorian.textContent = ''; return; }
        if (!isValidJalaaliDate(y, m, d)) { birthDateHidden.value = ''; birthGregorian.textContent = ''; return; }
        const g = toGregorian(y, m, d);
        birthDateHidden.value = g.gy + '-' + pad2(g.gm) + '-' + pad2(g.gd);
        birthGregorian.textContent = 'میلادی: ' + g.gy + '/' + pad2(g.gm) + '/' + pad2(g.gd);
    }
    birthDay.addEventListener('input', updateHiddenBirthDate);
    birthYear.addEventListener('input', updateHiddenBirthDate);

    SHAMSI_MONTHS.forEach((name, idx) => {
        const opt = document.createElement('option');
        opt.value = idx + 1;
        opt.textContent = name;
        dpMonthSelect.appendChild(opt);
    });
    let dpState = { jy: 1403, jm: 1 };
    function initDpState() {
        const y = parseInt(birthYear.value, 10);
        const m = parseInt(birthMonthHidden.value, 10);
        if (y && m) { dpState.jy = y; dpState.jm = m; return; }
        const today = new Date();
        const j = toJalaali(today.getFullYear(), today.getMonth() + 1, today.getDate());
        dpState.jy = j.jy; dpState.jm = j.jm;
    }
    function renderDp() {
        dpMonthSelect.value = dpState.jm;
        dpYearInput.value = dpState.jy;
        dpDays.innerHTML = '';
        const g0 = toGregorian(dpState.jy, dpState.jm, 1);
        const firstWeekday = new Date(g0.gy, g0.gm - 1, g0.gd).getDay();
        const startOffset = (firstWeekday + 1) % 7;
        for (let i = 0; i < startOffset; i++) {
            const empty = document.createElement('span'); empty.className = 'h-8'; dpDays.appendChild(empty);
        }
        const len = jalaaliMonthLength(dpState.jy, dpState.jm);
        for (let day = 1; day <= len; day++) {
            const btn = document.createElement('button');
            btn.type = 'button';
            btn.textContent = day;
            btn.className = 'h-8 rounded-lg text-sm text-ink hover:bg-brand-soft hover:text-brand transition';
            btn.addEventListener('click', function () {
                birthYear.value = dpState.jy;
                birthMonthHidden.value = dpState.jm;
                birthMonthLabel.textContent = SHAMSI_MONTHS[dpState.jm - 1];
                birthDay.value = day;
                updateHiddenBirthDate();
                dpPanel.classList.add('hidden');
            });
            dpDays.appendChild(btn);
        }
    }
    openDpBtn.addEventListener('click', function (e) {
        e.stopPropagation();
        birthMonthPanel.classList.add('hidden');
        initDpState();
        renderDp();
        dpPanel.classList.toggle('hidden');
    });
    document.getElementById('heroDpPrev').addEventListener('click', function () {
        dpState.jm -= 1;
        if (dpState.jm < 1) { dpState.jm = 12; dpState.jy -= 1; }
        renderDp();
    });
    document.getElementById('heroDpNext').addEventListener('click', function () {
        dpState.jm += 1;
        if (dpState.jm > 12) { dpState.jm = 1; dpState.jy += 1; }
        renderDp();
    });
    dpMonthSelect.addEventListener('change', function () {
        dpState.jm = parseInt(dpMonthSelect.value, 10);
        renderDp();
    });
    dpYearInput.addEventListener('change', function () {
        const y = parseInt(dpYearInput.value, 10);
        if (y) { dpState.jy = y; renderDp(); }
    });

    document.addEventListener('click', function (e) {
        if (!monthWrap.contains(e.target)) birthMonthPanel.classList.add('hidden');
        if (!dpWrap.contains(e.target)) dpPanel.classList.add('hidden');
        if (letterWrap && !letterWrap.contains(e.target) && letterPanel) letterPanel.classList.add('hidden');
    });

    // ---- speed-up tricks ----
    function normalizeDigits(s) {
        if (!s) return s;
        const fa = '۰۱۲۳۴۵۶۷۸۹', ar = '٠١٢٣٤٥٦٧٨٩';
        let out = '';
        for (let i = 0; i < s.length; i++) {
            const ch = s[i];
            const fi = fa.indexOf(ch); if (fi >= 0) { out += String(fi); continue; }
            const ai = ar.indexOf(ch); if (ai >= 0) { out += String(ai); continue; }
            out += ch;
        }
        return out;
    }
    function onlyDigits(el) {
        if (!el) return;
        el.addEventListener('input', function () {
            const v = normalizeDigits(el.value).replace(/[^0-9]/g, '');
            if (v !== el.value) el.value = v;
        });
        el.addEventListener('focus', function () { try { el.select(); } catch (e) {} });
    }
    onlyDigits(birthYear);
    onlyDigits(birthDay);
    const nationalId = document.querySelector('input[name="nationalId"]');
    onlyDigits(nationalId);
    document.querySelectorAll('input[name="two"],input[name="three"],input[name="prov"],input[name="motoCode"],input[name="motoSerial"]').forEach(onlyDigits);

    // auto-advance between birth fields
    birthYear.addEventListener('input', function () {
        if (birthYear.value.length >= 4) {
            const btn = document.getElementById('heroBirthMonthBtn');
            if (btn) btn.focus();
            if (!birthMonthHidden.value) {
                birthMonthPanel.classList.remove('hidden');
                dpPanel.classList.add('hidden');
            }
        }
    });
    birthDay.addEventListener('input', function () {
        if (birthDay.value.length >= 2) {
            if (nationalId && !nationalId.value) nationalId.focus();
            else { const submit = document.querySelector('form button[type="submit"]'); if (submit) submit.focus(); }
        }
    });
    // after month selected, focus day
    const origMonthClick = birthMonthGrid; // noop reference
    birthMonthGrid.querySelectorAll('button').forEach(b => {
        b.addEventListener('click', function () {
            setTimeout(function () { birthDay.focus(); }, 0);
        });
    });
    if (nationalId) {
        nationalId.addEventListener('input', function () {
            if (nationalId.value.length >= 10) {
                if (!birthYear.value) birthYear.focus();
                else { const submit = document.querySelector('form button[type="submit"]'); if (submit) submit.focus(); }
            }
        });
    }

    // plate auto-advance
    const letterWrap = document.getElementById('heroLetterWrap');
    const letterBtn = document.getElementById('heroLetterBtn');
    const letterLabel = document.getElementById('heroLetterLabel');
    const letterHidden = document.getElementById('heroLetter');
    const letterPanel = document.getElementById('heroLetterPanel');
    const letterGrid = letterPanel ? letterPanel.querySelector('.grid') : null;
    const LETTERS = ['ب','ج','د','س','ص','ط','ق','ل','م','ن','و','ه','ی'];
    if (letterGrid) {
        LETTERS.forEach(function (ch) {
            const b = document.createElement('button');
            b.type = 'button';
            b.textContent = ch;
            b.className = 'grid size-9 place-items-center rounded-lg text-lg text-ink hover:bg-brand-soft hover:text-brand transition focus:bg-brand-soft focus:text-brand focus:outline-none focus:ring-2 focus:ring-brand-100';
            b.addEventListener('click', function (e) {
                e.stopPropagation();
                letterHidden.value = ch;
                letterLabel.textContent = ch;
                letterPanel.classList.add('hidden');
                saveDraft();
                if (three) { three.focus(); }
            });
            letterGrid.appendChild(b);
        });
    }
    if (letterBtn) {
        letterBtn.addEventListener('click', function (e) {
            e.stopPropagation();
            letterPanel.classList.toggle('hidden');
            birthMonthPanel.classList.add('hidden');
            dpPanel.classList.add('hidden');
        });
        letterBtn.addEventListener('keydown', function (e) {
            const btns = letterGrid ? Array.from(letterGrid.querySelectorAll('button')) : [];
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp' || e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                letterPanel.classList.remove('hidden');
                birthMonthPanel.classList.add('hidden');
                dpPanel.classList.add('hidden');
                let idx = 0;
                if (letterHidden.value) {
                    const i = LETTERS.indexOf(letterHidden.value);
                    if (i >= 0) idx = i;
                }
                setTimeout(function () { if (btns[idx]) btns[idx].focus(); }, 0);
            } else if (e.key === 'Escape') {
                letterPanel.classList.add('hidden');
            }
        });
    }
    if (letterGrid) {
        const lBtns = Array.from(letterGrid.querySelectorAll('button'));
        letterGrid.addEventListener('keydown', function (e) {
            const active = document.activeElement;
            const idx = lBtns.indexOf(active);
            if (idx < 0) return;
            const cols = 6;
            let next = idx;
            if (e.key === 'ArrowRight') next = idx + 1;
            else if (e.key === 'ArrowLeft') next = idx - 1;
            else if (e.key === 'ArrowDown') next = idx + cols;
            else if (e.key === 'ArrowUp') next = idx - cols;
            else if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                active.click();
                return;
            } else if (e.key === 'Escape') {
                e.preventDefault();
                letterPanel.classList.add('hidden');
                if (letterBtn) letterBtn.focus();
                return;
            } else if (e.key === 'Tab') {
                letterPanel.classList.add('hidden');
                return;
            } else {
                return;
            }
            if (next >= 0 && next < lBtns.length) {
                e.preventDefault();
                lBtns[next].focus();
            }
        });
    }
    // plate auto-advance
    const two = document.querySelector('input[name="two"]');
    const three = document.querySelector('input[name="three"]');
    const prov = document.querySelector('input[name="prov"]');
    const motoCode = document.querySelector('input[name="motoCode"]');
    const motoSerial = document.querySelector('input[name="motoSerial"]');
    if (two) two.addEventListener('input', function () {
        if (two.value.length >= 2 && letterBtn) {
            letterBtn.focus();
            letterPanel.classList.remove('hidden');
        }
    });
    if (three) three.addEventListener('input', function () { if (three.value.length >= 3 && prov) prov.focus(); });
    if (prov) prov.addEventListener('input', function () { if (prov.value.length >= 2 && nationalId) nationalId.focus(); });
    if (motoCode) motoCode.addEventListener('input', function () { if (motoCode.value.length >= 3 && motoSerial) motoSerial.focus(); });
    if (motoSerial) motoSerial.addEventListener('input', function () { if (motoSerial.value.length >= 5 && nationalId) nationalId.focus(); });

    // ---- keyboard navigation for month picker ----
    const monthButtons = Array.from(birthMonthGrid.querySelectorAll('button'));
    function focusMonthIndex(i) {
        if (i < 0) i = 0;
        if (i >= monthButtons.length) i = monthButtons.length - 1;
        if (monthButtons[i]) monthButtons[i].focus();
    }
    const monthTrigger = document.getElementById('heroBirthMonthBtn');
    monthTrigger.addEventListener('keydown', function (e) {
        if (e.key === 'ArrowDown' || e.key === 'ArrowUp' || e.key === 'Enter' || e.key === ' ') {
            e.preventDefault();
            birthMonthPanel.classList.remove('hidden');
            dpPanel.classList.add('hidden');
            let idx = 0;
            const cur = parseInt(birthMonthHidden.value, 10);
            if (cur) idx = cur - 1;
            setTimeout(function () { focusMonthIndex(idx); }, 0);
        } else if (e.key === 'Escape') {
            birthMonthPanel.classList.add('hidden');
        }
    });
    birthMonthGrid.addEventListener('keydown', function (e) {
        const active = document.activeElement;
        const idx = monthButtons.indexOf(active);
        if (idx < 0) return;
        const cols = 3;
        let next = idx;
        if (e.key === 'ArrowRight') next = idx + 1;
        else if (e.key === 'ArrowLeft') next = idx - 1;
        else if (e.key === 'ArrowDown') next = idx + cols;
        else if (e.key === 'ArrowUp') next = idx - cols;
        else if (e.key === 'Enter' || e.key === ' ') {
            e.preventDefault();
            active.click();
            setTimeout(function () { birthDay.focus(); }, 0);
            return;
        } else if (e.key === 'Escape') {
            e.preventDefault();
            birthMonthPanel.classList.add('hidden');
            monthTrigger.focus();
            return;
        } else if (e.key === 'Tab') {
            birthMonthPanel.classList.add('hidden');
            return;
        } else {
            return;
        }
        if (next >= 0 && next < monthButtons.length) {
            e.preventDefault();
            focusMonthIndex(next);
        }
    });

    // draft persistence
    const DRAFT_KEY = 'insuhub.hero.draft.v1';
    function collectDraft() {
        return {
            vehicleType: (document.querySelector('input[name="vehicleType"]:checked') || {}).value,
            two: two ? two.value : '',
            letter: letterHidden ? letterHidden.value : '',
            three: three ? three.value : '',
            prov: prov ? prov.value : '',
            motoCode: motoCode ? motoCode.value : '',
            motoSerial: motoSerial ? motoSerial.value : '',
            nationalId: nationalId ? nationalId.value : '',
            birthYear: birthYear.value,
            birthMonth: birthMonthHidden.value,
            birthDay: birthDay.value
        };
    }
    function saveDraft() {
        try { localStorage.setItem(DRAFT_KEY, JSON.stringify(collectDraft())); } catch (e) {}
    }
    function restoreDraft() {
        let raw; try { raw = localStorage.getItem(DRAFT_KEY); } catch (e) { return; }
        if (!raw) return;
        let d; try { d = JSON.parse(raw); } catch (e) { return; }
        if (!d) return;
        if (d.vehicleType) {
            const r = document.querySelector('input[name="vehicleType"][value="' + d.vehicleType + '"]');
            if (r) { r.checked = true; }
            updatePlates();
        }
        if (two && d.two) two.value = d.two;
        if (letterHidden && d.letter) { letterHidden.value = d.letter; if (letterLabel) letterLabel.textContent = d.letter; }
        if (three && d.three) three.value = d.three;
        if (prov && d.prov) prov.value = d.prov;
        if (motoCode && d.motoCode) motoCode.value = d.motoCode;
        if (motoSerial && d.motoSerial) motoSerial.value = d.motoSerial;
        if (nationalId && d.nationalId) nationalId.value = d.nationalId;
        if (d.birthYear) birthYear.value = d.birthYear;
        if (d.birthMonth) { birthMonthHidden.value = d.birthMonth; birthMonthLabel.textContent = SHAMSI_MONTHS[parseInt(d.birthMonth,10)-1] || 'ماه'; }
        if (d.birthDay) birthDay.value = d.birthDay;
        updateHiddenBirthDate();
    }
    restoreDraft();
    document.querySelector('form').addEventListener('input', saveDraft);
    document.querySelector('form').addEventListener('change', saveDraft);
    document.querySelectorAll('input[name="vehicleType"]').forEach(r => r.addEventListener('change', saveDraft));
    document.querySelector('form').addEventListener('submit', function () { try { localStorage.removeItem(DRAFT_KEY); } catch (e) {} });
})();
