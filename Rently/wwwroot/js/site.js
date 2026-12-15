/* Rently — site behaviour. No inline scripts are used anywhere (strict CSP). Everything here enhances
   server-rendered pages; every action still works through normal links and forms. */
(function () {
  "use strict";

  /* Arabic strings for script-generated UI (the page language comes from <html lang>). */
  var AR = document.documentElement.lang === "ar";
  var I18N = {
    "Please confirm": "يرجى التأكيد", "Close": "إغلاق", "Reason": "السبب", "Cancel": "إلغاء", "Confirm": "تأكيد",
    "This action is recorded in the audit log.": "يتم تسجيل هذا الإجراء في سجل التدقيق.", "Enter at least {n} characters.": "أدخل {n} أحرف على الأقل.",
    "Available": "متاح", "Booked": "محجوز", "Blocked": "مغلق", "Maintenance": "صيانة", "Previous month": "الشهر السابق", "Next month": "الشهر التالي",
    "Copied": "تم النسخ", "Reservation": "محجوز مؤقتاً", "Booking": "محجوز",
    "Previous photo": "الصورة السابقة", "Next photo": "الصورة التالية"
  };
  function t(en) { return AR && I18N[en] ? I18N[en] : en; }
  var DOW = AR ? ["ن", "ث", "ر", "خ", "ج", "س", "ح"] : ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];

  /* Sidebar (portals) */
  document.addEventListener("click", function (e) {
    if (e.target.closest("[data-sb-toggle]")) document.body.classList.toggle("sb-open");
    var dn = e.target.closest("[data-dismiss-notice]");
    if (dn) dn.closest(".notice").remove();
    if (e.target.closest("[data-print]")) window.print();
    var cp = e.target.closest("[data-copy]");
    if (cp && navigator.clipboard) { navigator.clipboard.writeText(cp.getAttribute("data-copy")); cp.textContent = t("Copied"); }
    /* Demo accounts on the login pages (Development only): fill the email and password fields. */
    var demo = e.target.closest("[data-demo-email]");
    if (demo) {
      var demoForm = document.querySelector("form[action$='/login']");
      var demoEmail = demoForm && demoForm.querySelector("[name=email]");
      var demoPw = demoForm && demoForm.querySelector("[name=password]");
      if (demoEmail && demoPw) {
        demoEmail.value = demo.getAttribute("data-demo-email");
        demoPw.value = demo.getAttribute("data-demo-password");
        document.querySelectorAll(".demo-login.is-selected").forEach(function (b) { b.classList.remove("is-selected"); });
        demo.classList.add("is-selected");
        demoForm.querySelector("[type=submit]").focus();
      }
    }
    var pw = e.target.closest("[data-toggle-password]");
    if (pw) {
      var input = document.getElementById(pw.getAttribute("data-toggle-password"));
      if (input) { input.type = input.type === "password" ? "text" : "password"; pw.setAttribute("aria-pressed", input.type === "text"); }
    }
  });
  document.addEventListener("keydown", function (e) { if (e.key === "Escape") document.body.classList.remove("sb-open"); });

  /* Auto-submit selects (filters, page size) */
  document.addEventListener("change", function (e) {
    var el = e.target;
    if (el.matches("[data-autosubmit]") && el.form) el.form.submit();
    if (el.matches("input[type=file][data-preview]")) preview(el);
    if (el.matches("[data-toggle-target]")) toggleTarget(el);
  });

  function toggleTarget(el) {
    var t = document.querySelector(el.getAttribute("data-toggle-target"));
    if (!t) return;
    var show = el.type === "checkbox" ? el.checked : el.value === el.getAttribute("data-toggle-value");
    t.classList.toggle("d-none", !show);
  }

  /* Image previews for file inputs */
  function preview(input) {
    var box = document.querySelector(input.getAttribute("data-preview"));
    if (!box) return;
    box.innerHTML = "";
    Array.prototype.slice.call(input.files || [], 0, 20).forEach(function (f) {
      var d = document.createElement("div");
      d.className = "thumb";
      if (/^image\//.test(f.type)) {
        var img = document.createElement("img");
        img.alt = "";
        img.src = URL.createObjectURL(f);
        d.appendChild(img);
      } else {
        d.innerHTML = '<i class="bi bi-file-earmark-pdf fs-3"></i>';
      }
      var s = document.createElement("small");
      s.textContent = f.name;
      d.appendChild(s);
      box.appendChild(d);
    });
  }

  /* Confirm dialogs: <form data-confirm="Message" [data-reason="label"] [data-reason-min="10"] [data-danger]> */
  var modalEl, pendingForm;
  function ensureModal() {
    if (modalEl) return;
    modalEl = document.createElement("div");
    modalEl.className = "modal fade";
    modalEl.id = "rnConfirm";
    modalEl.tabIndex = -1;
    modalEl.setAttribute("aria-labelledby", "rnConfirmTitle");
    modalEl.innerHTML =
      '<div class="modal-dialog modal-dialog-centered"><div class="modal-content">' +
      '<div class="modal-header"><h2 class="modal-title h5" id="rnConfirmTitle">' + t("Please confirm") + '</h2><button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="' + t("Close") + '"></button></div>' +
      '<div class="modal-body"><p id="rnConfirmMsg" class="mb-0"></p><div id="rnReasonWrap" class="mt-3 d-none"><label class="form-label" for="rnReason" id="rnReasonLabel">' + t("Reason") + '</label>' +
      '<textarea class="form-control" id="rnReason" rows="3" maxlength="1000"></textarea><div class="invalid-feedback" id="rnReasonErr"></div></div>' +
      '<p class="audit-note mt-3 mb-0"><i class="bi bi-shield-check"></i>' + t("This action is recorded in the audit log.") + '</p></div>' +
      '<div class="modal-footer"><button type="button" class="btn btn-light" data-bs-dismiss="modal">' + t("Cancel") + '</button><button type="button" class="btn btn-primary" id="rnConfirmGo">' + t("Confirm") + '</button></div>' +
      "</div></div>";
    document.body.appendChild(modalEl);
    document.getElementById("rnConfirmGo").addEventListener("click", function () {
      if (!pendingForm) return;
      var wrap = document.getElementById("rnReasonWrap");
      if (!wrap.classList.contains("d-none")) {
        var ta = document.getElementById("rnReason");
        var min = parseInt(pendingForm.getAttribute("data-reason-min") || "5", 10);
        if (ta.value.trim().length < min) {
          ta.classList.add("is-invalid");
          document.getElementById("rnReasonErr").textContent = t("Enter at least {n} characters.").replace("{n}", min);
          return;
        }
        var name = pendingForm.getAttribute("data-reason-name") || "reason";
        var hidden = pendingForm.querySelector('input[name="' + name + '"][data-from-modal]');
        if (!hidden) { hidden = document.createElement("input"); hidden.type = "hidden"; hidden.name = name; hidden.setAttribute("data-from-modal", ""); pendingForm.appendChild(hidden); }
        hidden.value = ta.value.trim();
      }
      var f = pendingForm;
      f.setAttribute("data-confirmed", "1");
      bootstrap.Modal.getOrCreateInstance(modalEl).hide();
      if (f.requestSubmit) f.requestSubmit(); else f.submit();
    });
  }

  document.addEventListener("submit", function (e) {
    var f = e.target;
    if (f.hasAttribute("data-confirm") && f.getAttribute("data-confirmed") !== "1") {
      e.preventDefault();
      ensureModal();
      pendingForm = f;
      document.getElementById("rnConfirmMsg").textContent = f.getAttribute("data-confirm");
      var go = document.getElementById("rnConfirmGo");
      go.className = "btn " + (f.hasAttribute("data-danger") ? "btn-danger" : "btn-primary");
      go.textContent = f.getAttribute("data-confirm-button") || t("Confirm");
      var wrap = document.getElementById("rnReasonWrap"), ta = document.getElementById("rnReason");
      ta.value = ""; ta.classList.remove("is-invalid");
      if (f.hasAttribute("data-reason")) { wrap.classList.remove("d-none"); document.getElementById("rnReasonLabel").textContent = f.getAttribute("data-reason"); }
      else wrap.classList.add("d-none");
      bootstrap.Modal.getOrCreateInstance(modalEl).show();
      return;
    }
    // Prevent double submission
    var btn = f.querySelector("button[type=submit]:not([data-no-lock])");
    if (btn && f.method.toLowerCase() === "post") {
      if (f.getAttribute("data-submitting") === "1") { e.preventDefault(); return; }
      f.setAttribute("data-submitting", "1");
      setTimeout(function () { btn.classList.add("is-loading"); btn.disabled = true; }, 0);
    }
  });
  window.addEventListener("pageshow", function (e) {
    if (e.persisted) window.location.reload(); // never show a cached authenticated page from the back/forward cache
    document.querySelectorAll("form[data-submitting]").forEach(function (f) { f.removeAttribute("data-submitting"); f.removeAttribute("data-confirmed"); });
    document.querySelectorAll("button.is-loading").forEach(function (b) { b.classList.remove("is-loading"); b.disabled = false; });
  });

  /* Character counters: <textarea data-count="#id"> */
  document.addEventListener("input", function (e) {
    var el = e.target;
    if (el.hasAttribute("data-count")) {
      var c = document.querySelector(el.getAttribute("data-count"));
      if (c) c.textContent = el.value.length + (el.maxLength > 0 ? " / " + el.maxLength : "");
    }
  });

  /* Charts: <canvas data-chart='{"type","labels","datasets":[{"label","data"}],"money"}'> */
  function charts() {
    if (!window.Chart) return;
    var palette = ["#0B4A3F", "#D9A21B", "#0E8A68", "#5B7FA6", "#C2410C", "#7C3AED", "#64748B", "#16A34A"];
    document.querySelectorAll("canvas[data-chart]").forEach(function (cv) {
      var cfg;
      try { cfg = JSON.parse(cv.getAttribute("data-chart")); } catch (x) { return; }
      var doughnut = cfg.type === "doughnut";
      var cur = document.documentElement.getAttribute("data-currency") || "AED";
      var money = function (v) { return cfg.money ? cur + " " + Number(v).toLocaleString("en-US", { maximumFractionDigits: 0 }) : Number(v).toLocaleString("en-US"); };
      new Chart(cv, {
        type: cfg.type,
        data: {
          labels: cfg.labels,
          datasets: cfg.datasets.map(function (d, i) {
            return { label: d.label, data: d.data, borderColor: doughnut ? "#fff" : palette[i % palette.length], backgroundColor: doughnut ? palette : (cfg.type === "line" ? "rgba(11,74,63,.08)" : palette[i % palette.length]), fill: cfg.type === "line", tension: .3, borderWidth: 2, pointRadius: 2, borderRadius: cfg.type === "bar" ? 6 : 0 };
          })
        },
        options: {
          responsive: true, maintainAspectRatio: false,
          plugins: { legend: { display: !!cfg.legend, position: "bottom" }, tooltip: { callbacks: { label: function (c) { return (c.dataset.label ? c.dataset.label + ": " : "") + money(c.parsed.y !== undefined ? c.parsed.y : c.parsed); } } } },
          scales: doughnut ? {} : { y: { beginAtZero: true, ticks: { callback: money } }, x: { grid: { display: false } } }
        }
      });
    });
  }

  /* Availability calendar: <div data-calendar='{"blocks":[{"s":"2026-11-04","e":"2026-11-06","t":"Booking"}]}' data-months="2"> */
  function calendars() {
    document.querySelectorAll("[data-calendar]").forEach(function (box) {
      var data;
      try { data = JSON.parse(box.getAttribute("data-calendar")); } catch (x) { return; }
      var blocks = (data.blocks || []).map(function (b) { return { s: new Date(b.s + "T00:00:00"), e: new Date(b.e + "T00:00:00"), t: b.t }; });
      var start = new Date(); start.setDate(1); start.setHours(0, 0, 0, 0);
      var months = parseInt(box.getAttribute("data-months") || "2", 10);
      var offset = 0;
      function kind(d) {
        for (var i = 0; i < blocks.length; i++) if (d >= blocks[i].s && d <= blocks[i].e) return blocks[i].t;
        return null;
      }
      function render() {
        box.innerHTML = "";
        var nav = document.createElement("div");
        nav.className = "cal-head";
        nav.innerHTML = '<button type="button" class="btn btn-light btn-sm" data-cal-prev aria-label="' + t("Previous month") + '"><i class="bi bi-chevron-left"></i></button><strong></strong><button type="button" class="btn btn-light btn-sm" data-cal-next aria-label="' + t("Next month") + '"><i class="bi bi-chevron-right"></i></button>';
        box.appendChild(nav);
        var wrap = document.createElement("div");
        wrap.className = "row g-3";
        var today = new Date(); today.setHours(0, 0, 0, 0);
        for (var m = 0; m < months; m++) {
          var first = new Date(start.getFullYear(), start.getMonth() + offset + m, 1);
          var col = document.createElement("div");
          col.className = months > 1 ? "col-md-6" : "col-12";
          var title = first.toLocaleDateString(AR ? "ar-AE" : "en-GB", { month: "long", year: "numeric" });
          var html = '<div class="small fw-600 mb-1">' + title + '</div><div class="cal-grid">' + DOW.map(function (d) { return '<div class="cal-dow">' + d + "</div>"; }).join("");
          var pad = (first.getDay() + 6) % 7;
          for (var p = 0; p < pad; p++) html += '<div class="cal-day is-empty"></div>';
          var days = new Date(first.getFullYear(), first.getMonth() + 1, 0).getDate();
          for (var d = 1; d <= days; d++) {
            var dt = new Date(first.getFullYear(), first.getMonth(), d);
            var k = kind(dt);
            var cls = "cal-day" + (dt < today ? " is-past" : "") + (k ? " is-" + k.toLowerCase() : "");
            html += '<div class="' + cls + '" title="' + t(k || "Available") + '">' + d + "</div>";
          }
          col.innerHTML = html + "</div>";
          wrap.appendChild(col);
          if (m === 0) nav.querySelector("strong").textContent = title;
        }
        box.appendChild(wrap);
        var legend = document.createElement("div");
        legend.className = "cal-legend small mt-2";
        legend.innerHTML = '<span><i class="sw"></i>' + t("Available") + '</span><span><i class="sw is-booking"></i>' + t("Booked") + '</span><span><i class="sw is-blocked"></i>' + t("Blocked") + '</span><span><i class="sw is-maintenance"></i>' + t("Maintenance") + '</span>';
        box.appendChild(legend);
        nav.querySelector("[data-cal-prev]").addEventListener("click", function () { if (offset > 0) { offset--; render(); } });
        nav.querySelector("[data-cal-next]").addEventListener("click", function () { if (offset < 18) { offset++; render(); } });
      }
      render();
    });
  }

  /* Live price quote on the item page: <form data-quote="/item/12/quote"> with start/end inputs and a [data-quote-out] box */
  function quotes() {
    document.querySelectorAll("form[data-quote]").forEach(function (f) {
      var out = f.querySelector("[data-quote-out]");
      var timer;
      function run() {
        var fd = new FormData(f);
        var qs = new URLSearchParams();
        ["StartLocal", "EndLocal", "PromoCode"].forEach(function (k) { if (fd.get(k)) qs.set(k, fd.get(k)); });
        // Date picker + time list (StartDate/StartTime) → the combined local date-time the quote expects.
        if (fd.get("StartDate") && fd.get("StartTime")) qs.set("StartLocal", fd.get("StartDate") + "T" + fd.get("StartTime"));
        if (fd.get("EndDate") && fd.get("EndTime")) qs.set("EndLocal", fd.get("EndDate") + "T" + fd.get("EndTime"));
        fd.getAll("ChargeIds").forEach(function (c) { qs.append("ChargeIds", c); });
        if (!qs.get("StartLocal") || !qs.get("EndLocal")) return;
        fetch(f.getAttribute("data-quote") + "?" + qs.toString(), { headers: { "Accept": "application/json" }, credentials: "same-origin" })
          .then(function (r) { return r.json(); })
          .then(function (j) {
            if (!out) return;
            out.innerHTML = "";
            if (j.error) { out.innerHTML = '<div class="notice warning"><i class="bi bi-exclamation-triangle"></i><div></div></div>'; out.querySelector("div div").textContent = j.error; return; }
            var led = document.createElement("div");
            led.className = "ledger";
            j.lines.forEach(function (l) {
              var row = document.createElement("div");
              row.className = "row-l" + (l.css ? " " + l.css : "");
              var a = document.createElement("span"); a.textContent = l.label;
              var b = document.createElement("span"); b.textContent = l.amount;
              row.appendChild(a); row.appendChild(b); led.appendChild(row);
            });
            out.appendChild(led);
            if (j.note) {
              var note = document.createElement("div");
              note.className = "notice warning mt-2";
              note.innerHTML = '<i class="bi bi-info-circle"></i><div></div>';
              note.querySelector("div").textContent = j.note;
              out.appendChild(note);
            }
          })
          .catch(function () { });
      }
      f.addEventListener("change", function () { clearTimeout(timer); timer = setTimeout(run, 250); });
      run();
    });
  }

  /* Tabs that remember which one was open (per page) */
  function rememberTabs() {
    document.querySelectorAll('[data-bs-toggle="tab"]').forEach(function (t) {
      t.addEventListener("shown.bs.tab", function () { try { sessionStorage.setItem("tab:" + location.pathname, t.getAttribute("data-bs-target")); } catch (x) { } });
    });
    try {
      var saved = sessionStorage.getItem("tab:" + location.pathname);
      var btn = saved && document.querySelector('[data-bs-toggle="tab"][data-bs-target="' + saved + '"]');
      if (btn && window.bootstrap) bootstrap.Tab.getOrCreateInstance(btn).show();
    } catch (x) { }
  }

  /* Booking dates on the item page: date pickers + lists of allowed times. Keeps choices always valid:
     on the earliest day, times before the notice period are disabled (first valid one selected);
     picking a pickup date moves the return date to at least pickup + the minimum rental. */
  function bookingDates() {
    var start = document.getElementById("bs"), end = document.getElementById("be");
    var sel = document.querySelector("select.time-pick[data-min-date]");
    if (!start || !end || !sel) return;
    var minDays = parseInt(end.getAttribute("data-min-days") || "1", 10);
    function addDays(iso, n) { var d = new Date(iso + "T00:00:00"); d.setDate(d.getDate() + n); return d.getFullYear() + "-" + ("0" + (d.getMonth() + 1)).slice(-2) + "-" + ("0" + d.getDate()).slice(-2); }
    function limitTimes() {
      var earliestDay = start.value === sel.getAttribute("data-min-date"), minT = sel.getAttribute("data-min-time");
      var firstOk = null;
      Array.prototype.forEach.call(sel.options, function (o) {
        o.disabled = earliestDay && o.value < minT;
        if (!o.disabled && !firstOk) firstOk = o;
      });
      if (sel.selectedOptions[0] && sel.selectedOptions[0].disabled && firstOk) firstOk.selected = true;
      if (!firstOk && earliestDay) { start.value = addDays(start.value, 1); limitTimes(); } // no time left today
    }
    function syncReturn() {
      if (!start.value) return;
      var minEnd = addDays(start.value, minDays);
      end.min = minEnd;
      if (!end.value || end.value < minEnd) end.value = minEnd;
      end.dispatchEvent(new Event("change", { bubbles: true }));
    }
    start.addEventListener("change", function () { if (start.value && start.value < start.min) start.value = start.min; limitTimes(); syncReturn(); });
    end.addEventListener("change", function () { if (end.value && end.min && end.value < end.min) end.value = end.min; });
    limitTimes();
  }

  /* Sticky side panels (booking box, portal side panels). A panel taller than the screen would hide its
     bottom (totals, Reserve button) until the main column ends. So when it doesn't fit, its sticky top
     becomes negative: it scrolls with the page until its bottom is visible, then stays there. */
  function smartSticky() {
    var els = document.querySelectorAll(".book-box, .sticky-side");
    if (!els.length) return;
    els.forEach(function (el) { el.dataset.stickyTop = parseFloat(getComputedStyle(el).top) || 0; });
    function fit() {
      els.forEach(function (el) {
        var top = +el.dataset.stickyTop, room = window.innerHeight - top - 16;
        el.style.top = el.offsetHeight > room ? (window.innerHeight - el.offsetHeight - 16) + "px" : "";
      });
    }
    fit();
    window.addEventListener("resize", fit);
    if (window.ResizeObserver) { var ro = new ResizeObserver(fit); els.forEach(function (el) { ro.observe(el); }); }
  }

  /* Item photo gallery: swap the main image from thumbnails, prev/next, keyboard, swipe and a full-screen
     lightbox with click-to-zoom. Every photo is still a normal image; this only enhances viewing. */
  function gallery() {
    var g = document.querySelector("[data-gallery]");
    if (!g) return;
    var main = g.querySelector("[data-gallery-current]");
    var thumbs = Array.prototype.slice.call(g.querySelectorAll("[data-gallery-thumb]"));
    var indexOut = g.querySelector("[data-gallery-index]");
    var urls = thumbs.length ? thumbs.map(function (b) { return b.getAttribute("data-full"); }) : [main.getAttribute("data-full") || main.src];
    var cur = 0;
    function show(i) {
      cur = (i + urls.length) % urls.length;
      main.src = urls[cur];
      if (indexOut) indexOut.textContent = cur + 1;
      thumbs.forEach(function (b, k) { b.classList.toggle("active", k === cur); b.setAttribute("aria-selected", k === cur ? "true" : "false"); });
      if (lbImg) { lbImg.src = urls[cur]; lbImg.classList.remove("zoomed"); if (lbCount) lbCount.textContent = (cur + 1) + " / " + urls.length; }
    }
    thumbs.forEach(function (b, k) { b.addEventListener("click", function () { show(k); }); });
    var prev = g.querySelector("[data-gallery-prev]"), next = g.querySelector("[data-gallery-next]");
    if (prev) prev.addEventListener("click", function () { show(cur - 1); });
    if (next) next.addEventListener("click", function () { show(cur + 1); });

    /* Lightbox */
    var box, lbImg, lbCount;
    function openLightbox() {
      if (!box) {
        box = document.createElement("div");
        box.className = "rn-lightbox";
        box.setAttribute("role", "dialog");
        box.setAttribute("aria-modal", "true");
        box.innerHTML =
          '<button type="button" class="lb-btn lb-close" aria-label="' + t("Close") + '"><i class="bi bi-x-lg"></i></button>' +
          (urls.length > 1 ? '<button type="button" class="lb-btn lb-prev" aria-label="' + t("Previous photo") + '"><i class="bi bi-chevron-left"></i></button><button type="button" class="lb-btn lb-next" aria-label="' + t("Next photo") + '"><i class="bi bi-chevron-right"></i></button><span class="lb-count"></span>' : "") +
          '<img alt="">';
        document.body.appendChild(box);
        lbImg = box.querySelector("img");
        lbCount = box.querySelector(".lb-count");
        box.querySelector(".lb-close").addEventListener("click", closeLightbox);
        box.addEventListener("click", function (e) { if (e.target === box) closeLightbox(); });
        lbImg.addEventListener("click", function () { lbImg.classList.toggle("zoomed"); lbImg.style.transform = lbImg.classList.contains("zoomed") ? "scale(1.8)" : ""; });
        var lp = box.querySelector(".lb-prev"), ln = box.querySelector(".lb-next");
        if (lp) lp.addEventListener("click", function () { show(cur - 1); });
        if (ln) ln.addEventListener("click", function () { show(cur + 1); });
      }
      box.style.display = "flex";
      show(cur);
      document.body.style.overflow = "hidden";
    }
    function closeLightbox() { if (box) { box.style.display = "none"; document.body.style.overflow = ""; } }
    var opener = g.querySelector("[data-gallery-open]");
    if (opener) opener.addEventListener("click", openLightbox);
    main.addEventListener("click", openLightbox);
    main.style.cursor = "zoom-in";

    document.addEventListener("keydown", function (e) {
      var open = box && box.style.display !== "none";
      if (!open && !g.contains(document.activeElement)) return;
      if (e.key === "ArrowLeft") show(cur - 1);
      else if (e.key === "ArrowRight") show(cur + 1);
      else if (e.key === "Escape" && open) closeLightbox();
    });
    /* Swipe on the main image / lightbox */
    var x0 = null;
    function swipeStart(e) { x0 = e.touches ? e.touches[0].clientX : null; }
    function swipeEnd(e) { if (x0 === null) return; var dx = (e.changedTouches ? e.changedTouches[0].clientX : 0) - x0; if (Math.abs(dx) > 40) show(cur + (dx < 0 ? 1 : -1)); x0 = null; }
    [g.querySelector(".gallery-main")].forEach(function (el) { if (el) { el.addEventListener("touchstart", swipeStart, { passive: true }); el.addEventListener("touchend", swipeEnd); } });
  }

  /* Favourites: toggle in place with no page reload (so the scroll position is kept). Falls back to the
     normal form post when fetch is unavailable or the request fails. */
  function favourites() {
    document.addEventListener("submit", function (e) {
      var f = e.target;
      if (!f.matches("form[action*='/favourite'], form[action*='/favourites/'][action*='/remove']")) return;
      if (!window.fetch) return; // let the normal post happen
      var isRemovePage = /\/favourites\/\d+\/remove$/.test(f.getAttribute("action"));
      e.preventDefault();
      var btn = f.querySelector("button");
      var token = f.querySelector("input[name='__RequestVerificationToken']");
      var body = new FormData();
      if (token) body.append("__RequestVerificationToken", token.value);
      fetch(f.getAttribute("action"), { method: "POST", body: body, headers: { "X-Requested-With": "fetch", "Accept": "application/json" }, credentials: "same-origin" })
        .then(function (r) { return r.ok ? r.json() : Promise.reject(); })
        .then(function (j) {
          if (isRemovePage) { var card = f.closest(".col"); if (card) card.remove(); if (!document.querySelector(".item-card")) location.reload(); return; }
          var on = !!j.favourited;
          var icon = btn.querySelector("i");
          if (f.closest(".item-card")) { // browse card
            btn.setAttribute("aria-pressed", on ? "true" : "false");
            btn.classList.toggle("is-on", on);
            if (icon) icon.className = "bi bi-heart" + (on ? "-fill" : "");
          } else { // item page heart
            btn.setAttribute("aria-pressed", on ? "true" : "false");
            if (icon) icon.className = "bi bi-heart" + (on ? "-fill text-danger" : "");
          }
        })
        .catch(function () { f.submit(); });
    });
  }

  /* Lightweight rich-text editor (no external library — strict CSP). Upgrades <textarea data-rich> into a
     formatting toolbar over a contenteditable box, syncing HTML back to the hidden textarea so the normal
     form post still carries it. The server re-sanitises to an allow-list on save, so only safe tags survive.
     With JavaScript off, the plain textarea is used as-is. */
  var RT = {
    "Bold": "غامق", "Italic": "مائل", "Underline": "تحته خط", "Heading": "عنوان", "Subheading": "عنوان فرعي",
    "Bulleted list": "قائمة نقطية", "Numbered list": "قائمة رقمية", "Quote": "اقتباس", "Add link": "إضافة رابط",
    "Remove link": "إزالة الرابط", "Clear formatting": "مسح التنسيق", "Enter the link address (https:// or /path):": "أدخل عنوان الرابط (https:// أو /مسار):"
  };
  function rtt(en) { return AR && RT[en] ? RT[en] : en; }
  function richText() {
    var areas = document.querySelectorAll("textarea[data-rich]");
    if (!areas.length) return;
    try { document.execCommand("defaultParagraphSeparator", false, "p"); } catch (x) { }
    areas.forEach(function (ta) {
      var wrap = document.createElement("div");
      wrap.className = "rte";
      var bar = document.createElement("div");
      bar.className = "rte-bar";
      var ed = document.createElement("div");
      ed.className = "rte-area form-control";
      ed.contentEditable = "true";
      ed.setAttribute("role", "textbox");
      ed.setAttribute("aria-multiline", "true");
      if (ta.getAttribute("dir")) ed.setAttribute("dir", ta.getAttribute("dir"));
      ed.innerHTML = ta.value || "";
      var tools = [
        ["bold", "type-bold", "Bold"], ["italic", "type-italic", "Italic"], ["underline", "type-underline", "Underline"], ["|"],
        ["h2", "type-h2", "Heading"], ["h3", "type-h3", "Subheading"], ["|"],
        ["ul", "list-ul", "Bulleted list"], ["ol", "list-ol", "Numbered list"], ["quote", "quote", "Quote"], ["|"],
        ["link", "link-45deg", "Add link"], ["unlink", "link-45deg", "Remove link"], ["clear", "eraser", "Clear formatting"]
      ];
      tools.forEach(function (tdef) {
        if (tdef[0] === "|") { var sep = document.createElement("span"); sep.className = "rte-sep"; bar.appendChild(sep); return; }
        var btn = document.createElement("button");
        btn.type = "button";
        btn.className = "rte-btn";
        btn.title = rtt(tdef[2]);
        btn.setAttribute("aria-label", rtt(tdef[2]));
        btn.innerHTML = '<i class="bi bi-' + tdef[1] + '"></i>';
        btn.addEventListener("click", function () { exec(tdef[0]); });
        bar.appendChild(btn);
      });
      function exec(cmd) {
        ed.focus();
        try {
          if (cmd === "bold" || cmd === "italic" || cmd === "underline") document.execCommand(cmd, false, null);
          else if (cmd === "h2") document.execCommand("formatBlock", false, "H2");
          else if (cmd === "h3") document.execCommand("formatBlock", false, "H3");
          else if (cmd === "quote") document.execCommand("formatBlock", false, "BLOCKQUOTE");
          else if (cmd === "ul") document.execCommand("insertUnorderedList", false, null);
          else if (cmd === "ol") document.execCommand("insertOrderedList", false, null);
          else if (cmd === "unlink") document.execCommand("unlink", false, null);
          else if (cmd === "clear") { document.execCommand("removeFormat", false, null); document.execCommand("formatBlock", false, "P"); }
          else if (cmd === "link") {
            var url = window.prompt(rtt("Enter the link address (https:// or /path):"), "https://");
            if (url && (/^https?:\/\//i.test(url) || url.charAt(0) === "/")) document.execCommand("createLink", false, url);
          }
        } catch (x) { }
        sync();
      }
      function sync() { ta.value = ed.innerHTML.replace(/<div>/gi, "<p>").replace(/<\/div>/gi, "</p>"); }
      ed.addEventListener("input", sync);
      ed.addEventListener("blur", sync);
      if (ta.form) ta.form.addEventListener("submit", sync);
      ta.style.display = "none";
      ta.setAttribute("aria-hidden", "true");
      ta.tabIndex = -1;
      ta.required = false; // a hidden required field can't be focused for the browser's validation bubble; the server validates
      if (ta.getAttribute("placeholder")) ed.setAttribute("data-placeholder", ta.getAttribute("placeholder"));
      wrap.appendChild(bar);
      wrap.appendChild(ed);
      ta.parentNode.insertBefore(wrap, ta.nextSibling);
    });
  }

  /* Theme & branding editor (admin): live preview as colours change, image previews on upload, and a
     palette suggested from the uploaded logo (sampled client-side on a canvas). QA F-06. */
  function themeEditor() {
    var root = document.querySelector("[data-theme-editor]");
    if (!root) return;
    var preview = document.querySelector("[data-theme-preview]");
    var colors = { primary: "--rn-forest", dark: "--rn-forest-2", accent: "--rn-gold" };
    function input(role) { return root.querySelector('[data-theme-color="' + role + '"]'); }
    function applyPreview() {
      if (!preview) return;
      Object.keys(colors).forEach(function (role) { var el = input(role); if (el) preview.style.setProperty(colors[role], el.value); });
      var font = root.querySelector("[data-theme-font]");
      var map = { Modern: '"Segoe UI",system-ui,sans-serif', Classic: 'Georgia,serif', Rounded: '"Trebuchet MS",system-ui,sans-serif' };
      preview.style.fontFamily = font && map[font.value] ? map[font.value] : "";
    }
    root.addEventListener("input", function (e) { if (e.target.matches("[data-theme-color],[data-theme-font]")) applyPreview(); });

    function hex(n) { return ("0" + Math.max(0, Math.min(255, Math.round(n))).toString(16)).slice(-2); }
    function toHex(r, g, b) { return "#" + hex(r) + hex(g) + hex(b); }
    function darken(r, g, b, f) { return [r * (1 - f), g * (1 - f), b * (1 - f)]; }
    function showHex(role) { var el = input(role), out = root.querySelector('[data-theme-hex="' + role + '"]'); if (el && out) out.textContent = el.value.toUpperCase(); }
    function setColor(role, rgb) { var el = input(role); if (el) { el.value = toHex(rgb[0], rgb[1], rgb[2]); showHex(role); markSwatches(); } }
    root.addEventListener("input", function (e) { if (e.target.matches("[data-theme-color]")) { showHex(e.target.getAttribute("data-theme-color")); markSwatches(); } });

    // Palette strip: the dominant colours found in the logo, each clickable to assign to the selected role.
    var paletteBox = root.querySelector("[data-logo-palette]"), swatchBox = root.querySelector("[data-logo-swatches]");
    function roleOf(hexValue) {
      var roles = [];
      Object.keys(colors).forEach(function (role) { var el = input(role); if (el && el.value.toLowerCase() === hexValue.toLowerCase()) roles.push(role === "dark" ? "dark" : role); });
      return roles;
    }
    function markSwatches() {
      if (!swatchBox) return;
      swatchBox.querySelectorAll(".swatch").forEach(function (s) {
        var roles = roleOf(s.getAttribute("data-hex")), tag = s.querySelector(".role");
        if (tag) tag.textContent = roles.length ? roles.join(" + ") : "";
      });
    }
    function renderPalette(list) {
      if (!paletteBox || !swatchBox) return;
      swatchBox.innerHTML = "";
      list.slice(0, 8).forEach(function (c) {
        var h = toHex(c.r, c.g, c.b);
        var btn = document.createElement("button");
        btn.type = "button"; btn.className = "swatch"; btn.setAttribute("data-hex", h); btn.title = "Use " + h.toUpperCase();
        var dot = document.createElement("i"); dot.style.background = h;
        var code = document.createElement("span"); code.textContent = h.toUpperCase();
        var role = document.createElement("span"); role.className = "role";
        btn.appendChild(dot); btn.appendChild(code); btn.appendChild(role);
        btn.addEventListener("click", function () {
          var sel = root.querySelector('input[name="paletteRole"]:checked');
          var target = sel ? sel.value : "primary";
          setColor(target, [c.r, c.g, c.b]);
          if (target === "primary") setColor("dark", darken(c.r, c.g, c.b, 0.2));
          applyPreview();
        });
        swatchBox.appendChild(btn);
      });
      paletteBox.hidden = list.length === 0;
      markSwatches();
    }
    function turnOnTheme() { var sw = root.querySelector("#customTheme"); if (sw && !sw.checked) sw.checked = true; }

    function extract(img, fromUpload) {
      try {
        var c = document.createElement("canvas"), n = 48;
        c.width = n; c.height = n;
        var ctx = c.getContext("2d");
        ctx.drawImage(img, 0, 0, n, n);
        var data = ctx.getImageData(0, 0, n, n).data;
        var buckets = {};
        for (var i = 0; i < data.length; i += 4) {
          var r = data[i], g = data[i + 1], b = data[i + 2], a = data[i + 3];
          if (a < 128) continue;
          var mx = Math.max(r, g, b), mn = Math.min(r, g, b);
          if (mx > 240 && mn > 240) continue; // near white
          if (mx < 24) continue;              // near black
          var key = (Math.round(r / 32)) + "," + (Math.round(g / 32)) + "," + (Math.round(b / 32));
          var bk = buckets[key] || (buckets[key] = { r: 0, g: 0, b: 0, n: 0, sat: mx - mn });
          bk.r += r; bk.g += g; bk.b += b; bk.n++;
        }
        var list = Object.keys(buckets).map(function (k) { var x = buckets[k]; return { r: x.r / x.n, g: x.g / x.n, b: x.b / x.n, n: x.n, sat: x.sat }; });
        if (!list.length) return;
        list.sort(function (a, b) { return (b.n * (1 + b.sat / 128)) - (a.n * (1 + a.sat / 128)); });
        var primary = list[0];
        setColor("primary", [primary.r, primary.g, primary.b]);
        setColor("dark", darken(primary.r, primary.g, primary.b, 0.2));
        // Accent: the next bucket whose hue differs most from the primary, else a brightened primary.
        var accent = null, best = -1;
        for (var j = 1; j < Math.min(list.length, 8); j++) {
          var d = Math.abs(list[j].r - primary.r) + Math.abs(list[j].g - primary.g) + Math.abs(list[j].b - primary.b);
          if (d > best && list[j].sat > 20) { best = d; accent = list[j]; }
        }
        setColor("accent", accent ? [accent.r, accent.g, accent.b] : [Math.min(255, primary.r + 60), Math.min(255, primary.g + 50), Math.min(255, primary.b + 20)]);
        renderPalette(list);
        if (fromUpload) turnOnTheme();
        applyPreview();
      } catch (x) { /* cross-origin or decode issue: leave colours as they are */ }
    }

    function showPreview(field, url) {
      root.querySelectorAll('[data-logo-preview="' + field + '"]').forEach(function (img) { img.src = url; });
      if (field === "logo") { var hdr = document.querySelector('[data-logo-preview="logo-header"]'); if (hdr) hdr.src = url; }
      var empty = root.querySelector('[data-logo-preview-empty="' + field + '"]');
      if (empty) { var im = document.createElement("img"); im.src = url; im.alt = ""; im.setAttribute("data-logo-preview", field); empty.replaceWith(im); }
    }
    root.addEventListener("change", function (e) {
      if (e.target.type !== "file" || !e.target.files || !e.target.files[0]) return;
      var f = e.target.files[0], url = URL.createObjectURL(f);
      showPreview(e.target.id, url);
      if (e.target.hasAttribute("data-logo-source")) {
        // New logo: read its colours, fill the three fields, show the palette and switch the custom theme on.
        var img = new Image();
        img.onload = function () { extract(img, true); };
        img.src = url;
      }
    });
    var suggest = root.querySelector("[data-suggest-from-logo]");
    if (suggest) suggest.addEventListener("click", function () {
      var src = document.querySelector('[data-logo-preview="logo"]') || document.querySelector('[data-logo-preview="logo-header"]');
      if (!src || !src.src) return;
      var img = new Image(); img.onload = function () { extract(img, false); }; img.src = src.src;
    });
    Object.keys(colors).forEach(showHex);
    applyPreview();
  }

  document.addEventListener("DOMContentLoaded", function () {
    charts();
    calendars();
    quotes();
    rememberTabs();
    smartSticky();
    bookingDates();
    gallery();
    favourites();
    richText();
    themeEditor();
    document.querySelectorAll("[data-toggle-target]").forEach(toggleTarget);
    var active = document.querySelector(".sb-link.active");
    if (active && active.scrollIntoView) active.scrollIntoView({ block: "nearest" });
  });
})();
