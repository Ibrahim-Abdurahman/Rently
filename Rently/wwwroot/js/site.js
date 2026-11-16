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
    "Copied": "تم النسخ", "Reservation": "محجوز مؤقتاً", "Booking": "محجوز"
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
      var money = function (v) { return cfg.money ? "AED " + Number(v).toLocaleString("en-US", { maximumFractionDigits: 0 }) : Number(v).toLocaleString("en-US"); };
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

  document.addEventListener("DOMContentLoaded", function () {
    charts();
    calendars();
    quotes();
    rememberTabs();
    smartSticky();
    bookingDates();
    document.querySelectorAll("[data-toggle-target]").forEach(toggleTarget);
    var active = document.querySelector(".sb-link.active");
    if (active && active.scrollIntoView) active.scrollIntoView({ block: "nearest" });
  });
})();
