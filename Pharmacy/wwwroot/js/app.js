/* Pharmacy Management System - web UI (plain JavaScript, no external libraries) */
(() => {
  'use strict';

  // ------------------------------------------------------------------ constants
  const API = '/api';
  const SHOP_NAME = 'Ali Pharmacy';
  const COUNTER_ONLY = false; // true = hide the online shop and customer registration (counter only)
  const TOKEN_KEY = 'pharmacy.token';
  const ROLE_CLAIM = 'http://schemas.microsoft.com/ws/2008/06/identity/claims/role';
  const NAME_CLAIM = 'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name';

  const state = { token: null, roles: [], userName: '', fullName: '', address: '', exp: 0 };
  const cart = new Map(); // medicineId -> { id, name, price, rx, max, qty }
  const hasRole = (r) => state.roles.includes(r);
  const isAdmin = () => hasRole('ADMIN');
  const isManager = () => hasRole('ADMIN') || hasRole('PHARMACIST');
  const hasAny = (list) => list.some((r) => state.roles.includes(r));
  const SELLERS = ['ADMIN', 'PHARMACIST', 'CASHIER'];
  const INV = ['ADMIN', 'PHARMACIST', 'INVENTORY'];
  const FINANCE = ['ADMIN', 'PHARMACIST', 'ACCOUNTANT'];
  const MONEY = ['ADMIN', 'PHARMACIST', 'CASHIER', 'ACCOUNTANT'];
  const SUPP_VIEW = ['ADMIN', 'PHARMACIST', 'INVENTORY', 'ACCOUNTANT'];
  const STAFF_ALL = ['ADMIN', 'PHARMACIST', 'CASHIER', 'INVENTORY', 'ACCOUNTANT'];
  const isStaff = () => hasAny(STAFF_ALL);

  // shop details, tax and alert limits (loaded from the server after login)
  const settings = { shopName: SHOP_NAME, address: '', phone: '', taxPercent: 0, lowStockThreshold: 10, expiryAlertDays: 90, receiptFooter: '', paymentInfo: '' };
  function applySettings(v) {
    if (!v) return;
    Object.assign(settings, v);
    $$('.hero-name').forEach((el) => { el.textContent = settings.shopName; });
  }

  // ------------------------------------------------------------------ helpers
  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
  const view = () => $('#view');

  const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => (
    { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]
  ));
  const money = (n) => 'Rs ' + Number(n || 0).toLocaleString(undefined, { maximumFractionDigits: 2 });
  const fmtDate = (d) => (d ? String(d).slice(0, 10) : '-');
  const fmtDateTime = (d) => (d ? String(d).replace('T', ' ').slice(0, 16) : '-');

  function daysUntil(dateStr) {
    const d = new Date(String(dateStr).slice(0, 10) + 'T00:00:00');
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    return Math.round((d - today) / 86400000);
  }

  const storage = {
    get() { try { return localStorage.getItem(TOKEN_KEY); } catch { return null; } },
    set(v) { try { localStorage.setItem(TOKEN_KEY, v); } catch { /* ignore */ } },
    del() { try { localStorage.removeItem(TOKEN_KEY); } catch { /* ignore */ } },
  };

  function parseJwt(token) {
    try {
      const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
      const json = decodeURIComponent(atob(payload).split('')
        .map((c) => '%' + ('00' + c.charCodeAt(0).toString(16)).slice(-2)).join(''));
      return JSON.parse(json);
    } catch { return null; }
  }

  function toast(message, type = '') {
    const el = document.createElement('div');
    el.className = 'toast ' + type;
    el.textContent = message;
    $('#toast-root').appendChild(el);
    setTimeout(() => el.remove(), type === 'error' ? 5500 : 3200);
  }

  // ------------------------------------------------------------------ API
  class ApiError extends Error {
    constructor(status, message) { super(message); this.status = status; }
  }

  function extractMessage(status, data) {
    if (typeof data === 'string') {
      const t = data.trim();
      // raw database / server errors are never shown to the user
      if (/REFERENCE constraint|FOREIGN KEY/i.test(t)) return 'This record is already used in other records (for example in bills or orders), so it cannot be deleted. Please make it inactive or block it instead.';
      if (/DbUpdateException|SqlException|SqlClient|EntityFrameworkCore|Microsoft\.|System\./i.test(t)) return 'Something went wrong while saving. Please try again.';
      if (t && !t.startsWith('<')) return t.length > 300 ? t.slice(0, 300) + '...' : t;
    } else if (data && typeof data === 'object') {
      if (data.errors && typeof data.errors === 'object') {
        return Object.values(data.errors).flat().join(' ');
      }
      if (data.title) return data.title;
      if (data.message) return data.message;
    }
    if (status === 403) return 'You do not have permission for this action.';
    if (status === 404) return 'Not found.';
    if (status === 409) return 'This action conflicts with existing data.';
    if (status >= 500) return 'Server error. Please try again.';
    return 'Request failed (' + status + ').';
  }

  async function api(path, { method = 'GET', body } = {}) {
    const headers = { Accept: 'application/json' };
    if (state.token) headers.Authorization = 'Bearer ' + state.token;
    const isForm = typeof FormData !== 'undefined' && body instanceof FormData;
    if (body !== undefined && !isForm) headers['Content-Type'] = 'application/json';

    let res;
    try {
      res = await fetch(API + path, {
        method, headers, body: body === undefined ? undefined : (isForm ? body : JSON.stringify(body)),
      });
    } catch {
      throw new ApiError(0, 'Cannot reach the server. Is the application running?');
    }

    const text = await res.text();
    let data = text;
    try { data = text ? JSON.parse(text) : null; } catch { /* plain text */ }

    if (res.status === 401 && state.token) {
      logout('Your session has expired. Please log in again.');
      throw new ApiError(401, 'Unauthorized');
    }
    if (!res.ok) throw new ApiError(res.status, extractMessage(res.status, data));
    return data;
  }

  // Lists: the API answers 404 when a list is empty, treat that as "no rows".
  async function apiList(path) {
    try {
      const data = await api(path);
      return Array.isArray(data) ? data : [];
    } catch (e) {
      if (e.status === 404) return [];
      throw e;
    }
  }

  // ------------------------------------------------------------------ session
  function setSession(token) {
    const claims = parseJwt(token);
    if (!claims || !claims.exp || claims.exp * 1000 <= Date.now()) return false;
    state.token = token;
    state.exp = claims.exp;
    state.roles = [].concat(claims[ROLE_CLAIM] || []);
    state.userName = claims[NAME_CLAIM] || '';
    state.fullName = [claims.FirstName, claims.LastName].filter(Boolean).join(' ') || state.userName;
    state.address = claims.Addres || '';
    return true;
  }

  function logout(message) {
    storage.del();
    Object.assign(state, { token: null, roles: [], userName: '', fullName: '', address: '', exp: 0 });
    cart.clear();
    closeAllModals();
    showAuth();
    if (message) toast(message);
  }

  setInterval(() => {
    if (state.token && Date.now() >= state.exp * 1000) logout('Your session has expired. Please log in again.');
  }, 15000);

  // ------------------------------------------------------------------ UI building blocks
  function table(cols, rows, emptyText = 'Nothing to show yet.') {
    if (!rows || !rows.length) return '<div class="empty">' + esc(emptyText) + '</div>';
    const head = cols.map((c) => '<th class="' + (c.cls || '') + '">' + esc(c.h) + '</th>').join('');
    const body = rows.map((r) => '<tr>' + cols.map((c) =>
      '<td class="' + (c.cls || '') + '">' + c.cell(r) + '</td>').join('') + '</tr>').join('');
    return '<div class="table-wrap"><table><thead><tr>' + head + '</tr></thead><tbody>' + body + '</tbody></table></div>';
  }

  const badge = (text, kind) => '<span class="badge ' + kind + '">' + esc(text) + '</span>';

  function expiryBadge(days) {
    if (days < 0) return badge('Expired', 'danger');
    if (days <= 30) return badge(days + ' days', 'danger');
    if (days <= 90) return badge(days + ' days', 'warn');
    return badge(days + ' days', 'ok');
  }

  function pageHead(title, actionsHtml = '') {
    return '<div class="page-head"><h3>' + esc(title) + '</h3><div class="page-actions">' + actionsHtml + '</div></div>';
  }

  function paintLoading() { view().innerHTML = '<div class="loading">Loading...</div>'; }

  function closeAllModals() { $('#modal-root').innerHTML = ''; }

  function modal({ title, body, submitText = 'Save', onSubmit, wide = false, hideFooter = false }) {
    const wrap = document.createElement('div');
    wrap.className = 'modal-backdrop';
    wrap.innerHTML =
      '<div class="modal ' + (wide ? 'wide' : '') + '" role="dialog" aria-modal="true">' +
        '<div class="modal-head"><h3>' + esc(title) + '</h3>' +
          '<button type="button" class="icon-btn" data-close aria-label="Close">&times;</button></div>' +
        '<form class="modal-body">' + body +
          '<div class="form-error" hidden></div>' +
          (hideFooter ? '' :
            '<div class="modal-foot">' +
              '<button type="button" class="btn ghost" data-close>Cancel</button>' +
              '<button type="submit" class="btn primary">' + esc(submitText) + '</button>' +
            '</div>') +
        '</form></div>';
    $('#modal-root').appendChild(wrap);

    const close = () => wrap.remove();
    wrap.addEventListener('mousedown', (e) => { if (e.target === wrap) close(); });
    $$('[data-close]', wrap).forEach((b) => b.addEventListener('click', close));

    const form = $('form', wrap);
    const errBox = $('.form-error', wrap);
    form.addEventListener('submit', async (e) => {
      e.preventDefault();
      if (!onSubmit) return;
      const submit = $('button[type=submit]', form);
      errBox.hidden = true;
      if (submit) submit.disabled = true;
      try {
        await onSubmit(form);
        close();
      } catch (err) {
        errBox.textContent = err.message || 'Something went wrong.';
        errBox.hidden = false;
      } finally {
        if (submit) submit.disabled = false;
      }
    });
    const first = $('input, select, textarea', form);
    if (first) first.focus();
    return { close, form, wrap };
  }

  function confirmBox(message, confirmText = 'Delete') {
    return new Promise((resolve) => {
      let answered = false;
      const m = modal({
        title: 'Please confirm',
        body: '<p style="margin:0">' + esc(message) + '</p>',
        submitText: confirmText,
        onSubmit: async () => { answered = true; resolve(true); },
      });
      // resolve(false) when the dialog is closed without confirming
      const observer = new MutationObserver(() => {
        if (!document.body.contains(m.wrap)) {
          observer.disconnect();
          if (!answered) resolve(false);
        }
      });
      observer.observe($('#modal-root'), { childList: true });
    });
  }

  // runs fn, shows an error toast when it fails
  async function attempt(fn, errorPrefix = '') {
    try { return await fn(); } catch (e) {
      if (e.status !== 401) toast((errorPrefix ? errorPrefix + ' ' : '') + e.message, 'error');
      return undefined;
    }
  }

  // ------------------------------------------------------------------ views: dashboard
  async function viewDashboard(live) {
    paintLoading();
    const canInv = hasAny(INV);
    const canFin = hasAny(FINANCE);
    const [d, expiring, low, profit, top, waitingOnline] = await Promise.all([
      api('/Dashboard'),
      canInv ? safeList('/Stock/expiring?days=' + settings.expiryAlertDays) : canFin ? safeList('/Reports/expiry') : Promise.resolve(null),
      canInv ? safeList('/Stock/low') : canFin ? safeList('/Reports/low-stock') : Promise.resolve(null),
      canFin ? api('/Reports/profit').catch(() => null) : Promise.resolve(null),
      canFin ? safeList('/Reports/top-medicines') : Promise.resolve(null),
      allowed('onlineorders') && !COUNTER_ONLY ? safeList('/Orders?status=Placed') : Promise.resolve(null),
    ]);
    if (!live()) return;

    const stockPage = allowed('stock') ? 'stock' : 'reports';
    const stat = (label, value, cls = '', go = '') => {
      const dest = go && allowed(go) ? go : '';
      return '<div class="stat ' + cls + (dest ? ' clickable' : '') + '"' + (dest ? ' data-go="' + dest + '" title="Open ' + esc(routes[dest].title) + '"' : '') +
        '><span>' + esc(label) + '</span><strong>' + value + '</strong></div>';
    };
    const maxSales = Math.max(1, ...d.last7Days.map((x) => x.sales));
    const bars = d.last7Days.map((x) =>
      '<div class="bar-col" title="' + esc(x.date) + ': ' + money(x.sales) + ' (' + x.bills + ' bills)">' +
        '<div class="bar" style="height:' + Math.round((x.sales / maxSales) * 100) + '%"></div>' +
        '<span>' + esc(x.date.slice(5)) + '</span></div>').join('');

    view().innerHTML =
      '<div class="stats">' +
        stat("Today's sales", money(d.todaySales), '', 'orders') +
        stat('Total bills today', d.todayBills, '', 'orders') +
        (waitingOnline ? stat('Online orders waiting', waitingOnline.filter((o) => !o.isWalkIn).length, waitingOnline.some((o) => !o.isWalkIn) ? 'warn' : '', 'onlineorders') : '') +
        stat('Low stock items', d.lowStockItems, d.lowStockItems ? 'warn' : '', stockPage) +
        stat('Near expiry batches', d.nearExpiryBatches, d.nearExpiryBatches ? 'warn' : '', stockPage) +
        stat('Out of stock', d.outOfStockItems, d.outOfStockItems ? 'warn' : '', stockPage) +
        stat('Expired batches', d.expiredBatches, d.expiredBatches ? 'danger' : '', stockPage) +
        stat('Medicines in catalog', d.medicinesInCatalog, '', 'medicines') +
      '</div>' +
      (profit ? '<div class="stats">' +
        stat('Sales (last 30 days)', money(profit.sales)) +
        stat('Net profit (last 30 days)', money(profit.netProfit), profit.netProfit < 0 ? 'danger' : '') +
        stat('Expenses (last 30 days)', money(profit.expenses)) + '</div>' : '') +
      '<div class="card"><h3>Sales - last 7 days</h3><div class="bars">' + bars + '</div></div>' +
      ((top && top.length) ? '<div class="card"><h3>Top selling medicines (last 30 days)</h3>' + (() => {
        const rows8 = top.slice(0, 8);
        const mx = Math.max(1, ...rows8.map((r) => r.quantity));
        return rows8.map((r) => '<div class="hbar"><span class="hb-name">' + esc(r.medicine) + '</span>' +
          '<div class="hb-track"><div class="hb-fill" style="width:' + Math.max(2, Math.round((r.quantity / mx) * 100)) + '%"></div></div>' +
          '<span class="hb-val">' + r.quantity + ' <span class="muted">(' + money(r.revenue) + ')</span></span></div>').join('');
      })() + '</div>' : '') +
      (expiring === null ? '' : '<div class="card flush"><div style="padding:16px 18px 0"><h3>Expired and expiring batches (next ' + settings.expiryAlertDays + ' days)</h3></div>' +
        table([
          { h: 'Medicine', cell: (b) => esc(b.medicineName) },
          { h: 'Batch', cell: (b) => esc(b.batchNo) },
          { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) },
          { h: 'Left', cell: (b) => expiryBadge(b.daysToExpiry) },
          { h: 'Qty', cls: 'num', cell: (b) => b.quantityRemaining },
        ], expiring, 'No batches are close to expiry.') +
      '</div>') +
      (low === null ? '' : '<div class="card flush"><div style="padding:16px 18px 0"><h3>Low stock medicines (' + settings.lowStockThreshold + ' or less) - reorder these</h3></div>' +
        table([
          { h: 'Medicine', cell: (s) => esc(s.medicineName) },
          { h: 'Available', cls: 'num', cell: (s) => s.availableQuantity },
          { h: 'Nearest expiry', cell: (s) => fmtDate(s.nearestExpiry) },
        ], low, 'All medicines are well stocked.') +
      '</div>');
    view().onclick = (e) => {
      const c = e.target.closest('[data-go]');
      if (c) location.hash = '#/' + c.dataset.go;
    };
  }

  // ------------------------------------------------------------------ views: medicine catalog
  const DOSAGE_FORMS = ['Tablet', 'Capsule', 'Syrup', 'Suspension', 'Injection', 'Drops', 'Cream', 'Ointment', 'Gel', 'Inhaler', 'Solution', 'Sachet', 'Suppository'];

  async function viewMedicines(live) {
    paintLoading();
    let meds = [], cats = [], makers = [], stock = [];
    let q = '';
    let statusFilter = 'all';

    async function load() {
      [meds, cats, makers, stock] = await Promise.all([
        apiList('/Medicines'), apiList('/Categories'), apiList('/Manufacturers'), apiList('/Stock'),
      ]);
      if (!live()) return;
      paint();
    }

    const categoryName = (id) => (cats.find((x) => x.categoryId === id) || {}).name || '-';
    const makerName = (id) => (makers.find((x) => x.id === id) || {}).name || '';

    function drawTable() {
      const needle = q.trim().toLowerCase();
      const stockMap = new Map(stock.map((s) => [s.medicineId, s]));
      const rows = meds.filter((m) => {
        if (statusFilter === 'active' && !m.isActive) return false;
        if (statusFilter === 'inactive' && m.isActive) return false;
        if (!needle) return true;
        return [m.name, m.genericName, m.barcode, makerName(m.manufacturerId), categoryName(m.categoryId)]
          .some((v) => String(v || '').toLowerCase().includes(needle));
      });

      $('#med-table').innerHTML = table([
        { h: 'Medicine', cell: (m) => '<strong>' + esc(m.name) + '</strong>' + (m.requiresPrescription ? ' ' + badge('Rx', 'info') : '') +
          '<div class="muted">' + esc([m.strength, m.dosageForm, m.packSize].filter(Boolean).join(' · ')) + '</div>' },
        { h: 'Generic', cell: (m) => esc(m.genericName || '-') },
        { h: 'Company', cell: (m) => esc(makerName(m.manufacturerId) || '-') },
        { h: 'Category', cell: (m) => esc(categoryName(m.categoryId)) },
        { h: 'Barcode', cell: (m) => esc(m.barcode || '-') },
        { h: 'Price', cls: 'num', cell: (m) => money(m.price) },
        { h: 'In stock', cls: 'num', cell: (m) => {
          const s = stockMap.get(m.id);
          const qty = s ? s.availableQuantity : 0;
          return qty === 0 ? badge('0', 'danger') : qty <= 10 ? badge(qty, 'warn') : badge(qty, 'ok');
        } },
        { h: 'Status', cell: (m) => (m.isActive ? badge('Active', 'ok') : badge('Inactive', 'danger')) },
        { h: '', cls: 'actions', cell: (m) =>
          '<button class="btn ghost small" data-act="batches" data-id="' + m.id + '">Batches</button>' +
          '<button class="btn ghost small" data-act="label" data-id="' + m.id + '">Label</button>' +
          '<button class="btn ghost small" data-act="edit" data-id="' + m.id + '">Edit</button>' +
          '<button class="btn danger small" data-act="delete" data-id="' + m.id + '">Delete</button>' },
      ], rows, needle ? 'No medicine matches your search.' : 'The catalog is empty. Add a medicine, or use "Import from Excel" to load a full list.');
    }

    const IMPORT_TEMPLATE =
      'Name,Generic,Company,Category,Strength,Form,PackSize,Barcode,Price,Prescription,BatchNo,Expiry,Qty,Cost,SalePrice\r\n' +
      'Panadol 500mg,Paracetamol,GSK,Pain Relief,500mg,Tablet,10 tablets,,35,No,B1001,12/2027,100,28,35\r\n' +
      'Augmentin 625mg,Amoxicillin + Clavulanic acid,GSK,Antibiotic,625mg,Tablet,6 tablets,,650,Yes,A2002,06/2027,20,540,650\r\n' +
      'Brufen Syrup,Ibuprofen,Abbott,Pain Relief,100mg/5ml,Syrup,120 ml,,180,No,,,,,\r\n';

    function downloadTemplate() {
      const blob = new Blob(['﻿' + IMPORT_TEMPLATE], { type: 'text/csv;charset=utf-8' });
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = 'medicines-import-template.csv';
      document.body.appendChild(a);
      a.click();
      setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 500);
    }

    function showImportResult(r) {
      modal({
        title: 'Import finished', wide: true, hideFooter: true,
        body: '<div class="stats">' +
            '<div class="stat"><span>New medicines</span><strong>' + r.medicinesAdded + '</strong></div>' +
            '<div class="stat"><span>Already in catalog</span><strong>' + r.medicinesExisting + '</strong></div>' +
            '<div class="stat"><span>Stock batches added</span><strong>' + r.batchesAdded + '</strong></div>' +
            '<div class="stat ' + (r.rowsWithErrors ? 'warn' : '') + '"><span>Rows skipped</span><strong>' + r.rowsWithErrors + '</strong></div>' +
          '</div>' +
          (r.errors && r.errors.length
            ? '<h4>Rows that need fixing</h4><div style="max-height:220px;overflow:auto;font-size:13px;line-height:1.7">' +
              r.errors.map((e) => '<div>' + esc(e) + '</div>').join('') + '</div>' +
              '<p class="muted">Fix these rows in your file and import again. Rows that were fine are already saved and will not be duplicated.</p>'
            : '<p class="muted">All rows were imported.</p>') +
          '<div class="modal-foot"><button type="button" class="btn primary" data-close>Done</button></div>',
      });
    }

    function openImport() {
      modal({
        title: 'Import medicines from Excel / CSV', wide: true, submitText: 'Import',
        body: '<p class="muted" style="margin-top:0">1. Fill your medicines in Excel (columns like the template).<br>' +
          '2. Save the file. Both <b>Excel (.xlsx)</b> and <b>CSV</b> files work.<br>' +
          '3. Choose that file below and press Import.</p>' +
          '<p><button type="button" class="btn ghost" id="tpl-btn">Download template</button></p>' +
          '<p class="muted" style="font-size:13px">Required: <b>Name</b> and <b>Price</b> (for new medicines). Optional: Generic, Company, Category, Strength, Form, PackSize, Barcode, Prescription (Yes/No). ' +
          'To add opening stock in the same file also fill <b>Expiry</b> (like 12/2027) and <b>Qty</b>, and if you want <b>BatchNo</b>, <b>Cost</b>, <b>SalePrice</b>. ' +
          'Medicines that already exist are not duplicated.</p>' +
          '<label>Excel or CSV file<input type="file" name="file" accept=".xlsx,.csv,.txt" required></label>',
        onSubmit: async (f) => {
          const file = f.file.files[0];
          if (!file) throw new Error('Choose a file first.');
          let csv;
          if (/\.xlsx$/i.test(file.name)) csv = await xlsxToCsv(await file.arrayBuffer());
          else if (/\.xls$/i.test(file.name)) throw new Error('Old .xls files are not supported. In Excel use Save As and choose Excel Workbook (.xlsx).');
          else csv = await file.text();
          const r = await api('/Import/medicines', { method: 'POST', body: { csv } });
          setTimeout(() => showImportResult(r), 60);
          await load();
        },
      });
      const t = document.getElementById('tpl-btn');
      if (t) t.onclick = downloadTemplate;
    }

    function openLabels(m) {
      const code = m.barcode || ('2' + String(m.id).padStart(9, '0'));
      const dlg = modal({
        title: 'Barcode labels - ' + m.name, submitText: 'Print labels',
        body: '<p class="muted" style="margin-top:0">' + (m.barcode
            ? 'Barcode: <strong>' + esc(m.barcode) + '</strong>'
            : 'This medicine has no barcode yet. Printing will give it the code <strong>' + esc(code) + '</strong> and save it.') + '</p>' +
          '<div class="grid-2"><label>Number of labels<input name="count" type="number" min="1" max="200" value="12" required></label>' +
          '<label style="display:flex;gap:8px;align-items:center;margin-top:24px"><input type="checkbox" name="showPrice" checked> Show price on label</label></div>' +
          '<div style="margin-top:8px;max-width:220px">' + code128Svg(code, 40) + '<div class="muted" style="text-align:center">' + esc(code) + '</div></div>',
        onSubmit: async (f) => {
          const n = Math.min(200, Math.max(1, parseInt(f.count.value, 10) || 1));
          if (!m.barcode) {
            await api('/Medicines/' + m.id, { method: 'PUT', body: {
              name: m.name, genericName: m.genericName || null, manufacturerId: m.manufacturerId || null, categoryId: m.categoryId,
              strength: m.strength || null, dosageForm: m.dosageForm || null, packSize: m.packSize || null, barcode: code,
              price: m.price, description: m.description || m.name, requiresPrescription: !!m.requiresPrescription, isActive: m.isActive !== false,
            } });
            m.barcode = code;
          }
          const one = '<div class="label"><div class="lb-name">' + esc(m.name) + '</div>' +
            (f.showPrice.checked ? '<div class="lb-price">' + money(m.price) + '</div>' : '') +
            code128Svg(code, 40) + '<div class="lb-code">' + esc(code) + '</div></div>';
          const root = $('#print-root');
          root.innerHTML = '<div class="labels">' + one.repeat(n) + '</div>';
          setTimeout(() => {
            document.body.classList.add('printing');
            window.print();
            document.body.classList.remove('printing');
            root.innerHTML = '';
          }, 150);
          setTimeout(load, 400);
        },
      });
      return dlg;
    }

    function paint() {
      view().innerHTML =
        pageHead('Medicine catalog',
          '<input id="med-search" type="search" placeholder="Search name, generic, company or barcode" value="' + esc(q) + '">' +
          '<select id="med-status" style="min-width:120px"><option value="all">All</option><option value="active">Active</option><option value="inactive">Inactive</option></select>' +
          '<button class="btn ghost" data-act="import">Import from Excel</button>' +
          '<button class="btn primary" data-act="add">+ Add medicine</button>') +
        '<div class="card flush" id="med-table"></div>';
      $('#med-status').value = statusFilter;
      drawTable();
    }

    function form(m) {
      const catOptions = cats.map((c) =>
        '<option value="' + c.categoryId + '"' + (m && m.categoryId === c.categoryId ? ' selected' : '') + '>' + esc(c.name) + '</option>').join('');
      const makerOptions = '<option value="">- none -</option>' + makers.map((c) =>
        '<option value="' + c.id + '"' + (m && m.manufacturerId === c.id ? ' selected' : '') + '>' + esc(c.name) + '</option>').join('');
      const v = (x) => esc(m && m[x] != null ? m[x] : '');
      return '<div class="grid-2">' +
          '<label>Medicine name (brand)<input name="name" required maxlength="200" value="' + v('name') + '"></label>' +
          '<label>Generic name<input name="genericName" maxlength="200" value="' + v('genericName') + '"></label>' +
        '</div>' +
        '<div class="grid-2">' +
          '<label>Company / manufacturer<select name="manufacturerId">' + makerOptions + '</select></label>' +
          '<label>Category<select name="categoryId" required>' + catOptions + '</select></label>' +
        '</div>' +
        '<div class="grid-3">' +
          '<label>Strength<input name="strength" maxlength="50" placeholder="500mg" value="' + v('strength') + '"></label>' +
          '<label>Dosage form<input name="dosageForm" maxlength="50" list="dosage-forms" value="' + v('dosageForm') + '"></label>' +
          '<label>Pack size<input name="packSize" maxlength="50" placeholder="10 tablets" value="' + v('packSize') + '"></label>' +
        '</div>' +
        '<datalist id="dosage-forms">' + DOSAGE_FORMS.map((f) => '<option value="' + f + '">').join('') + '</datalist>' +
        '<div class="grid-2">' +
          '<label>Barcode<input name="barcode" maxlength="50" value="' + v('barcode') + '"></label>' +
          '<label>Sale price (per pack)<input name="price" type="number" min="0" step="0.01" required value="' + v('price') + '"></label>' +
        '</div>' +
        '<label>Notes (optional)<textarea name="description">' + v('description') + '</textarea></label>' +
        '<label style="display:flex;gap:8px;align-items:center"><input type="checkbox" name="requiresPrescription"' +
          (m && m.requiresPrescription ? ' checked' : '') + '> Prescription required</label>' +
        '<label style="display:flex;gap:8px;align-items:center"><input type="checkbox" name="isActive"' +
          (!m || m.isActive ? ' checked' : '') + '> Active (can be sold)</label>';
    }

    function readForm(f) {
      const name = f.name.value.trim();
      const generic = f.genericName.value.trim();
      const strength = f.strength.value.trim();
      const formName = f.dosageForm.value.trim();
      return {
        name,
        genericName: generic || null,
        manufacturerId: f.manufacturerId.value ? Number(f.manufacturerId.value) : null,
        categoryId: Number(f.categoryId.value),
        strength: strength || null,
        dosageForm: formName || null,
        packSize: f.packSize.value.trim() || null,
        barcode: f.barcode.value.trim() || null,
        price: Number(f.price.value),
        description: f.description.value.trim() || [generic, strength, formName].filter(Boolean).join(' ') || name,
        requiresPrescription: f.requiresPrescription.checked,
        isActive: f.isActive.checked,
      };
    }

    function openForm(m) {
      if (!cats.length) { toast('Create a category first.', 'error'); return; }
      modal({
        title: m ? 'Edit medicine' : 'Add medicine to catalog',
        wide: true,
        body: form(m),
        onSubmit: async (f) => {
          if (m) await api('/Medicines/' + m.id, { method: 'PUT', body: readForm(f) });
          else await api('/Medicines', { method: 'POST', body: readForm(f) });
          toast('Medicine saved.', 'ok');
          await load();
        },
      });
    }

    async function showBatches(m) {
      const batches = await attempt(() => apiList('/Stock/' + m.id + '/batches'));
      if (!batches) return;
      modal({
        title: 'Batches - ' + m.name,
        wide: true,
        hideFooter: true,
        body: table([
          { h: 'Batch no', cell: (b) => esc(b.batchNo) },
          { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) },
          { h: 'Left', cell: (b) => expiryBadge(b.daysToExpiry) },
          { h: 'Remaining', cls: 'num', cell: (b) => b.quantityRemaining },
          { h: 'Cost', cls: 'num', cell: (b) => money(b.costPrice) },
          { h: 'Sale price', cls: 'num', cell: (b) => money(b.salePrice) },
        ], batches, 'No stock batches for this medicine yet. Receive stock from Goods Receipts.'),
      });
    }

    view().onclick = async (e) => {
      const btn = e.target.closest('[data-act]');
      if (!btn) return;
      const m = meds.find((x) => String(x.id) === btn.dataset.id);
      if (btn.dataset.act === 'add') openForm(null);
      else if (btn.dataset.act === 'edit' && m) openForm(m);
      else if (btn.dataset.act === 'import') openImport();
      else if (btn.dataset.act === 'label' && m) openLabels(m);
      else if (btn.dataset.act === 'batches' && m) showBatches(m);
      else if (btn.dataset.act === 'delete' && m) {
        if (!(await confirmBox('Delete "' + m.name + '"? If it has stock or sales history, mark it Inactive instead.'))) return;
        const ok = await attempt(async () => { await api('/Medicines/' + m.id, { method: 'DELETE' }); return true; },
          'Could not delete. The medicine has stock or sales history; set it to Inactive instead.');
        if (ok) { toast('Medicine deleted.', 'ok'); await load(); }
      }
    };
    view().oninput = (e) => { if (e.target.id === 'med-search') { q = e.target.value; drawTable(); } };
    view().onchange = (e) => { if (e.target.id === 'med-status') { statusFilter = e.target.value; drawTable(); } };

    await load();
  }

  // ------------------------------------------------------------------ views: companies (manufacturers)
  async function viewManufacturers(live) {
    paintLoading();
    let list = [];

    async function load() {
      list = await apiList('/Manufacturers');
      if (!live()) return;
      view().innerHTML =
        pageHead('Companies / manufacturers', '<button class="btn primary" data-act="add">+ Add company</button>') +
        '<div class="card flush">' + table([
          { h: 'Company', cell: (c) => '<strong>' + esc(c.name) + '</strong>' },
          { h: 'Medicines', cls: 'num', cell: (c) => c.medicineCount },
          { h: '', cls: 'actions', cell: (c) =>
            '<button class="btn ghost small" data-act="edit" data-id="' + c.id + '">Edit</button>' +
            '<button class="btn danger small" data-act="delete" data-id="' + c.id + '">Delete</button>' },
        ], list, 'No companies yet.') + '</div>';
    }

    function openForm(c) {
      modal({
        title: c ? 'Edit company' : 'Add company',
        body: '<label>Name<input name="name" required maxlength="200" value="' + esc(c ? c.name : '') + '"></label>',
        onSubmit: async (f) => {
          const body = { name: f.name.value.trim() };
          if (c) await api('/Manufacturers/' + c.id, { method: 'PUT', body });
          else await api('/Manufacturers', { method: 'POST', body });
          toast('Company saved.', 'ok');
          await load();
        },
      });
    }

    view().onclick = async (e) => {
      const btn = e.target.closest('[data-act]');
      if (!btn) return;
      const c = list.find((x) => String(x.id) === btn.dataset.id);
      if (btn.dataset.act === 'add') openForm(null);
      else if (btn.dataset.act === 'edit' && c) openForm(c);
      else if (btn.dataset.act === 'delete' && c) {
        if (!(await confirmBox('Delete company "' + c.name + '"?'))) return;
        const ok = await attempt(async () => { await api('/Manufacturers/' + c.id, { method: 'DELETE' }); return true; });
        if (ok) { toast('Company deleted.', 'ok'); await load(); }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ views: categories
  async function viewCategories(live) {
    paintLoading();
    let cats = [];

    async function load() {
      cats = await apiList('/Categories');
      if (!live()) return;
      view().innerHTML =
        pageHead('Categories', '<button class="btn primary" data-act="add">+ Add category</button>') +
        '<div class="card flush">' + table([
          { h: '#', cell: (c) => c.categoryId },
          { h: 'Name', cell: (c) => '<strong>' + esc(c.name) + '</strong>' },
          { h: '', cls: 'actions', cell: (c) =>
            '<button class="btn ghost small" data-act="edit" data-id="' + c.categoryId + '">Edit</button>' +
            '<button class="btn danger small" data-act="delete" data-id="' + c.categoryId + '">Delete</button>' },
        ], cats, 'No categories yet.') + '</div>';
    }

    function openForm(c) {
      modal({
        title: c ? 'Edit category' : 'Add category',
        body: '<label>Name<input name="name" required maxlength="100" value="' + esc(c ? c.name : '') + '"></label>',
        onSubmit: async (f) => {
          const body = { name: f.name.value.trim() };
          if (c) await api('/Categories/' + c.categoryId, { method: 'PUT', body });
          else await api('/Categories', { method: 'POST', body });
          toast('Category saved.', 'ok');
          await load();
        },
      });
    }

    view().onclick = async (e) => {
      const btn = e.target.closest('[data-act]');
      if (!btn) return;
      const c = cats.find((x) => String(x.categoryId) === btn.dataset.id);
      if (btn.dataset.act === 'add') openForm(null);
      else if (btn.dataset.act === 'edit' && c) openForm(c);
      else if (btn.dataset.act === 'delete' && c) {
        if (!(await confirmBox('Delete category "' + c.name + '"?'))) return;
        const ok = await attempt(async () => { await api('/Categories/' + c.categoryId, { method: 'DELETE' }); return true; },
          'Could not delete. The category may still have medicines.');
        if (ok) { toast('Category deleted.', 'ok'); await load(); }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ views: suppliers
  async function viewSuppliers(live) {
    paintLoading();
    let list = [];

    async function load() {
      list = await apiList('/Suppliers');
      if (!live()) return;
      view().innerHTML =
        pageHead('Suppliers', '<button class="btn primary" data-act="add">+ Add supplier</button>') +
        '<div class="card flush">' + table([
          { h: '#', cell: (s) => s.id },
          { h: 'Name', cell: (s) => '<strong>' + esc(s.name) + '</strong>' },
          { h: 'Phone', cell: (s) => esc(s.phone || '-') },
          { h: 'Address', cell: (s) => esc(s.address || '-') },
          { h: '', cls: 'actions', cell: (s) =>
            '<button class="btn ghost small" data-act="edit" data-id="' + s.id + '">Edit</button>' +
            '<button class="btn danger small" data-act="delete" data-id="' + s.id + '">Delete</button>' },
        ], list, 'No suppliers yet.') + '</div>';
    }

    function openForm(s) {
      modal({
        title: s ? 'Edit supplier' : 'Add supplier',
        body:
          '<label>Name<input name="name" required maxlength="200" value="' + esc(s ? s.name : '') + '"></label>' +
          '<label>Phone<input name="phone" maxlength="30" value="' + esc(s ? s.phone : '') + '"></label>' +
          '<label>Address<input name="address" maxlength="300" value="' + esc(s ? s.address : '') + '"></label>',
        onSubmit: async (f) => {
          const body = { name: f.name.value.trim(), phone: f.phone.value.trim() || null, address: f.address.value.trim() || null };
          if (s) await api('/Suppliers/' + s.id, { method: 'PUT', body });
          else await api('/Suppliers', { method: 'POST', body });
          toast('Supplier saved.', 'ok');
          await load();
        },
      });
    }

    view().onclick = async (e) => {
      const btn = e.target.closest('[data-act]');
      if (!btn) return;
      const s = list.find((x) => String(x.id) === btn.dataset.id);
      if (btn.dataset.act === 'add') openForm(null);
      else if (btn.dataset.act === 'edit' && s) openForm(s);
      else if (btn.dataset.act === 'delete' && s) {
        if (!(await confirmBox('Delete supplier "' + s.name + '"?'))) return;
        const ok = await attempt(async () => { await api('/Suppliers/' + s.id, { method: 'DELETE' }); return true; });
        if (ok) { toast('Supplier deleted.', 'ok'); await load(); }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ views: goods receipts (GRN)
  async function viewReceipts(live) {
    paintLoading();
    let list = [];

    async function load() {
      list = await apiList('/GoodsReceipts');
      if (!live()) return;
      view().innerHTML =
        pageHead('Goods receipts (GRN)', '<button class="btn primary" data-act="new">+ New receipt</button>') +
        '<div class="card flush">' + table([
          { h: 'GRN #', cell: (g) => g.id },
          { h: 'Date', cell: (g) => fmtDateTime(g.receivedDate) },
          { h: 'Supplier', cell: (g) => esc(g.supplierName) },
          { h: 'Invoice', cell: (g) => esc(g.invoiceNo || '-') },
          { h: 'Items', cls: 'num', cell: (g) => g.itemCount },
          { h: 'Total cost', cls: 'num', cell: (g) => money(g.totalCost) },
          { h: '', cls: 'actions', cell: (g) => '<button class="btn ghost small" data-act="view" data-id="' + g.id + '">View</button>' },
        ], list, 'No goods received yet. Create the first receipt.') + '</div>';
    }

    async function openNew() {
      const [sups, meds, allPos] = await Promise.all([apiList('/Suppliers'), apiList('/Catalog'), safeList('/PurchaseOrders')]);
      const pos = allPos.filter((p) => p.status === 'Open' || p.status === 'PartiallyReceived');
      if (!sups.length) { toast('Add a supplier first.', 'error'); return; }
      if (!meds.length) { toast('Add a medicine first.', 'error'); return; }

      const medLabel = (m) => m.name + (m.genericName ? ' | ' + m.genericName : '') + (m.manufacturer ? ' | ' + m.manufacturer : '') + ' [#' + m.id + ']';
      const labelToMedicine = new Map(meds.map((m) => [medLabel(m), m]));
      const medOptions = meds.map((m) => '<option value="' + esc(medLabel(m)) + '">').join('');
      const rowHtml =
        '<div class="grn-row">' +
          '<input name="medicine" list="grn-meds" placeholder="Search catalog: name, generic, company" autocomplete="off" required>' +
          '<input name="batchNo" placeholder="Batch no" maxlength="50" required>' +
          '<input name="mfg" type="date" title="Manufacture date">' +
          '<input name="exp" type="date" title="Expiry date" required>' +
          '<input name="qty" type="number" min="1" step="1" placeholder="Qty" required>' +
          '<input name="cost" type="number" min="0" step="0.01" placeholder="Cost" required>' +
          '<input name="sale" type="number" min="0" step="0.01" placeholder="Sale price" required>' +
          '<button type="button" class="icon-btn danger" data-rm title="Remove row">&times;</button>' +
        '</div>';

      const m = modal({
        title: 'New goods receipt',
        wide: true,
        submitText: 'Receive stock',
        body:
          '<div class="grid-2">' +
            '<label>Supplier<select name="supplierId" required>' +
              sups.map((s) => '<option value="' + s.id + '">' + esc(s.name) + '</option>').join('') + '</select></label>' +
            '<label>Invoice no<input name="invoiceNo" maxlength="50"></label>' +
          '</div>' +
          (pos.length ? '<label>Purchase order (optional - fills the items for you)<select name="po"><option value="">No purchase order</option>' +
            pos.map((p) => '<option value="' + p.id + '">' + esc(p.poNo + ' - ' + p.supplierName) + '</option>').join('') + '</select></label>' : '') +
          '<datalist id="grn-meds">' + medOptions + '</datalist>' +
          '<div class="grn-head"><span>Medicine</span><span>Batch no</span><span>Mfg date</span><span>Expiry date</span><span>Qty</span><span>Cost</span><span>Sale price</span><span></span></div>' +
          '<div class="grn-rows" id="grn-rows">' + rowHtml + '</div>' +
          '<div><button type="button" class="btn ghost small" id="grn-add">+ Add another item</button></div>',
        onSubmit: async (f) => {
          const items = $$('.grn-row', f).map((r) => {
            const picked = labelToMedicine.get(r.querySelector('[name=medicine]').value.trim());
            if (!picked) throw new Error('Choose each medicine from the catalog list.');
            return {
            medicineId: picked.id,
            batchNo: r.querySelector('[name=batchNo]').value.trim(),
            manufactureDate: r.querySelector('[name=mfg]').value || null,
            expiryDate: r.querySelector('[name=exp]').value,
            quantity: Number(r.querySelector('[name=qty]').value),
            costPrice: Number(r.querySelector('[name=cost]').value),
            salePrice: Number(r.querySelector('[name=sale]').value),
            };
          });
          if (!items.length) throw new Error('Add at least one item.');
          const created = await api('/GoodsReceipts', {
            method: 'POST',
            body: { supplierId: Number(f.supplierId.value), invoiceNo: f.invoiceNo.value.trim() || null, purchaseOrderId: f.po && f.po.value ? Number(f.po.value) : null, items },
          });
          toast('Stock received. Total ' + money(created.totalCost), 'ok');
          await load();
        },
      });

      const rows = $('#grn-rows', m.wrap);
      // choosing a purchase order selects its supplier and adds a row per medicine still to be received
      if (m.form.po) {
        m.form.po.addEventListener('change', () => {
          const p = pos.find((x) => String(x.id) === m.form.po.value);
          if (!p) return;
          m.form.supplierId.value = String(p.supplierId);
          const todo = p.items.filter((i) => i.quantityReceived < i.quantityOrdered);
          rows.innerHTML = todo.map((i) => {
            const med = meds.find((x) => x.id === i.medicineId);
            const div = document.createElement('div');
            div.innerHTML = rowHtml;
            const r = div.firstChild;
            if (med) r.querySelector('[name=medicine]').setAttribute('value', medLabel(med));
            r.querySelector('[name=qty]').setAttribute('value', i.quantityOrdered - i.quantityReceived);
            r.querySelector('[name=cost]').setAttribute('value', i.unitCost);
            if (med) r.querySelector('[name=sale]').setAttribute('value', med.price);
            return r.outerHTML;
          }).join('') || rowHtml;
        });
      }
      $('#grn-add', m.wrap).addEventListener('click', () => rows.insertAdjacentHTML('beforeend', rowHtml));
      rows.addEventListener('click', (e) => {
        const rm = e.target.closest('[data-rm]');
        if (rm && $$('.grn-row', rows).length > 1) rm.closest('.grn-row').remove();
      });
      // choosing a medicine fills the sale price from the catalog
      rows.addEventListener('change', (e) => {
        if (e.target.name !== 'medicine') return;
        const picked = labelToMedicine.get(e.target.value.trim());
        const sale = e.target.closest('.grn-row').querySelector('[name=sale]');
        if (picked && sale && !sale.value) sale.value = picked.price;
      });
      // expiry date must be in the future
      const tomorrow = new Date(Date.now() + 86400000).toISOString().slice(0, 10);
      m.wrap.addEventListener('focusin', (e) => { if (e.target.name === 'exp') e.target.min = tomorrow; });
    }

    async function openView(id) {
      const g = await attempt(() => api('/GoodsReceipts/' + id));
      if (!g) return;
      modal({
        title: 'GRN #' + g.id + ' - ' + g.supplierName,
        wide: true,
        hideFooter: true,
        body:
          '<div class="muted">Invoice: ' + esc(g.invoiceNo || '-') + ' &middot; Received: ' + fmtDateTime(g.receivedDate) +
          ' &middot; Total: <strong>' + money(g.totalCost) + '</strong></div>' +
          table([
            { h: 'Medicine', cell: (i) => esc(i.medicineName) },
            { h: 'Batch', cell: (i) => esc(i.batchNo) },
            { h: 'Mfg', cell: (i) => fmtDate(i.manufactureDate) },
            { h: 'Expiry', cell: (i) => fmtDate(i.expiryDate) },
            { h: 'Qty', cls: 'num', cell: (i) => i.quantity },
            { h: 'Cost', cls: 'num', cell: (i) => money(i.costPrice) },
            { h: 'Sale price', cls: 'num', cell: (i) => money(i.salePrice) },
          ], g.items, 'No items.'),
      });
    }

    view().onclick = (e) => {
      const btn = e.target.closest('[data-act]');
      if (!btn) return;
      if (btn.dataset.act === 'new') openNew();
      else if (btn.dataset.act === 'view') openView(btn.dataset.id);
    };
    await load();
  }

  // ------------------------------------------------------------------ views: stock
  async function viewStock(live) {
    let tab = 'all';
    let threshold = settings.lowStockThreshold;
    let days = settings.expiryAlertDays;
    let q = '';
    let cols = null, rows = [], emptyMsg = '';

    const tabs = [
      ['all', 'All stock'], ['low', 'Low stock'], ['expiring', 'Expiring soon'], ['expired', 'Expired'],
    ];

    function shell() {
      view().innerHTML =
        pageHead('Stock', '<input id="stock-search" type="search" style="min-width:260px" placeholder="Search medicine or batch" value="' + esc(q) + '">') +
        '<div class="tabs">' + tabs.map(([k, label]) =>
          '<button class="tab ' + (k === tab ? 'active' : '') + '" data-tab="' + k + '">' + label + '</button>').join('') + '</div>' +
        '<div class="toolbar" id="stock-controls"></div>' +
        '<div class="card flush" id="stock-body"><div class="loading">Loading...</div></div>';
      controls();
    }

    function controls() {
      const box = $('#stock-controls');
      if (tab === 'low') {
        box.innerHTML = '<label>Show medicines with stock at or below<input id="ctl-threshold" type="number" min="0" value="' + threshold + '"></label>';
      } else if (tab === 'expiring') {
        box.innerHTML = '<label>Expiring within (days)<input id="ctl-days" type="number" min="1" value="' + days + '"></label>';
      } else box.innerHTML = '';
    }

    const stockCols = [
      { h: 'Medicine', cell: (s) => '<strong>' + esc(s.medicineName) + '</strong>' },
      { h: 'Available', cls: 'num', cell: (s) => s.availableQuantity === 0 ? badge('0', 'danger') : s.availableQuantity },
      { h: 'Expired qty', cls: 'num', cell: (s) => s.expiredQuantity ? badge(s.expiredQuantity, 'danger') : '0' },
      { h: 'Nearest expiry', cell: (s) => s.nearestExpiry ? fmtDate(s.nearestExpiry) + ' ' + expiryBadge(daysUntil(s.nearestExpiry)) : '-' },
      { h: '', cls: 'actions', cell: (s) => '<button class="btn ghost small" data-act="batches" data-id="' + s.medicineId + '" data-name="' + esc(s.medicineName) + '">Batches</button>' },
    ];
    const batchCols = [
      { h: 'Medicine', cell: (b) => '<strong>' + esc(b.medicineName) + '</strong>' },
      { h: 'Batch', cell: (b) => esc(b.batchNo) },
      { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) },
      { h: 'Left', cell: (b) => expiryBadge(b.daysToExpiry) },
      { h: 'Remaining', cls: 'num', cell: (b) => b.quantityRemaining },
      { h: 'Cost', cls: 'num', cell: (b) => money(b.costPrice) },
      { h: 'Sale price', cls: 'num', cell: (b) => money(b.salePrice) },
    ];

    function draw() {
      const box = $('#stock-body');
      if (!box || !cols) return;
      const t = q.trim().toLowerCase();
      const list = t ? rows.filter((r) => ((r.medicineName || '') + ' ' + (r.batchNo || '')).toLowerCase().includes(t)) : rows;
      box.innerHTML = table(cols, list, t ? 'No medicine matches "' + esc(q.trim()) + '".' : emptyMsg);
    }

    async function load() {
      const body = $('#stock-body');
      body.innerHTML = '<div class="loading">Loading...</div>';
      try {
        if (tab === 'all') { cols = stockCols; rows = await apiList('/Stock'); emptyMsg = 'No medicines yet.'; }
        else if (tab === 'low') { cols = stockCols; rows = await apiList('/Stock/low?threshold=' + encodeURIComponent(threshold)); emptyMsg = 'No medicines are below this level.'; }
        else if (tab === 'expiring') { cols = batchCols; rows = await apiList('/Stock/expiring?days=' + encodeURIComponent(days)); emptyMsg = 'No batches expire in this period.'; }
        else { cols = batchCols; rows = await apiList('/Stock/expired'); emptyMsg = 'No expired batches. Good!'; }
        if (live()) draw();
      } catch (e) {
        if (live() && $('#stock-body')) $('#stock-body').innerHTML = '<div class="empty">' + esc(e.message) + '</div>';
      }
    }

    view().onclick = async (e) => {
      const t = e.target.closest('[data-tab]');
      if (t) { tab = t.dataset.tab; shell(); await load(); return; }
      const b = e.target.closest('[data-act="batches"]');
      if (b) {
        const batches = await attempt(() => apiList('/Stock/' + b.dataset.id + '/batches'));
        if (!batches) return;
        modal({
          title: 'Batches - ' + b.dataset.name, wide: true, hideFooter: true,
          body: table(batchCols.slice(1), batches, 'No batches with remaining quantity.'),
        });
      }
    };
    view().oninput = (e) => {
      if (e.target.id === 'stock-search') { q = e.target.value; draw(); }
    };
    view().onchange = async (e) => {
      if (e.target.id === 'ctl-threshold') { threshold = Math.max(0, Number(e.target.value) || 0); await load(); }
      if (e.target.id === 'ctl-days') { days = Math.max(1, Number(e.target.value) || 90); await load(); }
    };

    shell();
    await load();
  }

  // ------------------------------------------------------------------ orders: shared helpers
  const orderBadge = (s) => badge(s, s === 'Delivered' ? 'ok' : s === 'Cancelled' ? 'danger' : s === 'Confirmed' ? 'info' : 'warn');
  const rxBadge = (s) => (s === 'NotRequired' ? '<span class="muted">-</span>'
    : badge('Rx ' + s, s === 'Approved' ? 'ok' : s === 'Rejected' ? 'danger' : 'warn'));

  // After a return the bill shows only what the customer kept: remaining items and re-calculated totals.
  // (discount and tax shrink in the same proportion as the refund, the same rule Sales Returns uses)
  function netBill(o) {
    if (!o.items || !o.items.some((i) => i.returnedQuantity > 0)) return o;
    const r2 = (n) => Math.round(n * 100) / 100;
    const items = o.items
      .map((i) => Object.assign({}, i, { quantity: i.quantity - i.returnedQuantity, lineTotal: r2(i.unitPrice * (i.quantity - i.returnedQuantity)), returnedQuantity: 0, hadReturn: true }))
      .filter((i) => i.quantity > 0);
    const sub0 = o.subtotal > 0 ? o.subtotal : o.items.reduce((s, i) => s + i.unitPrice * i.quantity, 0);
    const netSub = r2(items.reduce((s, i) => s + i.lineTotal, 0));
    const f = sub0 > 0 ? netSub / sub0 : 0;
    const returnedItems = o.items.filter((i) => i.returnedQuantity > 0)
      .map((i) => ({ medicineName: i.medicineName, quantity: i.returnedQuantity, unitPrice: i.unitPrice, value: r2(i.unitPrice * i.returnedQuantity) }));
    return Object.assign({}, o, {
      returnedItems,
      items, subtotal: netSub, discountAmount: r2(o.discountAmount * f), taxAmount: r2(o.taxAmount * f),
      totalAmount: r2(o.totalAmount * f), originalTotal: o.totalAmount, revised: true,
    });
  }

  function billHtml(o) {
    o = netBill(o);
    const rows = o.items.map((i) =>
      '<tr><td>' + esc(i.medicineName) + '</td><td class="muted">' +
      i.batches.map((b) => esc(b.batchNo) + ' (exp ' + fmtDate(b.expiryDate) + ')' + (i.hadReturn ? '' : ' x' + b.quantity)).join('<br>') +
      '</td><td class="num">' + i.quantity + '</td><td class="num">' + money(i.unitPrice) +
      '</td><td class="num">' + money(i.lineTotal) + '</td></tr>').join('');
    const line = (label, value) => '<div class="bill-total">' + label + ' <strong>' + value + '</strong></div>';
    const pays = (o.payments || []).map((p) => esc(payLabel(p.method)) + ' ' + money(p.amount)).join(', ');
    return '<div class="bill">' +
      '<div class="bill-head"><div><h2>' + esc(settings.shopName) + '</h2>' +
        '<div class="muted">' + esc([settings.address, settings.phone].filter(Boolean).join(' | ')) + '</div>' +
        '<div class="muted">Invoice / Bill' + (o.revised ? ' - revised after return' : '') + '</div></div>' +
      '<div class="bill-meta"><strong>' + esc(o.orderNo) + '</strong><div>' + fmtDateTime(o.createdAt) + '</div>' +
      '<div>' + orderBadge(o.status) + '</div></div></div>' +
      '<div class="bill-info">' +
        '<div><span class="muted">Customer</span><strong>' + esc(o.customerName) + '</strong></div>' +
        '<div><span class="muted">Phone</span><strong>' + esc(o.phone || '-') + '</strong></div>' +
        (o.isWalkIn ? '<div><span class="muted">Sale type</span><strong>Counter sale</strong></div>'
          : '<div><span class="muted">Delivery address</span><strong>' + esc(o.deliveryAddress || '-') + '</strong></div>') +
        '<div><span class="muted">Payment</span><strong>' + (pays || esc(payLabel(o.paymentMethod))) + '</strong></div>' +
        '<div><span class="muted">Prescription</span><strong>' + rxBadge(o.prescriptionStatus) +
          (o.prescriptionNote ? ' <span class="muted">' + esc(o.prescriptionNote) + '</span>' : '') + '</strong></div>' +
      '</div>' +
      '<div class="table-wrap"><table><thead><tr><th>Medicine</th><th>Batch</th><th class="num">Qty</th>' +
      '<th class="num">Price</th><th class="num">Total</th></tr></thead><tbody>' + rows + '</tbody></table></div>' +
      ((o.discountAmount || o.taxAmount) ? line('Subtotal', money(o.subtotal)) : '') +
      (o.discountAmount ? line('Discount', '- ' + money(o.discountAmount)) : '') +
      (o.taxAmount ? line('Tax (' + o.taxPercent + '%)', money(o.taxAmount)) : '') +
      line('Grand total', money(o.totalAmount)) +
      (o.revised ? '<div class="bill-total muted" style="font-size:13px">Original bill was ' + money(o.originalTotal) + '; ' + money(o.originalTotal - o.totalAmount) + ' returned</div>' +
        '<h4 style="margin:12px 0 6px">Returned by the customer</h4>' +
        '<div class="table-wrap"><table><thead><tr><th>Medicine</th><th class="num">Qty</th><th class="num">Price</th><th class="num">Value</th></tr></thead><tbody>' +
        o.returnedItems.map((i) => '<tr><td>' + esc(i.medicineName) + '</td><td class="num">' + i.quantity + '</td><td class="num">' + money(i.unitPrice) + '</td><td class="num">' + money(i.value) + '</td></tr>').join('') +
        '</tbody></table></div>' : '') +
      (o.isWalkIn && o.changeGiven > 0 ? line('Amount received', money(o.amountReceived)) + line('Change returned', money(o.changeGiven)) : '') +
      (o.isWalkIn ? line('Paid', money(o.amountPaid)) : '') +
      (o.revised && o.isWalkIn && o.amountPaid > o.totalAmount ? line('Refunded to customer', money(o.amountPaid - o.totalAmount)) : '') +
      (o.isWalkIn && o.dueAmount > 0 ? line('Balance due (udhaar)', money(o.dueAmount)) : '') +
      (settings.receiptFooter ? '<p class="muted" style="text-align:center;margin-top:14px">' + esc(settings.receiptFooter) + '</p>' : '') +
      '</div>';
  }

  // Reads the first sheet of an .xlsx file in the browser and returns it as CSV text.
  async function xlsxToCsv(buf) {
    const dv = new DataView(buf);
    const u8 = new Uint8Array(buf);
    const dec = new TextDecoder();
    let eocd = -1;
    for (let i = u8.length - 22; i >= Math.max(0, u8.length - 70000); i--) {
      if (dv.getUint32(i, true) === 0x06054b50) { eocd = i; break; }
    }
    if (eocd < 0) throw new Error('This is not a valid Excel (.xlsx) file. In Excel use Save As and choose Excel Workbook (.xlsx).');
    const count = dv.getUint16(eocd + 10, true);
    let p = dv.getUint32(eocd + 16, true);
    const files = {};
    for (let n = 0; n < count; n++) {
      if (dv.getUint32(p, true) !== 0x02014b50) break;
      const method = dv.getUint16(p + 10, true);
      const csize = dv.getUint32(p + 20, true);
      const nlen = dv.getUint16(p + 28, true);
      const elen = dv.getUint16(p + 30, true);
      const clen = dv.getUint16(p + 32, true);
      const off = dv.getUint32(p + 42, true);
      files[dec.decode(u8.subarray(p + 46, p + 46 + nlen))] = { method, csize, off };
      p += 46 + nlen + elen + clen;
    }
    async function read(name) {
      const f = files[name];
      if (!f) return null;
      const nlen = dv.getUint16(f.off + 26, true);
      const elen = dv.getUint16(f.off + 28, true);
      const start = f.off + 30 + nlen + elen;
      const data = u8.subarray(start, start + f.csize);
      if (f.method === 0) return dec.decode(data);
      if (typeof DecompressionStream === 'undefined') throw new Error('This browser cannot read .xlsx files. Save the file as CSV UTF-8 instead, or use Chrome.');
      const stream = new Blob([data]).stream().pipeThrough(new DecompressionStream('deflate-raw'));
      return await new Response(stream).text();
    }

    const shared = [];
    const ssXml = await read('xl/sharedStrings.xml');
    if (ssXml) {
      const sd = new DOMParser().parseFromString(ssXml, 'application/xml');
      sd.querySelectorAll('si').forEach((si) => {
        shared.push(Array.from(si.querySelectorAll('t')).filter((t) => t.parentElement.localName !== 'rPh').map((t) => t.textContent).join(''));
      });
    }
    const sheetName = Object.keys(files).filter((n) => /^xl\/worksheets\/sheet\d+\.xml$/.test(n))
      .sort((a, b) => parseInt(a.match(/(\d+)\.xml/)[1], 10) - parseInt(b.match(/(\d+)\.xml/)[1], 10))[0];
    if (!sheetName) throw new Error('No sheet found in this Excel file.');
    const doc = new DOMParser().parseFromString(await read(sheetName), 'application/xml');
    const colIdx = (ref) => { let n = 0; for (const ch of /^[A-Z]+/.exec(ref)[0]) n = n * 26 + ch.charCodeAt(0) - 64; return n - 1; };

    const table = [];
    doc.querySelectorAll('sheetData > row').forEach((rowEl) => {
      const row = [];
      rowEl.querySelectorAll(':scope > c').forEach((c) => {
        const t = c.getAttribute('t');
        const v = c.querySelector('v');
        let val = '';
        if (t === 's') val = shared[parseInt(v ? v.textContent : '-1', 10)] || '';
        else if (t === 'inlineStr') val = Array.from(c.querySelectorAll('t')).map((x) => x.textContent).join('');
        else if (v) val = v.textContent;
        row[colIdx(c.getAttribute('r'))] = val;
      });
      table.push(Array.from(row, (x) => (x === undefined ? '' : x)));
    });
    if (!table.length) throw new Error('The first sheet is empty.');

    // Excel stores dates as numbers: turn the Expiry / Mfg columns back into dates (month-only expiry = end of that month)
    const norm = (h) => String(h || '').toLowerCase().replace(/[^a-z0-9]/g, '');
    const dateCols = {};
    table[0].forEach((h, i) => {
      const k = norm(h);
      if (['expiry', 'expirydate', 'exp'].includes(k)) dateCols[i] = 'exp';
      else if (['mfg', 'mfgdate', 'manufacturedate'].includes(k)) dateCols[i] = 'mfg';
    });
    const two = (n) => String(n).padStart(2, '0');
    for (let r = 1; r < table.length; r++) {
      Object.keys(dateCols).forEach((ci) => {
        const val = table[r][ci];
        if (val !== undefined && /^\d+(\.\d+)?$/.test(val) && Number(val) > 20000 && Number(val) < 80000) {
          const d = new Date(Date.UTC(1899, 11, 30) + Math.floor(Number(val)) * 86400000);
          table[r][ci] = (dateCols[ci] === 'exp' && d.getUTCDate() === 1)
            ? two(d.getUTCMonth() + 1) + '/' + d.getUTCFullYear()
            : two(d.getUTCDate()) + '/' + two(d.getUTCMonth() + 1) + '/' + d.getUTCFullYear();
        }
      });
    }
    return table.map((row) => row.map((v) => (/[",\n\r]/.test(v) ? '"' + v.replace(/"/g, '""') + '"' : v)).join(',')).join('\r\n');
  }

  // ---- thermal (80mm) receipt, WhatsApp link, Code128 barcode
  function receiptHtml(o) {
    o = netBill(o);
    const row = (a, b, bold) => '<div class="rc-row' + (bold ? ' rc-bold' : '') + '"><span>' + a + '</span><span>' + b + '</span></div>';
    const items = o.items.map((i) =>
      '<div class="rc-item"><div>' + esc(i.medicineName) + '</div>' + row(i.quantity + ' x ' + money(i.unitPrice), money(i.lineTotal))).join('');
    const pays = (o.payments || []).map((p) => esc(payLabel(p.method)) + ' ' + money(p.amount)).join(', ');
    return '<div class="receipt">' +
      '<div class="rc-center rc-title">' + esc(settings.shopName) + '</div>' +
      '<div class="rc-center">' + esc([settings.address, settings.phone].filter(Boolean).join(' | ')) + '</div>' +
      '<hr>' + row('Bill', esc(o.orderNo)) + row('Date', fmtDateTime(o.createdAt)) +
      (o.customerName ? row('Customer', esc(o.customerName)) : '') + '<hr>' + items + '<hr>' +
      ((o.discountAmount || o.taxAmount) ? row('Subtotal', money(o.subtotal)) : '') +
      (o.discountAmount ? row('Discount', '- ' + money(o.discountAmount)) : '') +
      (o.taxAmount ? row('Tax (' + o.taxPercent + '%)', money(o.taxAmount)) : '') +
      row('TOTAL', money(o.totalAmount), true) +
      (o.revised ? '<div class="rc-center">Revised after return (was ' + money(o.originalTotal) + ')</div>' +
        '<hr><div>Returned:</div>' + o.returnedItems.map((i) => row(esc(i.medicineName) + ' x' + i.quantity, money(i.value))).join('') : '') +
      (o.revised && o.isWalkIn && o.amountPaid > o.totalAmount ? row('Refunded', money(o.amountPaid - o.totalAmount)) : '') +
      (o.isWalkIn && o.changeGiven > 0 ? row('Received', money(o.amountReceived)) + row('Change', money(o.changeGiven), true) : '') +
      (o.isWalkIn ? row('Paid', money(o.amountPaid)) : '') +
      (o.isWalkIn && o.dueAmount > 0 ? row('Balance due', money(o.dueAmount), true) : '') +
      (pays ? '<div class="rc-center">' + pays + '</div>' : '') + '<hr>' +
      '<div class="rc-center">' + esc(settings.receiptFooter || 'Thank you!') + '</div></div>';
  }

  function printBill(o, thermal) {
    const root = $('#print-root');
    root.innerHTML = thermal ? receiptHtml(o) : billHtml(o);
    let st = null;
    if (thermal) {
      st = document.createElement('style');
      st.textContent = '@page { size: 80mm auto; margin: 2mm; }';
      document.head.appendChild(st);
      document.body.classList.add('thermal');
    }
    document.body.classList.add('printing');
    window.print();
    document.body.classList.remove('printing', 'thermal');
    if (st) st.remove();
    root.innerHTML = '';
  }

  // Pakistani numbers: 0300... -> 92300...
  function waNumber(phone) {
    let d = String(phone || '').replace(/\D/g, '');
    if (!d) return '';
    if (d.startsWith('00')) d = d.slice(2);
    else if (d.startsWith('0')) d = '92' + d.slice(1);
    return d;
  }
  // "how to pay" lines from Settings, added to payment reminders
  const payHelp = () => (settings.paymentInfo ? '\n\nYou can pay from home:\n' + settings.paymentInfo + '\nPlease send us the payment screenshot or transaction ID after paying.' : '');
  const whatsappUrl = (phone, text) => 'https://wa.me/' + waNumber(phone) + '?text=' + encodeURIComponent(text);

  const C128 = ['212222','222122','222221','121223','121322','131222','122213','122312','132212','221213','221312','231212','112232','122132','122231','113222','123122','123221','223211','221132','221231','213212','223112','312131','311222','321122','321221','312212','322112','322211','212123','212321','232121','111323','131123','131321','112313','132113','132311','211313','231113','231311','112133','112331','132131','113123','113321','133121','313121','211331','231131','213113','213311','213131','311123','311321','331121','312113','312311','332111','314111','221411','431111','111224','111422','121124','121421','141122','141221','112214','112412','122114','122411','142112','142211','241211','221114','413111','241112','134111','111242','121142','121241','114212','124112','124211','411212','421112','421211','212141','214121','412121','111143','111341','131141','114113','114311','411113','411311','113141','114131','311141','411131','211412','211214','211232','2331112'];
  function code128Svg(text, height) {
    const codes = [104];
    for (const ch of String(text)) { const c = ch.charCodeAt(0); codes.push(c >= 32 && c <= 126 ? c - 32 : 31); }
    let sum = codes[0];
    for (let i = 1; i < codes.length; i++) sum += codes[i] * i;
    codes.push(sum % 103, 106);
    let x = 10, bars = '';
    codes.forEach((c) => {
      const pat = C128[c];
      for (let i = 0; i < pat.length; i++) {
        const w = Number(pat[i]);
        if (i % 2 === 0) bars += '<rect x="' + x + '" y="0" width="' + w + '" height="' + height + '"/>';
        x += w;
      }
    });
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ' + (x + 10) + ' ' + height + '" preserveAspectRatio="none" class="bc-svg"><g fill="#000">' + bars + '</g></svg>';
  }

  async function showPrescription(orderId) {
    const blob = await attempt(async () => {
      let res;
      try {
        res = await fetch(API + '/Orders/' + orderId + '/prescription', { headers: { Authorization: 'Bearer ' + state.token } });
      } catch { throw new ApiError(0, 'Cannot reach the server.'); }
      if (!res.ok) throw new ApiError(res.status, 'Could not load the prescription.');
      return res.blob();
    });
    if (!blob) return;
    const url = URL.createObjectURL(blob);
    const content = blob.type === 'application/pdf'
      ? '<iframe src="' + url + '" style="width:100%;height:70vh;border:0"></iframe>'
      : '<img src="' + url + '" alt="Prescription" style="max-width:100%;border-radius:8px">';
    modal({ title: 'Prescription', wide: true, hideFooter: true, body: content });
  }

  // Customer brings medicine back: choose quantities, stock goes back on the shelf (or is written off).
  function openReturn(o, parent, onChange) {
    const lines = o.items.filter((i) => i.quantity - i.returnedQuantity > 0);
    modal({
      title: 'Return items - ' + o.orderNo, wide: true, submitText: 'Save return',
      body: table([
        { h: 'Medicine', cell: (i) => '<strong>' + esc(i.medicineName) + '</strong>' },
        { h: 'Sold', cls: 'num', cell: (i) => i.quantity },
        { h: 'Already returned', cls: 'num', cell: (i) => i.returnedQuantity },
        { h: 'Can still return', cls: 'num', cell: (i) => '<strong>' + (i.quantity - i.returnedQuantity) + '</strong>' },
        { h: 'Price', cls: 'num', cell: (i) => money(i.unitPrice) },
        { h: 'Return qty', cls: 'num', cell: (i) => '<input type="number" min="0" max="' + (i.quantity - i.returnedQuantity) +
          '" value="0" data-ret="' + i.orderItemId + '" style="width:80px;margin:0">' },
      ], lines) +
        '<label>Reason<input name="reason" maxlength="300" required placeholder="Wrong medicine, customer changed mind, damaged..."></label>' +
        '<label style="display:flex;gap:8px;align-items:center"><input type="checkbox" name="restock" checked> Medicine is good: put it back on the shelf (untick if damaged / expired)</label>' +
        '<p class="muted" style="margin:0">Refund is the price paid (including the discount share). If this customer owes udhaar, it is reduced first; the rest is paid back in cash.</p>',
      onSubmit: async (f) => {
        const items = $$('[data-ret]', f).map((i) => ({ orderItemId: Number(i.dataset.ret), quantity: parseInt(i.value, 10) || 0 })).filter((i) => i.quantity > 0);
        if (!items.length) throw new Error('Enter the quantity to return.');
        const r = await api('/SaleReturns', { method: 'POST', body: { orderId: o.id, reason: f.reason.value.trim(), restock: f.restock.checked, items } });
        toast('Return saved. Refund ' + money(r.refundAmount) + (r.ledgerAdjustment ? ' (udhaar reduced by ' + money(r.ledgerAdjustment) + ', cash ' + money(r.cashRefund) + ')' : ' in cash'), 'ok');
        parent.close();
        if (onChange) await onChange();
      },
    });
  }

  // Bill + the actions that are allowed for this user and this status.
  async function showBill(id, onChange) {
    const o = await attempt(() => api('/Orders/' + id));
    if (!o) return;
    const admin = isManager();
    const btn = (key, label, cls) => '<button type="button" class="btn ' + cls + '" data-bill="' + key + '">' + label + '</button>';

    let actions = btn('print', 'Print bill', 'ghost') + btn('print80', 'Print receipt (80mm)', 'ghost');
    if (o.phone) actions += btn('wa', 'Send on WhatsApp', 'ghost');
    if (o.hasPrescription) actions += btn('rx', 'View prescription', 'ghost');
    if (admin) {
      if (o.status === 'Placed' && o.prescriptionStatus === 'Pending') {
        actions += btn('approve', 'Approve prescription', 'ok') + btn('reject', 'Reject prescription', 'danger');
      }
      if (o.status === 'Placed' && o.prescriptionStatus !== 'Pending') actions += btn('confirm', 'Confirm order', 'primary');
      if (o.status === 'Confirmed') actions += btn('deliver', 'Mark delivered', 'primary');
      if (o.status === 'Placed' || o.status === 'Confirmed') actions += btn('cancel', 'Cancel order', 'danger');
      if (o.isWalkIn && o.status === 'Delivered') {
        if (o.items.some((i) => i.quantity - i.returnedQuantity > 0)) actions += btn('return', 'Return items', 'primary');
        if (!o.hasReturns) actions += btn('cancel', 'Void sale (return stock)', 'danger');
      }
    } else if (o.status === 'Placed') {
      actions += btn('cancel', 'Cancel order', 'danger');
    }

    const m = modal({
      title: 'Bill ' + o.orderNo, wide: true, hideFooter: true,
      body: billHtml(o) + '<div class="modal-foot wrap">' + actions + '</div>',
    });

    async function run(path, body, message) {
      const ok = await attempt(async () => { await api(path, { method: 'POST', body }); return true; });
      if (ok) { toast(message, 'ok'); m.close(); if (onChange) await onChange(); }
    }

    m.wrap.addEventListener('click', async (e) => {
      const b = e.target.closest('[data-bill]');
      if (!b) return;
      const base = '/Orders/' + o.id;
      switch (b.dataset.bill) {
        case 'print': printBill(o, false); break;
        case 'print80': printBill(o, true); break;
        case 'wa': {
          const nb = netBill(o);
          window.open(whatsappUrl(o.phone, settings.shopName + '\nBill ' + o.orderNo + (nb.revised ? ' (revised after return)' : '') + '\nTotal: ' + money(nb.totalAmount) +
            (o.isWalkIn ? '\nPaid: ' + money(o.amountPaid) : '') + (o.dueAmount > 0 ? '\nBalance due: ' + money(o.dueAmount) + payHelp() : '') + '\nThank you!'), '_blank');
          break;
        }
        case 'rx': showPrescription(o.id); break;
        case 'return': openReturn(o, m, onChange); break;
        case 'approve': await run(base + '/prescription/review', { approve: true }, 'Prescription approved.'); break;
        case 'reject': {
          modal({
            title: 'Reject prescription',
            submitText: 'Reject and cancel order',
            body: '<p style="margin:0">The order will be cancelled and the stock returned.</p>' +
              '<label>Reason (shown to the customer)<textarea name="note" maxlength="300"></textarea></label>',
            onSubmit: async (f) => {
              await api(base + '/prescription/review', { method: 'POST', body: { approve: false, note: f.note.value.trim() || null } });
              toast('Prescription rejected. Order cancelled.', 'ok');
              m.close();
              if (onChange) await onChange();
            },
          });
          break;
        }
        case 'confirm': await run(base + '/confirm', undefined, 'Order confirmed.'); break;
        case 'deliver': await run(base + '/deliver', undefined, 'Order marked as delivered.'); break;
        case 'cancel':
          if (await confirmBox((o.isWalkIn ? 'Void sale ' : 'Cancel order ') + o.orderNo + '? The stock will be returned.', 'Yes, do it')) {
            await run(base + '/cancel', undefined, 'Order cancelled.');
          }
          break;
        default: break;
      }
    });
  }

  // ------------------------------------------------------------------ views: shop (customer)
  async function viewShop(live) {
    paintLoading();
    const items = await apiList('/Catalog');
    if (!live()) return;
    let q = '';
    const cartCount = () => Array.from(cart.values()).reduce((n, c) => n + c.qty, 0);
    const byId = (id) => items.find((x) => String(x.id) === String(id));

    function drawTable() {
      const needle = q.trim().toLowerCase();
      const rows = items.filter((m) => !needle || m.name.toLowerCase().includes(needle) ||
        String(m.category).toLowerCase().includes(needle));
      $('#shop-table').innerHTML = table([
        { h: 'Medicine', cell: (m) => '<strong>' + esc(m.name) + '</strong>' +
          (m.requiresPrescription ? ' ' + badge('Prescription needed', 'info') : '') +
          '<div class="muted">' + esc(m.description) + '</div>' },
        { h: 'Category', cell: (m) => esc(m.category) },
        { h: 'Price', cls: 'num', cell: (m) => money(m.price) },
        { h: 'Availability', cell: (m) => !m.inStock ? badge('Out of stock', 'danger')
          : m.availableQuantity <= 10 ? badge('Only ' + m.availableQuantity + ' left', 'warn') : badge('In stock', 'ok') },
        { h: 'Quantity', cls: 'actions', cell: (m) => m.inStock
          ? '<input type="number" min="1" max="' + m.availableQuantity + '" value="1" data-qty="' + m.id + '" style="width:80px;margin:0 6px 0 0">' +
            '<button class="btn primary small" data-add="' + m.id + '">Add</button>' +
            (m.genericName ? '<button class="btn ghost small" style="margin-left:6px" data-sub="' + m.id + '" title="Same salt, other brands">Alt.</button>' : '')
          : '<button class="btn ghost small" disabled>Unavailable</button>' },
      ], rows, needle ? 'No medicine matches your search.' : 'No medicines available yet.');
    }

    function updateCartButton() {
      const b = $('#cart-btn');
      if (b) b.textContent = 'Cart (' + cartCount() + ')';
    }

    view().innerHTML =
      pageHead('Shop',
        '<input id="shop-search" type="search" placeholder="Search medicine name">' +
        '<button class="btn primary" id="cart-btn">Cart (' + cartCount() + ')</button>') +
      '<div class="card flush" id="shop-table"></div>';
    drawTable();

    view().oninput = (e) => { if (e.target.id === 'shop-search') { q = e.target.value; drawTable(); } };
    view().onclick = (e) => {
      if (e.target.id === 'cart-btn') { openCart(items, updateCartButton); return; }
      const add = e.target.closest('[data-add]');
      if (!add) return;
      const m = byId(add.dataset.add);
      const input = add.closest('tr').querySelector('[data-qty]');
      const qty = parseInt(input.value, 10);
      if (!m || !Number.isInteger(qty) || qty < 1) { toast('Enter a valid quantity.', 'error'); return; }
      const have = cart.has(m.id) ? cart.get(m.id).qty : 0;
      if (have + qty > m.availableQuantity) {
        toast('Only ' + m.availableQuantity + ' of ' + m.name + ' available' + (have ? ' (you already have ' + have + ' in the cart).' : '.'), 'error');
        return;
      }
      cart.set(m.id, { id: m.id, name: m.name, price: m.price, rx: m.requiresPrescription, max: m.availableQuantity, qty: have + qty });
      input.value = 1;
      updateCartButton();
      toast(m.name + ' added to cart.', 'ok');
    };
  }

  function openCart(items, onCartChange) {
    if (!cart.size) { toast('Your cart is empty.', 'error'); return; }

    const m = modal({
      title: 'Your cart', wide: true, submitText: 'Place order',
      body:
        '<div id="cart-lines"></div>' +
        '<div id="rx-box" class="rx-box"><label>Prescription (JPG, PNG or PDF, max 5 MB)' +
          '<input type="file" name="prescription" accept=".jpg,.jpeg,.png,.pdf,image/*,application/pdf"></label>' +
          '<div class="muted">Some medicines in your cart need a doctor\'s prescription. The pharmacist will check it before confirming your order.</div></div>' +
        '<label>Delivery address<input name="address" maxlength="300" required value="' + esc(state.address) + '"></label>' +
        '<div class="muted">Payment: Cash on Delivery</div>',
      onSubmit: async (f) => {
        const lines = Array.from(cart.values());
        if (!lines.length) throw new Error('Your cart is empty.');
        const fd = new FormData();
        fd.append('itemsJson', JSON.stringify(lines.map((c) => ({ medicineId: c.id, quantity: c.qty }))));
        fd.append('deliveryAddress', f.address.value.trim());
        if (lines.some((c) => c.rx)) {
          const file = f.prescription.files[0];
          if (!file) throw new Error('Please upload your prescription.');
          if (file.size > 5 * 1024 * 1024) throw new Error('Prescription file is too large (max 5 MB).');
          fd.append('prescription', file);
        }
        const order = await api('/Orders', { method: 'POST', body: fd });
        cart.clear();
        onCartChange();
        toast('Order placed: ' + order.orderNo, 'ok');
        location.hash = '#/myorders';
        setTimeout(() => showBill(order.id, () => render()), 250);
      },
    });

    function refresh() {
      const lines = Array.from(cart.values());
      if (!lines.length) { m.close(); onCartChange(); return; }
      const total = lines.reduce((sum, c) => sum + c.price * c.qty, 0);
      $('#cart-lines', m.wrap).innerHTML = table([
        { h: 'Medicine', cell: (c) => '<strong>' + esc(c.name) + '</strong>' + (c.rx ? ' ' + badge('Rx', 'info') : '') },
        { h: 'Price', cls: 'num', cell: (c) => money(c.price) },
        { h: 'Qty', cls: 'num', cell: (c) => '<input type="number" min="1" max="' + c.max + '" value="' + c.qty +
          '" data-cqty="' + c.id + '" style="width:80px;margin:0">' },
        { h: 'Total', cls: 'num', cell: (c) => money(c.price * c.qty) },
        { h: '', cls: 'actions', cell: (c) => '<button type="button" class="icon-btn danger" data-crm="' + c.id + '" title="Remove">&times;</button>' },
      ], lines) + '<div class="bill-total">Total <strong>' + money(total) + '</strong></div>';
      $('#rx-box', m.wrap).style.display = lines.some((c) => c.rx) ? '' : 'none';
      onCartChange();
    }

    m.wrap.addEventListener('change', (e) => {
      const id = e.target.dataset && e.target.dataset.cqty;
      if (!id) return;
      const line = cart.get(Number(id));
      if (!line) return;
      const qty = parseInt(e.target.value, 10);
      if (!Number.isInteger(qty) || qty < 1) { refresh(); return; }
      if (qty > line.max) toast('Only ' + line.max + ' of ' + line.name + ' available.', 'error');
      line.qty = Math.min(qty, line.max);
      refresh();
    });
    m.wrap.addEventListener('click', (e) => {
      const sub = e.target.closest('[data-sub]');
      if (sub) {
        const m = byId(sub.dataset.sub);
        if (!m) return;
        const gk = (g) => String(g || '').toLowerCase().split(/[+,\/]/).map((x) => x.trim()).filter(Boolean).sort().join('+');
        const alts = items.filter((x) => x.id !== m.id && x.inStock && gk(x.genericName) && gk(x.genericName) === gk(m.genericName));
        const dlg = modal({
          title: 'Substitutes for ' + m.name + ' (' + m.genericName + ')', wide: true, hideFooter: true,
          body: table([
            { h: 'Medicine', cell: (x) => '<strong>' + esc(x.name) + '</strong><div class="muted">' + esc([x.manufacturer, x.packSize].filter(Boolean).join(' · ')) + '</div>' },
            { h: 'Price', cls: 'num', cell: (x) => money(x.price) },
            { h: 'In stock', cls: 'num', cell: (x) => x.availableQuantity },
            { h: '', cls: 'actions', cell: (x) => '<button type="button" class="btn primary small" data-subadd="' + x.id + '">Add 1</button>' },
          ], alts, 'No other brand with the same salt is in stock.'),
        });
        dlg.wrap.addEventListener('click', (ev) => {
          const a = ev.target.closest('[data-subadd]');
          if (!a) return;
          const x = byId(a.dataset.subadd);
          if (x && addToSale(x, 1)) { toast(x.name + ' added.', 'ok'); dlg.close(); }
        });
        return;
      }
      const rm = e.target.closest('[data-crm]');
      if (rm) { cart.delete(Number(rm.dataset.crm)); refresh(); }
    });
    refresh();
  }

  // ------------------------------------------------------------------ views: counter sale (staff)
  async function viewCounter(live) {
    paintLoading();
    let [items, customers] = await Promise.all([apiList('/Catalog'), safeList('/Customers')]);
    if (!live()) return;

    const sale = new Map(); // medicineId -> { id, name, price, rx, max, qty }
    let q = '';
    let rxChecked = false;
    let doctor = '';
    let custId = '';
    let discount = 0;
    let taxPct = Number(settings.taxPercent) || 0;
    let method = 'Cash';
    let received = '';
    let splitCash = '';
    let splitCard = '';
    const byId = (id) => items.find((x) => String(x.id) === String(id));
    const r2 = (n) => Math.round(n * 100) / 100;

    const custOptions = () => '<option value="">Walk-in customer (no account)</option>' + customers.map((c) =>
      '<option value="' + c.id + '"' + (String(c.id) === String(custId) ? ' selected' : '') + '>' + esc(c.name) +
      (c.phone ? ' - ' + esc(c.phone) : '') + (c.balance > 0 ? ' (owes ' + money(c.balance) + ')' : '') + '</option>').join('');

    // Two columns: medicines to pick on the left, customer + bill always visible on the right (no scrolling to the bottom).
    view().innerHTML =
      '<div class="pos-grid">' +
        '<div class="pos-left">' +
          pageHead('1. Add medicines', '<button type="button" class="btn ghost small" id="c-held"></button>' +
            '<input id="c-search" type="search" style="min-width:260px" placeholder="Search name, generic, company - or scan barcode and press Enter">') +
          '<div class="card flush" id="c-list"></div>' +
        '</div>' +
        '<div class="pos-right">' +
          '<div class="card pos-cust"><div class="grid-2">' +
            '<label style="grid-column:1/-1">Customer<select id="c-cust">' + custOptions() + '</select></label>' +
            '<label class="walk">Name (optional)<input id="c-name" maxlength="200" placeholder="Walk-in customer"></label>' +
            '<label class="walk">Phone (optional)<input id="c-phone" maxlength="30"></label>' +
            '<label style="grid-column:1/-1">Doctor name (from prescription, optional)<input id="c-doctor" maxlength="100" placeholder="Dr. ..."></label>' +
          '</div><div style="margin-top:8px"><button type="button" class="btn ghost small" id="c-newcust">+ New customer (needed for udhaar / credit)</button></div></div>' +
          '<div class="card" id="c-bill"></div>' +
        '</div>' +
      '</div>';

    const isLoose = (m) => /\(loose\)$/i.test(m.name);

    // Anything that is packed as a count of separate pieces can also be sold by the piece:
    // tablets, capsules, sachets, suppositories, ampoules, vials, syringes, pieces (bandages, diapers, wipes ...), test strips.
    // Liquids and creams (ml, g), inhaler doses and single items (1 pc, 1 vial) are sold only as a whole pack.
    // Returns how many pieces are in one pack, or 0 when this medicine is not sold by the piece.
    const PIECE_WORD = /^(tablet|tab|capsule|cap|sachet|suppositor|pessar|ampoule|amp|vial|syringe|lozenge|patch|pad|pc|pcs|piece|pieces|strip|bandage|glove|mask|wipe|diaper|unit)/i;
    function packUnits(m) {
      if (isLoose(m)) return 0;
      const hit = String(m.packSize || '').match(/(\d+)\s*([A-Za-z]+)/);
      if (!hit || !PIECE_WORD.test(hit[2])) return 0;
      const n = parseInt(hit[1], 10);
      return n > 1 ? n : 0;
    }
    const pieceCost = (m) => Math.round(m.price / packUnits(m) * 100) / 100;

    // Adds N single pieces. The pieces live in a "<name> (loose)" item; when it has too few, whole packs are opened from the shelf automatically.
    async function addPieces(m, qty) {
      const per = packUnits(m);
      const looseName = (m.name + ' (loose)').toLowerCase();
      const find = () => items.find((x) => x.name.toLowerCase() === looseName);
      let loose = find();
      const onBill = loose && sale.has(loose.id) ? sale.get(loose.id).qty : 0;
      const need = qty + onBill - (loose ? loose.availableQuantity : 0);
      if (need > 0) {
        const packs = Math.ceil(need / per);
        if (packs > m.availableQuantity) { toast('Only ' + m.availableQuantity + ' pack(s) of ' + m.name + ' in stock.', 'error'); return false; }
        if (packs > 50) { toast('That is too many pieces at once. Add fewer than ' + (50 * per) + '.', 'error'); return false; }
        const r = await attempt(() => api('/Catalog/' + m.id + '/break-pack', { method: 'POST',
          body: { packs, unitsPerPack: per, loosePrice: loose ? null : pieceCost(m) } }));
        if (!r) return false;
        items = await apiList('/Catalog');
        drawList();
        loose = find();
      }
      if (!loose || !loose.inStock) { toast('Pieces of ' + m.name + ' are not available.', 'error'); return false; }
      return addToSale(loose, qty);
    }

    function drawList() {
      const needle = q.trim().toLowerCase();
      // "<name> (loose)" items are only the shelf of single pieces; they are used behind the scenes and not shown as separate medicines
      const names = new Set(items.map((x) => x.name.toLowerCase()));
      const rows = items.filter((m) => !(isLoose(m) && names.has(m.name.replace(/\s*\(loose\)$/i, '').toLowerCase()))).filter((m) => !needle || m.name.toLowerCase().includes(needle) ||
        String(m.category).toLowerCase().includes(needle) ||
        String(m.genericName || '').toLowerCase().includes(needle) ||
        String(m.manufacturer || '').toLowerCase().includes(needle) ||
        String(m.barcode || '') === q.trim());
      const shown = rows.slice(0, 120);
      $('#c-list').innerHTML = table([
        { h: 'Medicine', cell: (m) => '<strong>' + esc(m.name) + '</strong>' +
          (m.requiresPrescription ? ' ' + badge('Prescription needed', 'info') : '') +
          '<div class="muted">' + esc([m.genericName, m.manufacturer, m.packSize].filter(Boolean).join(' · ')) + '</div>' +
          (nearExpiry(m) ? '<div>' + badge('Expires ' + fmtDate(m.nearestExpiry) + ' - sell first', 'warn') + '</div>' : '') },
        { h: 'Price', cls: 'num', cell: (m) => money(m.price) +
          (packUnits(m) ? '<div class="muted">' + money(pieceCost(m)) + ' per piece</div>' : '') },
        { h: 'In stock', cls: 'num', cell: (m) => {
          const lo = packUnits(m) ? items.find((x) => x.name.toLowerCase() === (m.name + ' (loose)').toLowerCase()) : null;
          const loosePcs = lo ? lo.availableQuantity : 0;
          if (!m.inStock && !loosePcs) return badge('Out of stock', 'danger');
          return (m.availableQuantity <= settings.lowStockThreshold ? badge(m.availableQuantity, 'warn') : m.availableQuantity) +
            (loosePcs ? '<div class="muted">+ ' + loosePcs + ' loose pieces</div>' : '');
        } },
        { h: 'Quantity', cls: 'actions', cell: (m) => {
          const per = packUnits(m);
          const lo = per ? items.find((x) => x.name.toLowerCase() === (m.name + ' (loose)').toLowerCase()) : null;
          const canSell = m.inStock || (lo && lo.inStock);
          if (!canSell) return m.genericName ? '<button class="btn ghost small" data-sub="' + m.id + '">Substitutes</button>' : '<button class="btn ghost small" disabled>Unavailable</button>';
          if (!per) {
            return '<div class="qty-cell"><span class="qty-row"><input type="number" min="1" max="' + m.availableQuantity + '" value="1" data-qty="' + m.id + '">' +
              '<button class="btn primary small" data-add="' + m.id + '">Add</button></span></div>';
          }
          // medicines sold by the pack and by the piece: type how many packs and/or how many pieces
          return '<div class="qty-cell"><span class="qty-row">' +
            '<label class="qty-lbl">Pack<input type="number" min="0" value="1" data-qty="' + m.id + '"></label>' +
            '<label class="qty-lbl">Piece<input type="number" min="0" placeholder="0" data-piece="' + m.id + '"></label>' +
            '<button class="btn primary small" data-add="' + m.id + '">Add</button></span></div>';
        } },
      ], shown, needle ? 'No medicine matches your search.' : 'No medicines yet.') +
        (rows.length > shown.length ? '<div class="muted" style="padding:10px 18px">Showing the first ' + shown.length + ' of ' + rows.length + ' items. Type a name, company or barcode to find the rest.</div>' : '');
    }

    function figures() {
      const lines = Array.from(sale.values());
      const subtotal = r2(lines.reduce((sum, c) => sum + c.price * c.qty, 0));
      const lineDisc = r2(lines.reduce((sum, c) => sum + Math.min(Math.max(0, Number(c.disc) || 0), c.price * c.qty), 0));
      const disc = Math.min(Math.max(0, r2((Number(discount) || 0) + lineDisc)), subtotal);
      const tax = r2((subtotal - disc) * (Number(taxPct) || 0) / 100);
      const total = r2(subtotal - disc + tax);
      let paid;
      if (method === 'Split') paid = r2((Number(splitCash) || 0) + (Number(splitCard) || 0));
      else paid = received === '' ? total : r2(Number(received) || 0);
      return { lines, subtotal, disc, tax, total, paid, change: method === 'Cash' || method === 'Split' ? Math.max(0, r2(paid - total)) : 0, due: Math.max(0, r2(total - paid)) };
    }

    function drawBill() {
      const f = figures();
      const anyRx = f.lines.some((c) => c.rx);
      let pay = '';
      if (f.lines.length) {
        pay = '<div class="toolbar" style="margin-top:12px">' +
          '<label>Extra discount on whole bill (Rs)<input type="number" id="c-disc" min="0" step="0.01" value="' + (discount || 0) + '" style="width:120px"></label>' +
          '<label>Tax %<input type="number" id="c-tax" min="0" max="100" step="0.01" value="' + taxPct + '" style="width:100px"></label>' +
          '<label>Payment<select id="c-pay">' +
            ['Cash', 'Card', 'BankTransfer', 'Split'].map((m) => '<option value="' + m + '"' + (m === method ? ' selected' : '') + '>' +
              (m === 'Split' ? 'Cash + Card' : payLabel(m)) + '</option>').join('') + '</select></label>' +
          (method === 'Split'
            ? '<label>Cash<input type="number" id="c-scash" min="0" step="0.01" value="' + splitCash + '" style="width:120px"></label>' +
              '<label>Card<input type="number" id="c-scard" min="0" step="0.01" value="' + splitCard + '" style="width:120px"></label>'
            : '<label>Amount received<input type="number" id="c-recv" min="0" step="0.01" value="' + received + '" placeholder="' + f.total + '" style="width:140px"></label>') +
          '</div>';
      }
      $('#c-bill').innerHTML =
        '<h3>2. Bill</h3>' +
        table([
          { h: 'Medicine', cell: (c) => '<strong>' + esc(c.name) + '</strong>' + (c.rx ? ' ' + badge('Rx', 'info') : '') },
          { h: 'Price', cls: 'num', cell: (c) => money(c.price) },
          { h: 'Qty', cls: 'num', cell: (c) => '<input type="number" min="1" max="' + c.max + '" value="' + c.qty +
            '" data-cqty="' + c.id + '" style="width:64px;margin:0">' },
          { h: 'Discount (Rs)', cls: 'num', cell: (c) => '<input type="number" min="0" step="0.01" value="' + (c.disc || 0) + '" data-cdisc="' + c.id + '" style="width:72px;margin:0">' },
          { h: 'Total', cls: 'num', cell: (c) => money(c.price * c.qty - Math.min(Math.max(0, Number(c.disc) || 0), c.price * c.qty)) },
          { h: '', cls: 'actions', cell: (c) => '<button type="button" class="icon-btn danger" data-crm="' + c.id + '" title="Remove from bill">&times;</button>' },
        ], f.lines, 'No medicine added yet. Search above and press Add.') +
        (f.lines.length
          ? '<div class="bill-total">Subtotal <strong>' + money(f.subtotal) + '</strong></div>' +
            (f.disc ? '<div class="bill-total">Discount <strong>- ' + money(f.disc) + '</strong></div>' : '') +
            (f.tax ? '<div class="bill-total">Tax (' + taxPct + '%) <strong>' + money(f.tax) + '</strong></div>' : '') +
            '<div class="bill-total">Grand total <strong>' + money(f.total) + '</strong></div>' + pay +
            '<div class="bill-total muted" style="font-size:14px">Paid ' + money(f.paid) +
              (f.change ? ' &middot; <strong style="font-size:16px">Change to give back ' + money(f.change) + '</strong>' : '') +
              (f.due ? ' &middot; <strong style="font-size:16px;color:var(--warn)">Due (udhaar) ' + money(f.due) + '</strong>' : '') + '</div>' +
            '<div class="toolbar" style="margin-top:12px">' +
              (anyRx ? '<label style="display:flex;gap:8px;align-items:center;min-width:260px"><input type="checkbox" id="c-rx"' +
                (rxChecked ? ' checked' : '') + '> Prescription checked (customer showed it)</label>' : '') +
              '<button class="btn ghost" id="c-hold" title="Park this bill and serve the next customer">Hold bill</button>' +
              '<button class="btn primary" id="c-complete">Complete sale and make bill</button>' +
            '</div>'
          : '');
    }

    // medicine whose earliest sellable batch expires within the alert window
    function nearExpiry(m) {
      if (!m.nearestExpiry) return false;
      const days = (new Date(m.nearestExpiry) - new Date()) / 864e5;
      return days <= (Number(settings.expiryAlertDays) || 90);
    }

    // ---- held (parked) bills: kept in this browser only
    const HELD_KEY = 'ali-pharmacy-held-bills';
    const readHeld = () => { try { return JSON.parse(localStorage.getItem(HELD_KEY) || '[]'); } catch (_) { return []; } };
    const writeHeld = (list) => { try { localStorage.setItem(HELD_KEY, JSON.stringify(list)); } catch (_) { toast('Could not save the held bill in this browser.', 'error'); } };
    function drawHeldBtn() { const b = $('#c-held'); if (b) b.textContent = 'Held bills (' + readHeld().length + ')'; }
    function holdBill() {
      const lines = Array.from(sale.values());
      if (!lines.length) { toast('Nothing to hold.', 'error'); return; }
      const list = readHeld();
      list.push({ id: Date.now(), at: new Date().toISOString(), custId, name: $('#c-name').value.trim(), phone: $('#c-phone').value.trim(),
        doctor, rxChecked, discount, taxPct, lines: lines.map((c) => ({ id: c.id, qty: c.qty, disc: c.disc || 0 })) });
      writeHeld(list);
      sale.clear();
      rxChecked = false; doctor = ''; discount = 0; received = ''; splitCash = ''; splitCard = ''; method = 'Cash';
      taxPct = Number(settings.taxPercent) || 0;
      $('#c-name').value = ''; $('#c-phone').value = ''; $('#c-doctor').value = '';
      custId = ''; $('#c-cust').value = ''; syncWalk();
      drawBill(); drawHeldBtn();
      toast('Bill held. Serve the next customer; resume it from "Held bills".', 'ok');
    }
    function resumeBill(id) {
      if (sale.size) { toast('Hold or finish the current bill first.', 'error'); return false; }
      const list = readHeld();
      const h = list.find((x) => x.id === id);
      if (!h) return false;
      let skipped = 0;
      h.lines.forEach((l) => {
        const m = byId(l.id);
        if (!m || !m.inStock) { skipped++; return; }
        const qty = Math.min(l.qty, m.availableQuantity);
        if (qty < l.qty) skipped++;
        sale.set(m.id, { id: m.id, name: m.name, price: m.price, rx: m.requiresPrescription, max: m.availableQuantity, qty, disc: l.disc || 0 });
      });
      custId = h.custId && customers.some((c) => String(c.id) === String(h.custId)) ? String(h.custId) : '';
      $('#c-cust').value = custId; syncWalk();
      $('#c-name').value = h.name || ''; $('#c-phone').value = h.phone || '';
      doctor = h.doctor || ''; $('#c-doctor').value = doctor;
      rxChecked = !!h.rxChecked; discount = h.discount || 0; taxPct = h.taxPct; received = '';
      writeHeld(list.filter((x) => x.id !== id));
      drawBill(); drawHeldBtn();
      toast(skipped ? 'Bill resumed; ' + skipped + ' item(s) changed or ran out of stock.' : 'Bill resumed.', skipped ? 'error' : 'ok');
      return true;
    }
    function showHeld() {
      const list = readHeld();
      const m = modal({
        title: 'Held bills', hideFooter: true, wide: true,
        body: table([
          { h: 'Held at', cell: (h) => fmtDateTime(h.at) },
          { h: 'Customer', cell: (h) => esc(h.name || (h.custId ? (customers.find((c) => String(c.id) === String(h.custId)) || {}).name : '') || 'Walk-in') },
          { h: 'Items', cell: (h) => '<span class="muted">' + esc(h.lines.map((l) => (byId(l.id) ? byId(l.id).name : '?') + ' x' + l.qty).join(', ')) + '</span>' },
          { h: '', cls: 'actions', cell: (h) => '<button class="btn primary small" data-resume="' + h.id + '">Resume</button>' +
            '<button class="btn ghost small" data-drop="' + h.id + '">Delete</button>' },
        ], list, 'No held bills.'),
      });
      m.wrap.addEventListener('click', (ev) => {
        const r = ev.target.closest('[data-resume]');
        if (r && resumeBill(Number(r.dataset.resume))) { m.close(); return; }
        const d = ev.target.closest('[data-drop]');
        if (d) { writeHeld(readHeld().filter((x) => x.id !== Number(d.dataset.drop))); drawHeldBtn(); m.close(); showHeld(); }
      });
    }

    function syncWalk() { $$('.walk', view()).forEach((el) => { el.style.display = custId ? 'none' : ''; }); }

    drawList();
    drawBill();
    syncWalk();
    drawHeldBtn();
    { const s0 = $('#c-search'); if (s0) s0.focus(); }

    function addToSale(m, qty) {
      const have = sale.has(m.id) ? sale.get(m.id).qty : 0;
      if (have + qty > m.availableQuantity) {
        toast('Only ' + m.availableQuantity + ' of ' + m.name + ' in stock' + (have ? ' (' + have + ' already on the bill).' : '.'), 'error');
        return false;
      }
      sale.set(m.id, { id: m.id, name: m.name, price: m.price, rx: m.requiresPrescription, max: m.availableQuantity, qty: have + qty, disc: sale.has(m.id) ? sale.get(m.id).disc : 0 });
      received = '';
      drawBill();
      return true;
    }

    view().oninput = (e) => {
      if (e.target.id === 'c-search') { q = e.target.value; drawList(); }
      if (e.target.id === 'c-doctor') doctor = e.target.value;
    };
    // Barcode scanners type the code and press Enter: the medicine is added to the bill with quantity 1.
    view().onkeydown = async (e) => {
      if (e.target.id !== 'c-search' || e.key !== 'Enter') return;
      e.preventDefault();
      const code = e.target.value.trim();
      if (!code) return;
      const m = items.find((x) => x.barcode && x.barcode === code);
      if (!m) { toast('No medicine with barcode ' + code + ' in the catalog.', 'error'); return; }
      if (!m.inStock) { toast(m.name + ' is out of stock.', 'error'); return; }
      if (addToSale(m, 1)) { toast(m.name + ' added.', 'ok'); }
      e.target.value = '';
      q = '';
      drawList();
    };
    view().onchange = (e) => {
      const t = e.target;
      if (t.id === 'c-cust') { custId = t.value; syncWalk(); return; }
      if (t.id === 'c-pay') { method = t.value; received = ''; drawBill(); return; }
      if (t.id === 'c-disc') { discount = Math.max(0, Number(t.value) || 0); drawBill(); return; }
      if (t.id === 'c-tax') { taxPct = Math.min(100, Math.max(0, Number(t.value) || 0)); drawBill(); return; }
      if (t.id === 'c-recv') { received = t.value; drawBill(); return; }
      if (t.id === 'c-scash') { splitCash = t.value; drawBill(); return; }
      if (t.id === 'c-scard') { splitCard = t.value; drawBill(); return; }
      if (t.id === 'c-rx') { rxChecked = t.checked; return; }
      if (t.dataset && t.dataset.cdisc) {
        const line = sale.get(Number(t.dataset.cdisc));
        if (line) { line.disc = Math.max(0, Number(t.value) || 0); received = ''; drawBill(); }
        return;
      }
      if (t.dataset && t.dataset.cqty) {
        const line = sale.get(Number(t.dataset.cqty));
        if (!line) return;
        const qty = parseInt(t.value, 10);
        if (Number.isInteger(qty) && qty >= 1) {
          if (qty > line.max) toast('Only ' + line.max + ' of ' + line.name + ' in stock.', 'error');
          line.qty = Math.min(qty, line.max);
        }
        received = '';
        drawBill();
      }
    };
    view().onclick = async (e) => {
      if (e.target.id === 'c-held') { showHeld(); return; }
      if (e.target.id === 'c-hold') { holdBill(); return; }
      if (e.target.id === 'c-newcust') {
        modal({
          title: 'New customer',
          body: '<label>Name<input name="name" maxlength="200" required></label><div class="grid-2"><label>Phone<input name="phone" maxlength="30"></label>' +
            '<label>Address<input name="address" maxlength="300"></label></div>',
          onSubmit: async (f) => {
            const c = await api('/Customers', { method: 'POST', body: { name: f.name.value.trim(), phone: f.phone.value.trim() || null, address: f.address.value.trim() || null } });
            customers.push(c);
            customers.sort((a, b) => a.name.localeCompare(b.name));
            custId = String(c.id);
            $('#c-cust').innerHTML = custOptions();
            syncWalk();
            toast('Customer added.', 'ok');
          },
        });
        return;
      }
      const add = e.target.closest('[data-add]');
      if (add) {
        const m = byId(add.dataset.add);
        const row = add.closest('tr');
        const input = row.querySelector('[data-qty]');
        const pieceInput = row.querySelector('[data-piece]');
        let packs = parseInt(input.value, 10) || 0;
        let pieces = pieceInput ? (parseInt(pieceInput.value, 10) || 0) : 0;
        if (!m || packs < 0 || pieces < 0 || (packs === 0 && pieces === 0)) { toast('Enter how many packs or pieces to sell.', 'error'); return; }
        // 12 pieces of a 10-piece pack = 1 pack + 2 pieces
        const per = packUnits(m);
        if (per && pieces >= per) { packs += Math.floor(pieces / per); pieces = pieces % per; }
        let ok = true;
        if (packs > 0) ok = addToSale(m, packs);
        if (ok && pieces > 0) ok = await addPieces(m, pieces);
        if (ok && row.isConnected) { row.querySelector('[data-qty]').value = 1; const pc = row.querySelector('[data-piece]'); if (pc) pc.value = ''; }
        return;
      }
      const rm = e.target.closest('[data-crm]');
      if (rm) { sale.delete(Number(rm.dataset.crm)); received = ''; drawBill(); return; }

      if (e.target.id === 'c-complete') {
        const f = figures();
        if (!f.lines.length) { toast('Add at least one medicine.', 'error'); return; }
        if (f.due > 0 && !custId) { toast('Part payment / credit needs a registered customer. Select or add the customer first.', 'error'); return; }
        if (f.change > 0 && method === 'Card') { toast('Card amount cannot be more than the bill.', 'error'); return; }
        if (method === 'BankTransfer' && f.paid > f.total) { toast('Bank transfer amount cannot be more than the bill.', 'error'); return; }
        let payments;
        if (method === 'Split') payments = [{ method: 'Cash', amount: Number(splitCash) || 0 }, { method: 'Card', amount: Number(splitCard) || 0 }];
        else payments = [{ method, amount: f.paid }];
        payments = payments.filter((p) => p.amount > 0);

        e.target.disabled = true;
        const order = await attempt(() => api('/Orders/counter', {
          method: 'POST',
          body: {
            customerId: custId ? Number(custId) : null,
            customerName: $('#c-name').value.trim() || null, phone: $('#c-phone').value.trim() || null,
            paymentMethod: payments.length ? method : 'Credit',
            payments, discountAmount: f.disc, taxPercent: Number(taxPct) || 0,
            prescriptionChecked: rxChecked, doctorName: doctor.trim() || null,
            items: f.lines.map((c) => ({ medicineId: c.id, quantity: c.qty })),
          },
        }));
        if (!order) { const b = $('#c-complete'); if (b) b.disabled = false; return; }
        toast('Sale completed: ' + order.orderNo, 'ok');
        sale.clear();
        rxChecked = false; doctor = ''; discount = 0; received = ''; splitCash = ''; splitCard = ''; method = 'Cash';
        taxPct = Number(settings.taxPercent) || 0;
        $('#c-doctor').value = '';
        $('#c-name').value = '';
        $('#c-phone').value = '';
        [items, customers] = await Promise.all([apiList('/Catalog'), safeList('/Customers')]);
        $('#c-cust').innerHTML = custOptions();
        drawList();
        drawBill();
        showBill(order.id, null);
        { const s1 = $('#c-search'); if (s1) s1.focus(); }
      }
    };
  }

  // ------------------------------------------------------------------ views: my orders (customer)
  async function viewMyOrders(live) {
    paintLoading();
    const rows = await apiList('/Orders/my');
    if (!live()) return;
    view().innerHTML =
      pageHead('My orders', '<a class="btn primary" href="#/shop">+ Order medicines</a>') +
      '<div class="card flush">' + table([
        { h: 'Order', cell: (o) => '<strong>' + esc(o.orderNo) + '</strong>' },
        { h: 'Date', cell: (o) => fmtDateTime(o.createdAt) },
        { h: 'Items', cls: 'num', cell: (o) => o.itemCount },
        { h: 'Total', cls: 'num', cell: (o) => money(o.totalAmount) },
        { h: 'Status', cell: (o) => orderBadge(o.status) },
        { h: 'Prescription', cell: (o) => rxBadge(o.prescriptionStatus) },
        { h: '', cls: 'actions', cell: (o) => '<button class="btn ghost small" data-bill="' + o.id + '">View bill</button>' },
      ], rows, 'You have not placed any order yet.') + '</div>';

    view().onclick = (e) => {
      const b = e.target.closest('[data-bill]');
      if (b) showBill(b.dataset.bill, () => render());
    };
  }

  // ------------------------------------------------------------------ views: orders (admin)
  async function viewOrders(live, online) {
    // online = true: orders placed on the website (to confirm and hand over); false: bills made at the counter
    let tab = online ? 'Placed' : '';
    const tabs = online
      ? [['Placed', 'Waiting'], ['Confirmed', 'Confirmed'], ['Delivered', 'Delivered'], ['Cancelled', 'Cancelled'], ['', 'All']]
      : [['', 'All'], ['Delivered', 'Sold'], ['Cancelled', 'Voided']];

    view().innerHTML =
      pageHead(online ? 'Online orders' : 'Sales history') +
      (online ? '<p class="muted" style="margin:0 0 12px">Orders placed by customers on the website. Open an order to review the prescription (if the medicine needs one), confirm it, and mark it delivered. The stock is set aside as soon as the customer places the order, and it is given back if the order is cancelled. Delivered orders are counted in your sales and reports.</p>' : '') +
      '<div class="tabs">' + tabs.map(([k, label]) =>
        '<button class="tab ' + (k === tab ? 'active' : '') + '" data-tab="' + k + '">' + label + '</button>').join('') + '</div>' +
      '<div class="card flush" id="orders-body"></div>';

    async function load() {
      $('#orders-body').innerHTML = '<div class="loading">Loading...</div>';
      const rows = (await apiList('/Orders' + (tab ? '?status=' + tab : ''))).filter((o) => (online ? !o.isWalkIn : o.isWalkIn));
      if (!live() || !$('#orders-body')) return;
      $('#orders-body').innerHTML = table([
        { h: 'Order', cell: (o) => '<strong>' + esc(o.orderNo) + '</strong>' },
        { h: 'Date', cell: (o) => fmtDateTime(o.createdAt) },
        { h: 'Customer', cell: (o) => esc(o.customerName) },
        { h: 'Type', cell: (o) => (o.isWalkIn ? badge('Counter', 'info') : '<span class="muted">Online</span>') },
        { h: 'Items', cls: 'num', cell: (o) => o.itemCount },
        { h: 'Total', cls: 'num', cell: (o) => money(o.totalAmount) },
        { h: 'Payment', cell: (o) => esc(payLabel(o.paymentMethod)) + (o.isWalkIn && o.status === 'Delivered' && o.dueNow > 0 ? ' ' + badge('Due ' + money(o.dueNow), 'warn') : '') },
        { h: 'Status', cell: (o) => orderBadge(o.status) },
        { h: 'Prescription', cell: (o) => rxBadge(o.prescriptionStatus) },
        { h: '', cls: 'actions', cell: (o) => {
          const review = isManager() && o.status === 'Placed' && o.prescriptionStatus === 'Pending';
          return '<button class="btn ' + (review ? 'primary' : 'ghost') + ' small" data-bill="' + o.id + '">' +
            (review ? 'Review prescription' : 'Open') + '</button>';
        } },
      ], rows, online ? 'No online orders here.' : 'No bills here.');
    }

    view().onclick = async (e) => {
      const t = e.target.closest('[data-tab]');
      if (t) {
        tab = t.dataset.tab;
        $$('.tab', view()).forEach((x) => x.classList.toggle('active', x === t));
        await load();
        return;
      }
      const b = e.target.closest('[data-bill]');
      if (b) showBill(b.dataset.bill, load);
    };
    await load();
  }

  // ------------------------------------------------------------------ views: patients
  async function viewPatients(live) {
    paintLoading();
    let list = [];

    async function load() {
      list = await apiList('/Patient');
      if (!live()) return;
      view().innerHTML =
        pageHead('Online customers') +
        '<p class="muted" style="margin:0 0 12px">People who created an account on the online shop. This is not your counter customer list (see Customer Udhaar for that). ' +
        'Block an account to stop it from logging in. An account that has orders cannot be deleted.</p>' +
        '<div class="card flush">' + table([
          { h: 'Username', cell: (p) => '<strong>' + esc(p.userName) + '</strong>' },
          { h: 'Name', cell: (p) => esc([p.firstName, p.lastName].filter(Boolean).join(' ')) },
          { h: 'Email', cell: (p) => esc(p.email) },
          { h: 'Phone', cell: (p) => esc(p.phone || '-') },
          { h: 'Address', cell: (p) => esc(p.address || '-') },
          { h: 'Orders', cls: 'num', cell: (p) => p.orders },
          { h: 'Status', cell: (p) => (p.isBlocked ? badge('Blocked', 'danger') : badge('Active', 'ok')) },
          { h: '', cls: 'actions', cell: (p) => {
            const u = esc(p.userName);
            return '<button class="btn ghost small" data-act="' + (p.isBlocked ? 'unblock' : 'block') + '" data-user="' + u + '">' + (p.isBlocked ? 'Unblock' : 'Block') + '</button> ' +
              (p.orders === 0 ? '<button class="btn danger small" data-act="delete" data-user="' + u + '">Delete</button>' : '');
          } },
        ], list, 'No customers have registered on the online shop yet.') + '</div>';
    }

    view().onclick = async (e) => {
      const b = e.target.closest('[data-act]');
      if (!b) return;
      const user = b.dataset.user;
      const act = b.dataset.act;
      if (act === 'delete') {
        if (!(await confirmBox('Delete the account "' + user + '"? This cannot be undone.'))) return;
        const ok = await attempt(async () => { await api('/Patient/' + encodeURIComponent(user), { method: 'DELETE' }); return true; });
        if (ok) { toast('Customer deleted.', 'ok'); await load(); }
      } else if (act === 'block' || act === 'unblock') {
        if (act === 'block' && !(await confirmBox('Block "' + user + '"? They will not be able to log in.'))) return;
        const ok = await attempt(async () => { await api('/Patient/' + encodeURIComponent(user) + '/' + act, { method: 'POST' }); return true; });
        if (ok) { toast(act === 'block' ? 'Customer blocked.' : 'Customer unblocked.', 'ok'); await load(); }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ views: staff (admin)
  const roleLabel = (r) => ({ ADMIN: 'Admin', PHARMACIST: 'Pharmacist', CASHIER: 'Cashier', INVENTORY: 'Inventory Manager', ACCOUNTANT: 'Accountant', PATIENT: 'Customer' }[r] || r);

  async function viewStaff(live) {
    paintLoading();
    let list = [];

    async function load() {
      list = await apiList('/Auth/staff');
      if (!live()) return;
      view().innerHTML =
        pageHead('Staff accounts', '<button class="btn primary" data-act="add">+ Add staff</button>') +
        '<div class="card"><div class="muted">Admin: everything. Pharmacist: sales, stock, returns, reports. Cashier: counter sales, customers, closing. Inventory Manager: medicines, purchasing, stock. Accountant: reports, expenses, supplier payments. See <a href="#/roles">Roles &amp; Permissions</a>.</div></div>' +
        '<div class="card flush">' + table([
          { h: 'Username', cell: (u) => '<strong>' + esc(u.userName) + '</strong>' },
          { h: 'Name', cell: (u) => esc(u.fullName) },
          { h: 'Role', cell: (u) => badge(roleLabel(u.role), u.role === 'ADMIN' ? 'danger' : u.role === 'PHARMACIST' ? 'info' : 'warn') },
          { h: 'Email', cell: (u) => esc(u.email || '-') },
          { h: 'Phone', cell: (u) => esc(u.phone || '-') },
          { h: 'Status', cell: (u) => (u.isDisabled ? badge('Disabled', 'danger') : badge('Active', 'ok')) },
          { h: '', cls: 'actions', cell: (u) =>
            '<button class="btn ghost small" data-act="reset" data-user="' + esc(u.userName) + '">Reset password</button>' +
            (u.isDisabled
              ? '<button class="btn ok small" data-act="enable" data-user="' + esc(u.userName) + '">Enable</button>'
              : '<button class="btn danger small" data-act="disable" data-user="' + esc(u.userName) + '">Disable</button>') },
        ], list, 'No staff yet.') + '</div>';
    }

    function openAdd() {
      modal({
        title: 'Add staff account',
        body:
          '<div class="grid-2"><label>First name<input name="firstName" required></label>' +
          '<label>Last name<input name="lastName" required></label></div>' +
          '<div class="grid-2"><label>Username<input name="userName" required></label>' +
          '<label>Role<select name="role"><option value="CASHIER">Cashier</option><option value="PHARMACIST">Pharmacist</option>' +
          '<option value="INVENTORY">Inventory Manager</option><option value="ACCOUNTANT">Accountant</option>' +
          '<option value="ADMIN">Admin</option></select></label></div>' +
          '<div class="grid-2"><label>Email<input name="email" type="email" required></label>' +
          '<label>Phone<input name="phone"></label></div>' +
          '<label>Password (min 8 characters)<input name="password" type="password" minlength="8" required></label>',
        onSubmit: async (f) => {
          await api('/Auth/staff', { method: 'POST', body: {
            firstName: f.firstName.value.trim(), lastName: f.lastName.value.trim(), userName: f.userName.value.trim(),
            email: f.email.value.trim(), phone: f.phone.value.trim() || null, password: f.password.value, role: f.role.value,
          } });
          toast('Staff account created.', 'ok');
          await load();
        },
      });
    }

    view().onclick = async (e) => {
      const b = e.target.closest('[data-act]');
      if (!b) return;
      const user = b.dataset.user;
      const act = b.dataset.act;
      if (act === 'add') { openAdd(); return; }
      if (act === 'reset') {
        modal({
          title: 'Reset password for ' + user,
          submitText: 'Change password',
          body: '<label>New password (min 8 characters)<input name="pw" type="password" minlength="8" required></label>',
          onSubmit: async (f) => {
            await api('/Auth/staff/' + encodeURIComponent(user) + '/reset-password', { method: 'POST', body: { newPassword: f.pw.value } });
            toast('Password changed.', 'ok');
          },
        });
        return;
      }
      if (act === 'disable' && !(await confirmBox('Disable ' + user + '? They will not be able to log in.', 'Disable'))) return;
      const ok = await attempt(async () => { await api('/Auth/staff/' + encodeURIComponent(user) + '/' + act, { method: 'POST' }); return true; });
      if (ok) { toast('Done.', 'ok'); await load(); }
    };
    await load();
  }

  // ------------------------------------------------------------------ views: audit log (admin)
  async function viewAudit(live) {
    let q = '';
    view().innerHTML =
      pageHead('Audit log', '<input id="audit-search" type="search" placeholder="Search user, action or details">') +
      '<div class="card flush" id="audit-body"></div>';

    async function load() {
      $('#audit-body').innerHTML = '<div class="loading">Loading...</div>';
      const rows = await apiList('/Audit?take=300' + (q ? '&search=' + encodeURIComponent(q) : ''));
      if (!live() || !$('#audit-body')) return;
      $('#audit-body').innerHTML = table([
        { h: 'When', cell: (a) => fmtDateTime(a.at) },
        { h: 'User', cell: (a) => '<strong>' + esc(a.userName) + '</strong>' },
        { h: 'Action', cell: (a) => badge(a.action, 'info') },
        { h: 'Details', cell: (a) => esc(a.details) },
      ], rows, 'Nothing recorded yet.');
    }

    let timer = null;
    view().oninput = (e) => {
      if (e.target.id !== 'audit-search') return;
      q = e.target.value.trim();
      clearTimeout(timer);
      timer = setTimeout(load, 300);
    };
    await load();
  }

  // ================================================================== NEW SCREENS (billing, returns, purchasing, finance)
  const safeList = async (p) => { try { return await apiList(p); } catch { return []; } };
  const localDate = (d = new Date()) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
  const monthStart = () => localDate().slice(0, 8) + '01';
  const payLabel = (m) => (m === 'BankTransfer' ? 'Bank transfer' : m);
  const payOptions = (sel) => ['Cash', 'Card', 'BankTransfer'].map((m) =>
    '<option value="' + m + '"' + (m === sel ? ' selected' : '') + '>' + payLabel(m) + '</option>').join('');
  const signed = (n) => (n > 0 ? '+' + n : String(n));

  function downloadCsv(name, headers, rows) {
    const cell = (v) => '"' + String(v ?? '').replace(/"/g, '""') + '"';
    const text = [headers].concat(rows).map((r) => r.map(cell).join(',')).join('\r\n');
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob(['﻿' + text], { type: 'text/csv;charset=utf-8' }));
    a.download = name;
    document.body.appendChild(a);
    a.click();
    a.remove();
  }

  // ------------------------------------------------------------------ sales returns
  async function viewReturns(live) {
    paintLoading();
    const rows = await apiList('/SaleReturns');
    if (!live()) return;
    view().innerHTML =
      pageHead('Sales returns') +
      '<div class="card"><div class="muted">To take medicine back: open the bill in <strong>Sales History</strong> and press <strong>Return items</strong> (Admin / Pharmacist).</div></div>' +
      '<div class="card flush">' + table([
        { h: 'Return', cell: (r) => '<strong>' + esc(r.returnNo) + '</strong>' },
        { h: 'Date', cell: (r) => fmtDateTime(r.at) },
        { h: 'Bill', cell: (r) => '<a href="#" data-bill="' + r.orderId + '">' + esc(r.orderNo) + '</a>' },
        { h: 'Customer', cell: (r) => esc(r.customerName) },
        { h: 'Items', cell: (r) => r.items.map((i) => esc(i.medicineName) + ' x' + i.quantity).join('<br>') },
        { h: 'Stock', cell: (r) => (r.restocked ? badge('Back on shelf', 'ok') : badge('Written off', 'danger')) },
        { h: 'Refund', cls: 'num', cell: (r) => money(r.refundAmount) },
        { h: 'Cash paid back', cls: 'num', cell: (r) => money(r.cashRefund) },
        { h: 'Udhaar reduced', cls: 'num', cell: (r) => money(r.ledgerAdjustment) },
        { h: 'Reason', cell: (r) => esc(r.reason || '-') },
        { h: 'By', cell: (r) => esc(r.createdBy) },
      ], rows, 'No returns yet.') + '</div>';
    view().onclick = (e) => {
      const b = e.target.closest('[data-bill]');
      if (b) { e.preventDefault(); showBill(b.dataset.bill, null); }
    };
  }

  // ------------------------------------------------------------------ customer ledger (udhaar)
  async function viewLedger(live) {
    paintLoading();
    let list = [];
    let q = '';

    async function load() {
      list = await apiList('/Customers' + (q ? '?search=' + encodeURIComponent(q) : ''));
      if (!live()) return;
      draw();
    }

    function draw() {
      const owed = list.reduce((s, c) => s + Math.max(0, c.balance), 0);
      const body = $('#cust-body');
      if (!body) return;
      body.innerHTML =
        '<div class="muted" style="padding:12px 18px">Total udhaar (customers owe you): <strong>' + money(owed) + '</strong></div>' +
        table([
          { h: 'Customer', cell: (c) => '<strong>' + esc(c.name) + '</strong>' },
          { h: 'Phone', cell: (c) => esc(c.phone || '-') },
          { h: 'Address', cell: (c) => esc(c.address || '-') },
          { h: 'Balance (udhaar)', cls: 'num', cell: (c) => (c.balance > 0 ? badge(money(c.balance), 'warn') : money(c.balance)) },
          { h: 'Credit limit', cls: 'num', cell: (c) => (c.creditLimit > 0 ? money(c.creditLimit) : '<span class="muted">No limit</span>') },
          { h: '', cls: 'actions', cell: (c) =>
            (c.balance > 0 && c.phone ? '<button class="btn ghost small" data-act="wa" data-id="' + c.id + '">WhatsApp reminder</button>' : '') +
            '<button class="btn ghost small" data-act="open" data-id="' + c.id + '">Ledger / history</button>' +
            '<button class="btn ghost small" data-act="edit" data-id="' + c.id + '">Edit</button>' },
        ], list, 'No customers yet.');
    }

    function form(c) {
      return '<label>Name<input autocomplete="off" name="name" maxlength="200" required value="' + esc(c ? c.name : '') + '"></label>' +
        '<div class="grid-2"><label>Phone<input autocomplete="off" name="phone" maxlength="30" value="' + esc(c ? c.phone || '' : '') + '"></label>' +
        '<label>Address<input autocomplete="off" name="address" maxlength="300" value="' + esc(c ? c.address || '' : '') + '"></label></div>' +
        '<label>Credit limit - most udhaar allowed (Rs, 0 = no limit)<input autocomplete="off" name="creditLimit" type="number" min="0" step="1" value="' + (c && c.creditLimit ? c.creditLimit : 0) + '"></label>';
    }

    function openForm(c) {
      modal({
        title: c ? 'Edit customer' : 'New customer', body: form(c),
        onSubmit: async (f) => {
          const body = { name: f.name.value.trim(), phone: f.phone.value.trim() || null, address: f.address.value.trim() || null, creditLimit: Math.max(0, Number(f.creditLimit.value) || 0) };
          await api('/Customers' + (c ? '/' + c.id : ''), { method: c ? 'PUT' : 'POST', body });
          toast('Customer saved.', 'ok');
          await load();
        },
      });
    }

    // customers who bought 20-45 days ago and have not come back: send a WhatsApp reminder
    async function openRefills() {
      const rows = await attempt(() => apiList('/Customers/refills?minDays=20&maxDays=45'));
      if (!rows) return;
      const m = modal({
        title: 'Refill reminders (bought 20-45 days ago, not back since)', wide: true, hideFooter: true,
        body: table([
          { h: 'Customer', cell: (r) => '<strong>' + esc(r.name) + '</strong><div class="muted">' + esc(r.phone || 'no phone') + '</div>' },
          { h: 'Last bought', cell: (r) => fmtDate(r.lastBought) + ' <span class="muted">(' + r.daysAgo + ' days ago)</span>' },
          { h: 'Medicines', cell: (r) => '<span class="muted">' + esc(r.medicines.join(', ')) + '</span>' },
          { h: '', cls: 'actions', cell: (r) => (r.phone ? '<button class="btn primary small" data-wa="' + r.customerId + '">WhatsApp</button>' : '') },
        ], rows, 'No one to remind right now.'),
      });
      m.wrap.addEventListener('click', (ev) => {
        const b = ev.target.closest('[data-wa]');
        if (!b) return;
        const r = rows.find((x) => String(x.customerId) === b.dataset.wa);
        if (r) window.open(whatsappUrl(r.phone, 'Dear ' + r.name + ', this is ' + settings.shopName + '. Your medicines (' + r.medicines.slice(0, 4).join(', ') +
          ') may be running out. We are ready whenever you need a refill. Thank you!'), '_blank');
      });
    }

    async function openDetails(id) {
      const d = await attempt(() => api('/Customers/' + id));
      if (!d) return;
      const m = modal({
        title: d.name, wide: true, hideFooter: true,
        body:
          '<div class="stats"><div class="stat"><span>Phone</span><strong style="font-size:16px">' + esc(d.phone || '-') + '</strong></div>' +
          '<div class="stat ' + (d.balance > 0 ? 'warn' : '') + '"><span>Balance (udhaar)</span><strong>' + money(d.balance) + '</strong></div></div>' +
          (d.balance > 0 ? '<div style="margin-bottom:12px"><button type="button" class="btn primary" data-pay>Receive payment</button></div>' : '') +
          '<h3>Ledger</h3>' + table([
            { h: 'Date', cell: (e) => fmtDateTime(e.at) },
            { h: 'Type', cell: (e) => badge(e.type, e.type === 'Sale' ? 'warn' : 'ok') },
            { h: 'Note', cell: (e) => esc(e.note || '') + (e.paymentMethod ? ' <span class="muted">(' + esc(payLabel(e.paymentMethod)) + ')</span>' : '') },
            { h: 'Amount', cls: 'num', cell: (e) => (e.amount > 0 ? '+' : '') + money(e.amount) },
            { h: 'Balance', cls: 'num', cell: (e) => money(e.balance) },
          ], d.ledger, 'No credit entries yet.') +
          '<h3 style="margin-top:16px">Purchase history</h3>' + table([
            { h: 'Bill', cell: (o) => '<a href="#" data-bill="' + o.id + '">' + esc(o.orderNo) + '</a>' },
            { h: 'Date', cell: (o) => fmtDateTime(o.createdAt) },
            { h: 'Medicines', cell: (o) => '<span class="muted">' + esc((o.items || []).join(', ')) + '</span>' },
            { h: 'Total', cls: 'num', cell: (o) => money(o.totalAmount) },
            { h: 'Status', cell: (o) => orderBadge(o.status) },
          ], d.orders, 'No bills yet.'),
      });
      m.wrap.addEventListener('click', (e) => {
        const b = e.target.closest('[data-bill]');
        if (b) { e.preventDefault(); showBill(b.dataset.bill, null); return; }
        if (e.target.closest('[data-pay]')) {
          modal({
            title: 'Receive payment from ' + d.name, submitText: 'Save payment',
            body: '<p class="muted" style="margin:0">Outstanding: <strong>' + money(d.balance) + '</strong></p>' +
              '<div class="grid-2"><label>Amount<input name="amount" type="number" min="0.01" step="0.01" max="' + d.balance + '" value="' + d.balance + '" required></label>' +
              '<label>Method<select name="method">' + payOptions('Cash') + '</select></label></div>' +
              '<label>Note<input name="note" maxlength="300"></label>',
            onSubmit: async (f) => {
              await api('/Customers/' + d.id + '/payment', { method: 'POST', body: { amount: Number(f.amount.value), method: f.method.value, note: f.note.value.trim() || null } });
              toast('Payment received.', 'ok');
              m.close();
              await load();
            },
          });
        }
      });
    }

    view().innerHTML =
      pageHead('Customer ledger (udhaar)', '<input id="cust-search" type="search" placeholder="Search name or phone" style="min-width:240px">' +
        '<button class="btn ghost" data-act="refills">Refill reminders</button>' +
        '<button class="btn primary" data-act="new">+ New customer</button>') +
      '<div class="card flush" id="cust-body"></div>';
    let timer;
    view().oninput = (e) => {
      if (e.target.id !== 'cust-search') return;
      q = e.target.value.trim();
      clearTimeout(timer);
      timer = setTimeout(load, 300);
    };
    view().onclick = (e) => {
      const b = e.target.closest('[data-act]');
      if (!b) return;
      if (b.dataset.act === 'new') openForm(null);
      if (b.dataset.act === 'refills') openRefills();
      if (b.dataset.act === 'edit') openForm(list.find((c) => String(c.id) === b.dataset.id));
      if (b.dataset.act === 'open') openDetails(b.dataset.id);
      if (b.dataset.act === 'wa') {
        const c = list.find((x) => String(x.id) === b.dataset.id);
        if (c) {
          window.open(whatsappUrl(c.phone, 'Dear ' + c.name + ', this is a friendly reminder from ' + settings.shopName + ': your pending balance is ' +
            money(c.balance) + '. Please pay at your earliest convenience.' + payHelp() + '\n\nThank you!'), '_blank');
        }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ reorder list (what to buy)
  async function viewReorder(live) {
    let days = 30;
    let cover = 30;
    let rows = [];

    view().innerHTML =
      pageHead('Reorder list (what to buy)', '<button class="btn ghost" id="ro-copy">Copy list</button><button class="btn ghost" id="ro-print">Print</button>') +
      '<div class="toolbar">' +
        '<label>Look at sales of last (days)<input id="ro-days" type="number" min="1" max="365" value="' + days + '"></label>' +
        '<label>Stock should last (days)<input id="ro-cover" type="number" min="1" max="365" value="' + cover + '"></label>' +
      '</div>' +
      '<div class="card flush" id="ro-body"><div class="loading">Loading...</div></div>';

    async function load() {
      rows = await apiList('/Stock/reorder?days=' + days + '&cover=' + cover);
      if (!live()) return;
      $('#ro-body').innerHTML = table([
        { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicineName) + '</strong>' },
        { h: 'In stock', cls: 'num', cell: (r) => (r.availableQuantity <= settings.lowStockThreshold ? badge(r.availableQuantity, 'warn') : r.availableQuantity) },
        { h: 'Sold (' + days + ' days)', cls: 'num', cell: (r) => r.soldQuantity },
        { h: 'Per day', cls: 'num', cell: (r) => r.perDay },
        { h: 'Days left', cls: 'num', cell: (r) => (r.daysLeft == null ? '-' : r.daysLeft) },
        { h: 'Suggested to buy', cls: 'num', cell: (r) => '<strong>' + r.suggestedOrder + '</strong>' },
      ], rows, 'Nothing needs reordering right now.');
    }

    view().onchange = (e) => {
      if (e.target.id === 'ro-days') { days = Math.min(365, Math.max(1, parseInt(e.target.value, 10) || 30)); load(); }
      if (e.target.id === 'ro-cover') { cover = Math.min(365, Math.max(1, parseInt(e.target.value, 10) || 30)); load(); }
    };
    view().onclick = async (e) => {
      if (e.target.id === 'ro-print') { window.print(); return; }
      if (e.target.id === 'ro-copy') {
        const text = rows.filter((r) => r.suggestedOrder > 0).map((r) => r.medicineName + ' - ' + r.suggestedOrder).join('\n');
        try { await navigator.clipboard.writeText(text); toast('List copied. Paste it in WhatsApp or a note.', 'ok'); }
        catch (_) { toast('Could not copy. Use Print instead.', 'error'); }
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ stock adjustment / damaged / expired
  async function viewAdjust(live) {
    paintLoading();
    let batches = await apiList('/Stock/batches');
    if (!live()) return;
    let q = '';

    function draw() {
      const needle = q.toLowerCase();
      const rows = batches.filter((b) => !needle || b.medicineName.toLowerCase().includes(needle) || b.batchNo.toLowerCase().includes(needle));
      $('#adj-body').innerHTML = table([
        { h: 'Medicine', cell: (b) => '<strong>' + esc(b.medicineName) + '</strong>' },
        { h: 'Batch', cell: (b) => esc(b.batchNo) },
        { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) + ' ' + expiryBadge(b.daysToExpiry) },
        { h: 'Remaining', cls: 'num', cell: (b) => b.quantityRemaining },
        { h: '', cls: 'actions', cell: (b) => '<button class="btn ghost small" data-adj="' + b.batchId + '">Adjust / write off</button>' },
      ], rows, 'No batches with stock.');
    }

    view().innerHTML =
      pageHead('Stock adjustment', '<input id="adj-search" type="search" placeholder="Search medicine or batch" style="min-width:260px">') +
      '<div class="card"><div class="muted">Use this to correct a wrong count, or to remove damaged / expired medicine from stock. Every change needs a reason and is saved in Stock Movements and the Audit Log.</div></div>' +
      '<div class="card flush" id="adj-body"></div>';
    draw();

    view().oninput = (e) => { if (e.target.id === 'adj-search') { q = e.target.value.trim(); draw(); } };
    view().onclick = (e) => {
      const btn = e.target.closest('[data-adj]');
      if (!btn) return;
      const b = batches.find((x) => String(x.batchId) === btn.dataset.adj);
      if (!b) return;
      modal({
        title: 'Adjust ' + b.medicineName + ' (batch ' + b.batchNo + ')', submitText: 'Save',
        body: '<p class="muted" style="margin:0">Currently in this batch: <strong>' + b.quantityRemaining + '</strong></p>' +
          '<div class="grid-2"><label>What happened<select name="type"><option value="Damaged">Damaged (remove)</option>' +
          '<option value="Expired">Expired (remove)</option><option value="Adjustment">Count correction (+ / -)</option></select></label>' +
          '<label>Quantity<input name="qty" type="number" step="1" required placeholder="e.g. 5"></label></div>' +
          '<label>Reason<input name="note" maxlength="300" required></label>',
        onSubmit: async (f) => {
          let qty = parseInt(f.qty.value, 10);
          if (!Number.isInteger(qty) || qty === 0) throw new Error('Enter a quantity.');
          if (f.type.value !== 'Adjustment') qty = -Math.abs(qty);
          await api('/Stock/adjust', { method: 'POST', body: { batchId: b.batchId, quantityChange: qty, type: f.type.value, note: f.note.value.trim() } });
          toast('Stock updated.', 'ok');
          batches = await apiList('/Stock/batches');
          draw();
        },
      });
    };
  }

  // ------------------------------------------------------------------ stock movements
  async function viewMovements(live) {
    let type = '';
    let q = '';
    const types = ['', 'Purchase', 'Sale', 'Void', 'Return', 'ReturnWrittenOff', 'Adjustment', 'Damaged', 'Expired', 'SupplierReturn'];
    view().innerHTML =
      pageHead('Stock movements', '<input id="mv-search" type="search" placeholder="Search medicine / reference" style="min-width:240px">' +
        '<select id="mv-type" style="margin:0">' + types.map((t) => '<option value="' + t + '">' + (t || 'All types') + '</option>').join('') + '</select>') +
      '<div class="card flush" id="mv-body"><div class="loading">Loading...</div></div>';
    let rows = [];

    function draw() {
      const needle = q.toLowerCase();
      const shown = rows.filter((r) => !needle || r.medicineName.toLowerCase().includes(needle) || String(r.reference || '').toLowerCase().includes(needle));
      $('#mv-body').innerHTML = table([
        { h: 'Date', cell: (r) => fmtDateTime(r.at) },
        { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicineName) + '</strong>' },
        { h: 'Batch', cell: (r) => esc(r.batchNo || '-') },
        { h: 'Type', cell: (r) => badge(r.type, r.quantity > 0 ? 'ok' : r.quantity < 0 ? 'warn' : 'info') },
        { h: 'Qty', cls: 'num', cell: (r) => '<strong>' + signed(r.quantity) + '</strong>' },
        { h: 'Reference', cell: (r) => esc(r.reference || '-') },
        { h: 'Note', cell: (r) => esc(r.note || '') },
        { h: 'By', cell: (r) => esc(r.createdBy) },
      ], shown, 'No stock movements.');
    }
    async function load() {
      rows = await apiList('/Stock/transactions?take=500' + (type ? '&type=' + encodeURIComponent(type) : ''));
      if (live() && $('#mv-body')) draw();
    }
    view().oninput = (e) => { if (e.target.id === 'mv-search') { q = e.target.value.trim(); draw(); } };
    view().onchange = async (e) => { if (e.target.id === 'mv-type') { type = e.target.value; await load(); } };
    await load();
  }

  // ------------------------------------------------------------------ returns to supplier
  async function viewSupReturns(live) {
    paintLoading();
    let list = await apiList('/SupplierReturns');
    if (!live()) return;

    function draw() {
      $('#sr-body').innerHTML = table([
        { h: 'Return', cell: (r) => '<strong>' + esc(r.returnNo) + '</strong>' },
        { h: 'Date', cell: (r) => fmtDateTime(r.at) },
        { h: 'Supplier', cell: (r) => esc(r.supplierName) },
        { h: 'Items', cell: (r) => r.items.map((i) => esc(i.medicineName) + ' (' + esc(i.batchNo) + ') x' + i.quantity).join('<br>') },
        { h: 'Credit', cls: 'num', cell: (r) => money(r.totalCredit) },
        { h: 'Reason', cell: (r) => esc(r.reason || '-') },
        { h: 'By', cell: (r) => esc(r.createdBy) },
      ], list, 'No returns to suppliers yet.');
    }

    async function openNew() {
      const [sups, batches] = await Promise.all([apiList('/Suppliers'), apiList('/Stock/batches')]);
      if (!sups.length) { toast('No suppliers yet.', 'error'); return; }
      const m = modal({
        title: 'Return medicines to supplier', wide: true, submitText: 'Save return',
        body: '<div class="grid-2"><label>Supplier<select name="supplierId">' + sups.map((s) => '<option value="' + s.id + '">' + esc(s.name) + '</option>').join('') + '</select></label>' +
          '<label>Reason<input name="reason" maxlength="300" placeholder="Expired, damaged, wrong item..."></label></div>' +
          '<div id="sr-batches"></div>',
        onSubmit: async (f) => {
          const items = $$('[data-sr]', f).map((i) => ({ batchId: Number(i.dataset.sr), quantity: parseInt(i.value, 10) || 0 })).filter((i) => i.quantity > 0);
          if (!items.length) throw new Error('Enter a quantity for at least one batch.');
          const r = await api('/SupplierReturns', { method: 'POST', body: { supplierId: Number(f.supplierId.value), reason: f.reason.value.trim() || null, items } });
          toast('Saved. Credit ' + money(r.totalCredit), 'ok');
          list = await apiList('/SupplierReturns');
          draw();
        },
      });
      const paint = () => {
        const sid = Number(m.form.supplierId.value);
        const mine = batches.filter((b) => b.supplierId === sid);
        $('#sr-batches', m.wrap).innerHTML = table([
          { h: 'Medicine', cell: (b) => esc(b.medicineName) },
          { h: 'Batch', cell: (b) => esc(b.batchNo) },
          { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) },
          { h: 'In stock', cls: 'num', cell: (b) => b.quantityRemaining },
          { h: 'Cost', cls: 'num', cell: (b) => money(b.costPrice) },
          { h: 'Return qty', cls: 'num', cell: (b) => '<input type="number" min="0" max="' + b.quantityRemaining + '" value="0" data-sr="' + b.batchId + '" style="width:80px;margin:0">' },
        ], mine, 'No stock from this supplier.');
      };
      m.form.supplierId.addEventListener('change', paint);
      paint();
    }

    view().innerHTML = pageHead('Returns to supplier', '<button class="btn primary" data-act="new">+ New return</button>') +
      '<div class="card flush" id="sr-body"></div>';
    draw();
    view().onclick = (e) => { if (e.target.closest('[data-act="new"]')) openNew(); };
  }

  // ------------------------------------------------------------------ purchase orders
  async function viewPO(live) {
    paintLoading();
    let list = await apiList('/PurchaseOrders');
    if (!live()) return;
    const stBadge = (s) => badge(s, s === 'Received' ? 'ok' : s === 'Cancelled' ? 'danger' : s === 'PartiallyReceived' ? 'info' : 'warn');

    function draw() {
      $('#po-body').innerHTML = table([
        { h: 'PO', cell: (p) => '<strong>' + esc(p.poNo) + '</strong>' },
        { h: 'Date', cell: (p) => fmtDate(p.createdAt) },
        { h: 'Supplier', cell: (p) => esc(p.supplierName) },
        { h: 'Expected', cell: (p) => fmtDate(p.expectedDate) },
        { h: 'Items', cls: 'num', cell: (p) => p.items.length },
        { h: 'Total', cls: 'num', cell: (p) => money(p.total) },
        { h: 'Status', cell: (p) => stBadge(p.status) },
        { h: '', cls: 'actions', cell: (p) => '<button class="btn ghost small" data-act="view" data-id="' + p.id + '">View</button>' +
          (p.status === 'Open' ? '<button class="btn danger small" data-act="cancel" data-id="' + p.id + '">Cancel</button>' : '') },
      ], list, 'No purchase orders yet.');
    }

    async function openNew() {
      const [sups, meds, low] = await Promise.all([apiList('/Suppliers'), apiList('/Catalog'), safeList('/Stock/low')]);
      if (!sups.length) { toast('Add a supplier first.', 'error'); return; }
      const label = (x) => x.name + (x.genericName ? ' | ' + x.genericName : '') + ' [#' + x.id + ']';
      const byLabel = new Map(meds.map((x) => [label(x), x]));
      const row = (name = '', qty = '', cost = '') =>
        '<div class="po-row"><input name="medicine" list="po-meds" placeholder="Medicine" value="' + esc(name) + '" required>' +
        '<input name="qty" type="number" min="1" placeholder="Qty" value="' + esc(qty) + '" required>' +
        '<input name="cost" type="number" min="0" step="0.01" placeholder="Unit cost" value="' + esc(cost) + '" required>' +
        '<button type="button" class="icon-btn danger" data-rm>&times;</button></div>';
      const m = modal({
        title: 'New purchase order', wide: true, submitText: 'Create order',
        body: '<div class="grid-3"><label>Supplier<select name="supplierId">' + sups.map((s) => '<option value="' + s.id + '">' + esc(s.name) + '</option>').join('') + '</select></label>' +
          '<label>Expected date<input name="expected" type="date"></label><label>Notes<input name="notes" maxlength="300"></label></div>' +
          '<datalist id="po-meds">' + meds.map((x) => '<option value="' + esc(label(x)) + '">').join('') + '</datalist>' +
          '<div id="po-rows">' + row() + '</div>' +
          '<div class="toolbar" style="margin:8px 0 0"><button type="button" class="btn ghost small" id="po-add">+ Add medicine</button>' +
          '<button type="button" class="btn ghost small" id="po-low">Add low-stock medicines (' + low.length + ')</button></div>',
        onSubmit: async (f) => {
          const items = $$('.po-row', f).map((r) => {
            const picked = byLabel.get(r.querySelector('[name=medicine]').value.trim());
            if (!picked) throw new Error('Choose each medicine from the list.');
            return { medicineId: picked.id, quantity: Number(r.querySelector('[name=qty]').value), unitCost: Number(r.querySelector('[name=cost]').value) };
          });
          const r = await api('/PurchaseOrders', { method: 'POST', body: { supplierId: Number(f.supplierId.value), expectedDate: f.expected.value || null, notes: f.notes.value.trim() || null, items } });
          toast('Purchase order ' + r.poNo + ' created.', 'ok');
          list = await apiList('/PurchaseOrders');
          draw();
        },
      });
      const rows = $('#po-rows', m.wrap);
      $('#po-add', m.wrap).onclick = () => rows.insertAdjacentHTML('beforeend', row());
      $('#po-low', m.wrap).onclick = () => {
        low.forEach((s) => {
          const med = meds.find((x) => x.id === s.medicineId);
          if (med) rows.insertAdjacentHTML('beforeend', row(label(med), Math.max(20 - s.availableQuantity, 10), ''));
        });
      };
      rows.addEventListener('click', (e) => {
        const rm = e.target.closest('[data-rm]');
        if (rm && $$('.po-row', rows).length > 1) rm.closest('.po-row').remove();
      });
    }

    view().innerHTML = pageHead('Purchase orders', '<button class="btn primary" data-act="new">+ New purchase order</button>') +
      '<div class="card"><div class="muted">Order from a supplier here. When the goods arrive, choose the purchase order in <strong>Goods Receipts</strong> so received quantities are tracked.</div></div>' +
      '<div class="card flush" id="po-body"></div>';
    draw();
    view().onclick = async (e) => {
      const b = e.target.closest('[data-act]');
      if (!b) return;
      if (b.dataset.act === 'new') { await openNew(); return; }
      const p = list.find((x) => String(x.id) === b.dataset.id);
      if (!p) return;
      if (b.dataset.act === 'view') {
        modal({
          title: p.poNo + ' - ' + p.supplierName, wide: true, hideFooter: true,
          body: '<p class="muted">' + stBadge(p.status) + ' ' + esc(p.notes || '') + '</p>' + table([
            { h: 'Medicine', cell: (i) => esc(i.medicineName) },
            { h: 'Ordered', cls: 'num', cell: (i) => i.quantityOrdered },
            { h: 'Received', cls: 'num', cell: (i) => i.quantityReceived },
            { h: 'Unit cost', cls: 'num', cell: (i) => money(i.unitCost) },
            { h: 'Line total', cls: 'num', cell: (i) => money(i.unitCost * i.quantityOrdered) },
          ], p.items),
        });
      } else if (b.dataset.act === 'cancel' && await confirmBox('Cancel ' + p.poNo + '?', 'Cancel order')) {
        const ok = await attempt(async () => { await api('/PurchaseOrders/' + p.id + '/cancel', { method: 'POST' }); return true; });
        if (ok) { list = await apiList('/PurchaseOrders'); draw(); }
      }
    };
  }

  // ------------------------------------------------------------------ supplier accounts
  async function viewSupAcc(live) {
    paintLoading();
    const canPay = hasAny(FINANCE);
    let list = await apiList('/SupplierAccounts');
    if (!live()) return;

    function draw() {
      const owe = list.reduce((s, x) => s + Math.max(0, x.balance), 0);
      $('#sa-body').innerHTML = '<div class="muted" style="padding:12px 18px">Total payable to suppliers: <strong>' + money(owe) + '</strong></div>' + table([
        { h: 'Supplier', cell: (s) => '<strong>' + esc(s.name) + '</strong>' },
        { h: 'Purchased', cls: 'num', cell: (s) => money(s.purchased) },
        { h: 'Paid', cls: 'num', cell: (s) => money(s.paid) },
        { h: 'Returned', cls: 'num', cell: (s) => money(s.returned) },
        { h: 'We owe', cls: 'num', cell: (s) => (s.balance > 0 ? badge(money(s.balance), 'warn') : money(s.balance)) },
        { h: '', cls: 'actions', cell: (s) => '<button class="btn ghost small" data-act="ledger" data-id="' + s.supplierId + '">Ledger</button>' +
          (canPay ? '<button class="btn primary small" data-act="pay" data-id="' + s.supplierId + '" data-name="' + esc(s.name) + '">Pay</button>' : '') },
      ], list, 'No suppliers yet.');
    }
    view().innerHTML = pageHead('Supplier accounts') + '<div class="card flush" id="sa-body"></div>';
    draw();
    view().onclick = async (e) => {
      const b = e.target.closest('[data-act]');
      if (!b) return;
      if (b.dataset.act === 'ledger') {
        const d = await attempt(() => api('/SupplierAccounts/' + b.dataset.id + '/ledger'));
        if (!d) return;
        modal({
          title: d.name + ' - balance ' + money(d.balance), wide: true, hideFooter: true,
          body: table([
            { h: 'Date', cell: (r) => fmtDateTime(r.at) },
            { h: 'Type', cell: (r) => badge(r.type, r.type === 'Purchase' ? 'warn' : 'ok') },
            { h: 'Reference', cell: (r) => esc(r.reference) },
            { h: 'Amount', cls: 'num', cell: (r) => (r.amount > 0 ? '+' : '') + money(r.amount) },
            { h: 'Balance', cls: 'num', cell: (r) => money(r.balance) },
          ], d.ledger, 'No entries yet.'),
        });
      } else if (b.dataset.act === 'pay') {
        modal({
          title: 'Pay ' + b.dataset.name, submitText: 'Save payment',
          body: '<div class="grid-2"><label>Amount<input name="amount" type="number" min="0.01" step="0.01" required></label>' +
            '<label>Method<select name="method">' + payOptions('Cash') + '</select></label></div><label>Note<input name="note" maxlength="300"></label>',
          onSubmit: async (f) => {
            await api('/SupplierAccounts/' + b.dataset.id + '/payments', { method: 'POST', body: { amount: Number(f.amount.value), method: f.method.value, note: f.note.value.trim() || null } });
            toast('Payment saved.', 'ok');
            list = await apiList('/SupplierAccounts');
            draw();
          },
        });
      }
    };
  }

  // ------------------------------------------------------------------ expenses
  async function viewExpenses(live) {
    let from = monthStart();
    let to = localDate();
    view().innerHTML =
      pageHead('Expenses', '<button class="btn primary" data-act="new">+ Add expense</button>') +
      '<div class="toolbar"><label>From<input type="date" id="ex-from" value="' + from + '"></label>' +
      '<label>To<input type="date" id="ex-to" value="' + to + '"></label></div>' +
      '<div class="card flush" id="ex-body"></div>';
    let rows = [];

    function draw() {
      const total = rows.reduce((s, r) => s + r.amount, 0);
      $('#ex-body').innerHTML = '<div class="muted" style="padding:12px 18px">Total in this period: <strong>' + money(total) + '</strong></div>' + table([
        { h: 'Date', cell: (r) => fmtDateTime(r.at) },
        { h: 'Category', cell: (r) => '<strong>' + esc(r.category) + '</strong>' },
        { h: 'Method', cell: (r) => esc(payLabel(r.paymentMethod)) },
        { h: 'Note', cell: (r) => esc(r.note || '') },
        { h: 'By', cell: (r) => esc(r.createdBy) },
        { h: 'Amount', cls: 'num', cell: (r) => money(r.amount) },
        { h: '', cls: 'actions', cell: (r) => (isAdmin() ? '<button class="btn danger small" data-del="' + r.id + '">Delete</button>' : '') },
      ], rows, 'No expenses in this period.');
    }
    async function load() {
      rows = await apiList('/Expenses?from=' + from + '&to=' + to);
      if (live() && $('#ex-body')) draw();
    }
    view().onchange = async (e) => {
      if (e.target.id === 'ex-from') { from = e.target.value; await load(); }
      if (e.target.id === 'ex-to') { to = e.target.value; await load(); }
    };
    view().onclick = async (e) => {
      if (e.target.closest('[data-act="new"]')) {
        modal({
          title: 'Add expense', submitText: 'Save expense',
          body: '<div class="grid-2"><label>Category<input name="category" list="ex-cats" maxlength="100" required placeholder="Rent, salary, electricity...">' +
            '<datalist id="ex-cats"><option value="Rent"><option value="Salary"><option value="Electricity"><option value="Transport"><option value="Maintenance"><option value="Other"></datalist></label>' +
            '<label>Amount<input name="amount" type="number" min="0.01" step="0.01" required></label></div>' +
            '<div class="grid-2"><label>Paid by<select name="method">' + payOptions('Cash') + '</select></label>' +
            '<label>Date<input name="at" type="date" value="' + localDate() + '"></label></div><label>Note<input name="note" maxlength="300"></label>',
          onSubmit: async (f) => {
            await api('/Expenses', { method: 'POST', body: { category: f.category.value.trim(), amount: Number(f.amount.value), paymentMethod: f.method.value, note: f.note.value.trim() || null, at: f.at.value || null } });
            toast('Expense saved.', 'ok');
            await load();
          },
        });
        return;
      }
      const d = e.target.closest('[data-del]');
      if (d && await confirmBox('Delete this expense?', 'Delete')) {
        const ok = await attempt(async () => { await api('/Expenses/' + d.dataset.del, { method: 'DELETE' }); return true; });
        if (ok) await load();
      }
    };
    await load();
  }

  // ------------------------------------------------------------------ reports
  async function viewReports(live) {
    let tab = 'sales';
    let from = localDate(new Date(Date.now() - 29 * 86400000));
    let to = localDate();
    let groupBy = 'day';
    let slowDays = 60;
    let exporter = null;
    const tabs = [['sales', 'Sales'], ['profit', 'Profit & loss'], ['top', 'Top medicines'], ['pmed', 'Profit by medicine'], ['pcomp', 'Profit by company'], ['stock', 'Stock value'], ['slow', 'Slow / dead stock'], ['low', 'Low stock'], ['expiry', 'Expiry'], ['rx', 'Prescription register']];

    function shell() {
      const ranged = ['sales', 'profit', 'top', 'rx', 'pmed', 'pcomp'].includes(tab);
      view().innerHTML =
        pageHead('Reports', '<button class="btn ghost" id="rp-csv">Export CSV</button><button class="btn ghost" id="rp-print">Print</button>') +
        '<div class="tabs">' + tabs.map(([k, l]) => '<button class="tab ' + (k === tab ? 'active' : '') + '" data-tab="' + k + '">' + l + '</button>').join('') + '</div>' +
        (ranged ? '<div class="toolbar"><label>From<input type="date" id="rp-from" value="' + from + '"></label>' +
          '<label>To<input type="date" id="rp-to" value="' + to + '"></label>' +
          (tab === 'sales' ? '<label>Group by<select id="rp-group"><option value="day"' + (groupBy === 'day' ? ' selected' : '') + '>Day (daily sales)</option>' +
            '<option value="month"' + (groupBy === 'month' ? ' selected' : '') + '>Month (monthly sales)</option></select></label>' : '') + '</div>' : '') +
        (tab === 'slow' ? '<div class="toolbar"><label>Not sold for (days)<select id="rp-days">' + [30, 60, 90, 180, 365].map((n) => '<option value="' + n + '"' + (n === slowDays ? ' selected' : '') + '>' + n + ' days</option>').join('') + '</select></label></div>' : '') +
        '<div class="card flush" id="rp-body"><div class="loading">Loading...</div></div>';
    }

    async function load() {
      const body = $('#rp-body');
      exporter = null;
      try {
        const qs = '?from=' + from + '&to=' + to;
        if (tab === 'sales') {
          const d = await api('/Reports/sales' + qs + '&groupBy=' + groupBy);
          const cols = [
            { h: groupBy === 'month' ? 'Month' : 'Date', cell: (r) => '<strong>' + esc(r.period) + '</strong>' },
            { h: 'Bills', cls: 'num', cell: (r) => r.bills },
            { h: 'Subtotal', cls: 'num', cell: (r) => money(r.subtotal) },
            { h: 'Discount', cls: 'num', cell: (r) => money(r.discount) },
            { h: 'Tax', cls: 'num', cell: (r) => money(r.tax) },
            { h: 'Total', cls: 'num', cell: (r) => money(r.total) },
            { h: 'Returns', cls: 'num', cell: (r) => money(r.returns) },
            { h: 'Net', cls: 'num', cell: (r) => '<strong>' + money(r.net) + '</strong>' },
          ];
          const t = d.totals;
          body.innerHTML = table(cols, d.rows, 'No sales in this period.') +
            (d.rows.length ? '<div class="bill-total" style="padding:12px 18px">Total ' + money(t.total) + ' &middot; Returns ' + money(t.returns) + ' &middot; Net <strong>' + money(t.net) + '</strong> (' + t.bills + ' bills)</div>' : '');
          exporter = ['sales-' + groupBy + '.csv', ['Period', 'Bills', 'Subtotal', 'Discount', 'Tax', 'Total', 'Returns', 'Net'], d.rows.map((r) => [r.period, r.bills, r.subtotal, r.discount, r.tax, r.total, r.returns, r.net])];
        } else if (tab === 'profit') {
          const d = await api('/Reports/profit' + qs);
          const line = (l, v, strong) => '<tr><td>' + (strong ? '<strong>' + l + '</strong>' : l) + '</td><td class="num">' + (strong ? '<strong>' + money(v) + '</strong>' : money(v)) + '</td></tr>';
          body.innerHTML = '<div class="table-wrap"><table><tbody>' +
            line('Sales (bill totals)', d.sales) + line('Tax collected', -d.tax) + line('Refunds (returns)', -d.refunds) +
            line('Net sales', d.netSales, true) + line('Cost of medicines sold', -d.costOfGoods) +
            line('Gross profit', d.grossProfit, true) + line('Expenses', -d.expenses) + line('Net profit', d.netProfit, true) +
            '</tbody></table></div>';
          exporter = ['profit-loss.csv', ['Item', 'Amount'], [['Sales', d.sales], ['Tax', d.tax], ['Refunds', d.refunds], ['Net sales', d.netSales], ['Cost of goods', d.costOfGoods], ['Gross profit', d.grossProfit], ['Expenses', d.expenses], ['Net profit', d.netProfit]]];
        } else if (tab === 'top') {
          const d = await apiList('/Reports/top-medicines' + qs);
          body.innerHTML = table([
            { h: '#', cell: (r) => d.indexOf(r) + 1 },
            { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicine) + '</strong>' },
            { h: 'Units sold', cls: 'num', cell: (r) => r.quantity },
            { h: 'Revenue', cls: 'num', cell: (r) => money(r.revenue) },
          ], d, 'No sales in this period.');
          exporter = ['top-medicines.csv', ['Medicine', 'Units', 'Revenue'], d.map((r) => [r.medicine, r.quantity, r.revenue])];
        } else if (tab === 'stock') {
          const d = await api('/Reports/stock-value');
          body.innerHTML = '<div class="muted" style="padding:12px 18px">Stock at cost: <strong>' + money(d.totalCost) + '</strong> &middot; at sale price: <strong>' + money(d.totalRetail) + '</strong> &middot; expired stock (cost): <strong>' + money(d.expiredCost) + '</strong></div>' + table([
            { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicine) + '</strong>' },
            { h: 'Quantity', cls: 'num', cell: (r) => r.quantity },
            { h: 'Expired qty', cls: 'num', cell: (r) => (r.expiredQuantity ? badge(r.expiredQuantity, 'danger') : '0') },
            { h: 'Cost value', cls: 'num', cell: (r) => money(r.costValue) },
            { h: 'Sale value', cls: 'num', cell: (r) => money(r.retailValue) },
          ], d.rows, 'No stock.');
          exporter = ['stock-value.csv', ['Medicine', 'Quantity', 'Expired qty', 'Cost value', 'Sale value'], d.rows.map((r) => [r.medicine, r.quantity, r.expiredQuantity, r.costValue, r.retailValue])];
        } else if (tab === 'low') {
          const d = await apiList('/Reports/low-stock');
          body.innerHTML = table([
            { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicineName) + '</strong>' },
            { h: 'Available', cls: 'num', cell: (r) => (r.availableQuantity === 0 ? badge('0', 'danger') : badge(r.availableQuantity, 'warn')) },
            { h: 'Nearest expiry', cell: (r) => fmtDate(r.nearestExpiry) },
          ], d, 'Nothing is low on stock.');
          exporter = ['low-stock.csv', ['Medicine', 'Available'], d.map((r) => [r.medicineName, r.availableQuantity])];
        } else if (tab === 'pmed' || tab === 'pcomp') {
          const byCompany = tab === 'pcomp';
          const d = await apiList('/Reports/profit-by-medicine' + qs + '&by=' + (byCompany ? 'company' : 'medicine'));
          const totalProfit = d.reduce((n, r) => n + r.profit, 0);
          body.innerHTML = (d.length ? '<div class="muted" style="padding:12px 18px">Total profit from these ' + (byCompany ? 'companies' : 'medicines') + ': <strong>' + money(totalProfit) + '</strong> (before expenses)</div>' : '') + table([
            { h: byCompany ? 'Company' : 'Medicine', cell: (r) => '<strong>' + esc(r.name) + '</strong>' },
            { h: 'Units sold', cls: 'num', cell: (r) => r.quantity },
            { h: 'Sales', cls: 'num', cell: (r) => money(r.revenue) },
            { h: 'Cost', cls: 'num', cell: (r) => money(r.cost) },
            { h: 'Profit', cls: 'num', cell: (r) => '<strong>' + money(r.profit) + '</strong>' },
            { h: 'Margin', cls: 'num', cell: (r) => (r.marginPercent < 0 ? badge(r.marginPercent + '%', 'danger') : r.marginPercent + '%') },
          ], d, 'No sales in this period.');
          exporter = [(byCompany ? 'profit-by-company' : 'profit-by-medicine') + '.csv', [byCompany ? 'Company' : 'Medicine', 'Units', 'Sales', 'Cost', 'Profit', 'Margin %'],
            d.map((r) => [r.name, r.quantity, r.revenue, r.cost, r.profit, r.marginPercent])];
        } else if (tab === 'slow') {
          const d = await api('/Reports/slow-stock?days=' + slowDays);
          body.innerHTML = '<div class="muted" style="padding:12px 18px">' + d.rows.length + ' medicines have not sold for ' + d.days + ' days. Money lying idle (at cost): <strong>' + money(d.totalCost) + '</strong>. ' +
            'Consider a discount, a return to the supplier, or ordering less next time.</div>' + table([
            { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicine) + '</strong>' },
            { h: 'In stock', cls: 'num', cell: (r) => r.quantity },
            { h: 'Cost value', cls: 'num', cell: (r) => money(r.costValue) },
            { h: 'Last sold', cell: (r) => (r.lastSold ? fmtDate(r.lastSold) : '<span class="muted">never</span>') },
            { h: 'Nearest expiry', cell: (r) => fmtDate(r.nearestExpiry) },
          ], d.rows, 'Everything on the shelf has sold recently.');
          exporter = ['slow-stock.csv', ['Medicine', 'In stock', 'Cost value', 'Last sold', 'Nearest expiry'],
            d.rows.map((r) => [r.medicine, r.quantity, r.costValue, r.lastSold ? fmtDate(r.lastSold) : 'never', fmtDate(r.nearestExpiry)])];
        } else if (tab === 'rx') {
          const d = await apiList('/Reports/rx-register' + qs);
          body.innerHTML = table([
            { h: 'Date', cell: (r) => fmtDateTime(r.at) },
            { h: 'Bill', cell: (r) => esc(r.billNo) },
            { h: 'Customer', cell: (r) => esc(r.customer || '-') + (r.phone ? '<div class="muted">' + esc(r.phone) + '</div>' : '') },
            { h: 'Medicine', cell: (r) => '<strong>' + esc(r.medicine) + '</strong>' },
            { h: 'Qty', cls: 'num', cell: (r) => r.quantity },
            { h: 'Doctor / note', cell: (r) => '<span class="muted">' + esc(r.note || '-') + '</span>' },
            { h: 'Sold by', cell: (r) => esc(r.staff || '-') },
          ], d, 'No prescription medicines sold in this period.');
          exporter = ['prescription-register.csv', ['Date', 'Bill', 'Customer', 'Phone', 'Medicine', 'Qty', 'Doctor/note', 'Sold by'],
            d.map((r) => [fmtDateTime(r.at), r.billNo, r.customer, r.phone || '', r.medicine, r.quantity, r.note || '', r.staff || ''])];
        } else {
          const d = await apiList('/Reports/expiry');
          body.innerHTML = table([
            { h: 'Medicine', cell: (b) => '<strong>' + esc(b.medicineName) + '</strong>' },
            { h: 'Batch', cell: (b) => esc(b.batchNo) },
            { h: 'Expiry', cell: (b) => fmtDate(b.expiryDate) },
            { h: 'Left', cell: (b) => expiryBadge(b.daysToExpiry) },
            { h: 'Qty', cls: 'num', cell: (b) => b.quantityRemaining },
            { h: 'Cost value', cls: 'num', cell: (b) => money(b.quantityRemaining * b.costPrice) },
          ], d, 'No expired or expiring batches.');
          exporter = ['expiry.csv', ['Medicine', 'Batch', 'Expiry', 'Days left', 'Qty'], d.map((b) => [b.medicineName, b.batchNo, fmtDate(b.expiryDate), b.daysToExpiry, b.quantityRemaining])];
        }
      } catch (e) {
        if (live() && $('#rp-body')) $('#rp-body').innerHTML = '<div class="empty">' + esc(e.message) + '</div>';
      }
    }

    view().onclick = async (e) => {
      const t = e.target.closest('[data-tab]');
      if (t) { tab = t.dataset.tab; shell(); await load(); return; }
      if (e.target.id === 'rp-csv') { if (exporter) downloadCsv(exporter[0], exporter[1], exporter[2]); else toast('Nothing to export.', 'error'); }
      if (e.target.id === 'rp-print') {
        const root = $('#print-root');
        root.innerHTML = '<div class="bill"><h2>' + esc(settings.shopName) + ' - ' + esc(tabs.find((x) => x[0] === tab)[1]) + '</h2>' + $('#rp-body').innerHTML + '</div>';
        document.body.classList.add('printing');
        window.print();
        document.body.classList.remove('printing');
        root.innerHTML = '';
      }
    };
    view().onchange = async (e) => {
      if (e.target.id === 'rp-from') from = e.target.value;
      else if (e.target.id === 'rp-to') to = e.target.value;
      else if (e.target.id === 'rp-group') groupBy = e.target.value;
      else if (e.target.id === 'rp-days') slowDays = parseInt(e.target.value, 10) || 60;
      else return;
      await load();
    };
    shell();
    await load();
  }

  // ------------------------------------------------------------------ daily closing
  async function viewClosing(live) {
    let date = localDate();

    async function load() {
      const d = await api('/Closing/summary?date=' + date);
      const hist = await safeList('/Closing');
      if (!live()) return;
      const c = d.closed || d.calculated;
      const row = (l, v, cls) => '<tr><td>' + l + '</td><td class="num ' + (cls || '') + '">' + money(v) + '</td></tr>';
      view().innerHTML =
        pageHead('Daily closing') +
        '<div class="toolbar"><label>Date<input type="date" id="cl-date" value="' + date + '" max="' + localDate() + '"></label></div>' +
        '<div class="card"><h3>' + (d.closed ? 'Closed on ' + fmtDateTime(d.closed.closedAt) + ' by ' + esc(d.closed.closedBy) : 'Not closed yet') + ' &middot; ' + c.bills + ' bills</h3>' +
        '<div class="table-wrap"><table><tbody>' +
          row('Total sales', c.totalSales) + row('&nbsp;&nbsp;Cash received', c.cashSales) + row('&nbsp;&nbsp;Card received', c.cardSales) +
          row('&nbsp;&nbsp;Bank transfer received', c.bankSales) + row('&nbsp;&nbsp;Given on credit (udhaar)', c.creditSales) +
          row('+ Cash received from customers (udhaar paid)', c.customerPaymentsCash) + row('- Cash refunds to customers', c.cashRefunds) +
          row('- Cash paid to suppliers', c.supplierPaymentsCash) + row('- Cash expenses', c.expensesCash) +
          '<tr><td><strong>Cash that should be in the drawer</strong></td><td class="num"><strong>' + money(c.expectedCash) + '</strong></td></tr>' +
          (d.closed ? row('Cash counted', c.countedCash) + '<tr><td><strong>Difference</strong></td><td class="num"><strong>' + (c.difference === 0 ? badge('Matches', 'ok') : badge(money(c.difference), c.difference < 0 ? 'danger' : 'warn')) + '</strong></td></tr>' : '') +
        '</tbody></table></div>' +
        (d.closed ? (c.note ? '<p class="muted">Note: ' + esc(c.note) + '</p>' : '')
          : '<div class="toolbar" style="margin-top:12px"><label>Cash counted in drawer<input type="number" id="cl-counted" min="0" step="0.01" value="' + c.expectedCash + '"></label>' +
            '<label style="min-width:260px">Note<input id="cl-note" maxlength="300"></label><button class="btn primary" id="cl-close">Close the day</button></div>') +
        '</div>' +
        ((d.byCashier && d.byCashier.length) ? '<div class="card flush"><div style="padding:16px 18px 0"><h3>Sales by staff member</h3></div>' + table([
          { h: 'Staff', cell: (r) => '<strong>' + esc(r.cashier) + '</strong>' },
          { h: 'Bills', cls: 'num', cell: (r) => r.bills },
          { h: 'Total', cls: 'num', cell: (r) => money(r.totalSales) },
          { h: 'Cash', cls: 'num', cell: (r) => money(r.cash) },
          { h: 'Card', cls: 'num', cell: (r) => money(r.card) },
          { h: 'Bank transfer', cls: 'num', cell: (r) => money(r.bank) },
          { h: 'Credit', cls: 'num', cell: (r) => money(r.credit) },
        ], d.byCashier) + '</div>' : '') +
        '<div class="card flush"><div style="padding:16px 18px 0"><h3>Previous closings</h3></div>' + table([
          { h: 'Date', cell: (r) => fmtDate(r.date) },
          { h: 'Bills', cls: 'num', cell: (r) => r.bills },
          { h: 'Sales', cls: 'num', cell: (r) => money(r.totalSales) },
          { h: 'Expected cash', cls: 'num', cell: (r) => money(r.expectedCash) },
          { h: 'Counted', cls: 'num', cell: (r) => money(r.countedCash) },
          { h: 'Difference', cls: 'num', cell: (r) => (r.difference === 0 ? badge('OK', 'ok') : badge(money(r.difference), r.difference < 0 ? 'danger' : 'warn')) },
          { h: 'Closed by', cell: (r) => esc(r.closedBy) },
        ], hist, 'No closings yet.') + '</div>';
    }

    view().onchange = async (e) => { if (e.target.id === 'cl-date' && e.target.value) { date = e.target.value; await load(); } };
    view().onclick = async (e) => {
      if (e.target.id !== 'cl-close') return;
      const counted = Number($('#cl-counted').value);
      if (!(counted >= 0)) { toast('Enter the counted cash.', 'error'); return; }
      if (!(await confirmBox('Close ' + date + '? This cannot be changed later.', 'Close the day'))) return;
      const ok = await attempt(async () => { await api('/Closing', { method: 'POST', body: { date, countedCash: counted, note: $('#cl-note').value.trim() || null } }); return true; });
      if (ok) { toast('Day closed.', 'ok'); await load(); }
    };
    await load();
  }

  // ------------------------------------------------------------------ settings (admin)
  async function viewSettings(live) {
    paintLoading();
    const s = await api('/Settings');
    if (!live()) return;
    view().innerHTML =
      pageHead('Pharmacy settings') +
      '<form class="card" id="set-form">' +
        '<div class="grid-2"><label>Pharmacy name (shown on bills and login)<input name="shopName" maxlength="200" required value="' + esc(s.shopName) + '"></label>' +
        '<label>Phone<input name="phone" maxlength="50" value="' + esc(s.phone || '') + '"></label></div>' +
        '<label>Address<input name="address" maxlength="300" value="' + esc(s.address || '') + '"></label>' +
        '<div class="grid-3"><label>Default tax % on bills<input name="tax" type="number" min="0" max="100" step="0.01" value="' + s.taxPercent + '"></label>' +
        '<label>Low stock limit (units)<input name="low" type="number" min="0" step="1" value="' + s.lowStockThreshold + '"></label>' +
        '<label>Expiry alert (days)<input name="days" type="number" min="1" step="1" value="' + s.expiryAlertDays + '"></label></div>' +
        '<label>Text at the bottom of the bill<input name="footer" maxlength="300" value="' + esc(s.receiptFooter || '') + '" placeholder="Thank you! Get well soon."></label>' +
        '<label>How customers can pay you from home (added to payment reminders)<textarea name="payinfo" maxlength="500" rows="3" placeholder="JazzCash / Easypaisa: 0300-1234567 (Ali Pharmacy)&#10;Bank: HBL, Account 1234-5678, Title: Ali Pharmacy">' + esc(s.paymentInfo || '') + '</textarea></label>' +
        '<div class="form-error" id="set-err" hidden></div>' +
        '<div style="margin-top:12px"><button class="btn primary" type="submit">Save settings</button></div>' +
      '</form>' +
      '<div class="card" id="bk-card"><h3>Database backup</h3><div id="bk-body" class="muted">Loading...</div></div>';
    async function loadBackups() {
      const box = $('#bk-body');
      if (!box) return;
      try {
        const b = await api('/Backup');
        box.className = '';
        box.innerHTML =
          '<p class="muted" style="margin-top:0">Your whole data (medicines, stock, bills, udhaar) is saved in one backup file on the computer where SQL Server runs' +
          (b.folder ? ': <strong>' + esc(b.folder) + '</strong>' : '') + '. ' +
          (b.daily ? 'A backup is also taken automatically every day at <strong>' + esc(b.dailyAt) + '</strong> while the application is running.' : 'Automatic daily backup is off.') +
          ' Copy the backup files to a USB drive or Google Drive now and then.</p>' +
          '<button class="btn primary" id="bk-now">Backup now</button>' +
          '<div style="margin-top:14px">' + table([
            { h: 'Date', cell: (r) => fmtDateTime(r.finished) },
            { h: 'File', cell: (r) => esc(r.path) },
            { h: 'Size', cls: 'num', cell: (r) => r.sizeMb + ' MB' },
          ], b.items, 'No backup found yet. Press Backup now.') + '</div>';
        $('#bk-now').onclick = async (ev) => {
          ev.target.disabled = true;
          const r = await attempt(() => api('/Backup', { method: 'POST' }));
          if (r) toast('Backup saved: ' + r.path, 'ok');
          await loadBackups();
        };
      } catch (ex) {
        box.textContent = ex.message;
      }
    }
    loadBackups();
    $('#set-form').onsubmit = async (e) => {
      e.preventDefault();
      const f = e.target;
      const err = $('#set-err');
      err.hidden = true;
      try {
        const res = await api('/Settings', { method: 'PUT', body: {
          shopName: f.shopName.value.trim(), phone: f.phone.value.trim() || null, address: f.address.value.trim() || null,
          taxPercent: Number(f.tax.value), lowStockThreshold: parseInt(f.low.value, 10), expiryAlertDays: parseInt(f.days.value, 10),
          receiptFooter: f.footer.value.trim() || null, paymentInfo: f.payinfo.value.trim() || null,
        } });
        applySettings(res);
        toast('Settings saved.', 'ok');
      } catch (ex) { err.textContent = ex.message; err.hidden = false; }
    };
  }

  // ------------------------------------------------------------------ roles & permissions (information)
  async function viewRoles() {
    const roles = ['ADMIN', 'PHARMACIST', 'CASHIER', 'INVENTORY', 'ACCOUNTANT'];
    const yes = '<span class="badge ok">Yes</span>';
    const no = '<span class="muted">-</span>';
    const matrix = [
      ['Dashboard', 1, 1, 1, 1, 1],
      ['Counter POS (make bills)', 1, 1, 1, 0, 0],
      ['Sales history / view bills', 1, 1, 1, 1, 1],
      ['Void sale, approve prescriptions', 1, 1, 0, 0, 0],
      ['Sales returns', 1, 1, 0, 0, 0],
      ['Customers and udhaar ledger', 1, 1, 1, 0, 1],
      ['Medicine catalog, categories, companies', 1, 1, 0, 1, 0],
      ['Suppliers, purchase orders, goods receipt', 1, 1, 0, 1, 0],
      ['Stock, adjustment, damaged / expired, movements', 1, 1, 0, 1, 0],
      ['Supplier returns', 1, 1, 0, 1, 0],
      ['Supplier accounts (view)', 1, 1, 0, 1, 1],
      ['Pay suppliers, expenses, reports', 1, 1, 0, 0, 1],
      ['Daily closing', 1, 1, 1, 0, 1],
      ['Staff accounts, settings, audit log', 1, 0, 0, 0, 0],
    ];
    view().innerHTML =
      pageHead('Roles & permissions') +
      '<div class="card"><div class="muted">Create staff accounts in <strong>Staff</strong> and choose one of these roles. Every action is saved in the Audit Log.</div></div>' +
      '<div class="card flush">' + table(
        [{ h: 'What the user can do', cell: (r) => esc(r[0]) }].concat(roles.map((role, i) => ({ h: roleLabel(role), cls: 'num', cell: (r) => (r[i + 1] ? yes : no) }))),
        matrix) + '</div>';
  }

  // ------------------------------------------------------------------ router
  const MANAGERS = ['ADMIN', 'PHARMACIST'];
  const routes = {
    dashboard:  { title: 'Dashboard',          roles: STAFF_ALL,  render: viewDashboard },
    counter:    { title: 'Counter POS',        roles: SELLERS,    render: viewCounter },
    orders:     { title: 'Sales History',      roles: STAFF_ALL,  render: (live) => viewOrders(live, false) },
    onlineorders: { title: 'Online Orders',    roles: STAFF_ALL,  render: (live) => viewOrders(live, true) },
    returns:    { title: 'Sales Returns',      roles: STAFF_ALL,  render: viewReturns },
    ledger:     { title: 'Customer Udhaar',    roles: MONEY,      render: viewLedger },
    medicines:  { title: 'Medicine Catalog',   roles: INV,        render: viewMedicines },
    categories: { title: 'Categories',         roles: INV,        render: viewCategories },
    makers:     { title: 'Companies',          roles: INV,        render: viewManufacturers },
    suppliers:  { title: 'Suppliers',          roles: INV,        render: viewSuppliers },
    po:         { title: 'Purchase Orders',    roles: INV,        render: viewPO },
    receipts:   { title: 'Goods Receipts',     roles: INV,        render: viewReceipts },
    stock:      { title: 'Stock',              roles: INV,        render: viewStock },
    reorder:    { title: 'Reorder List',       roles: INV,        render: viewReorder },
    adjust:     { title: 'Stock Adjustment',   roles: INV,        render: viewAdjust },
    movements:  { title: 'Stock Movements',    roles: INV,        render: viewMovements },
    supret:     { title: 'Supplier Returns',   roles: INV,        render: viewSupReturns },
    supacc:     { title: 'Supplier Accounts',  roles: SUPP_VIEW,  render: viewSupAcc },
    expenses:   { title: 'Expenses',           roles: FINANCE,    render: viewExpenses },
    closing:    { title: 'Daily Closing',      roles: MONEY,      render: viewClosing },
    reports:    { title: 'Reports',            roles: FINANCE,    render: viewReports },
    patients:   { title: 'Online Customers',   roles: ['ADMIN'],  render: viewPatients },
    staff:      { title: 'Staff',              roles: ['ADMIN'],  render: viewStaff },
    roles:      { title: 'Roles & Permissions', roles: ['ADMIN'], render: viewRoles },
    settings:   { title: 'Settings',           roles: ['ADMIN'],  render: viewSettings },
    audit:      { title: 'Audit Log',          roles: ['ADMIN'],  render: viewAudit },
    shop:       { title: 'Shop',               roles: ['PATIENT'], render: viewShop },
    myorders:   { title: 'My Orders',          roles: ['PATIENT'], render: viewMyOrders },
  };

  const allowed = (key) => !!routes[key] && routes[key].roles.some((r) => state.roles.includes(r));
  const homeRoute = () => (hasAny(['ADMIN', 'PHARMACIST', 'INVENTORY', 'ACCOUNTANT']) ? 'dashboard' : isStaff() ? 'counter' : 'shop');
  let renderSeq = 0;
  const navStack = [];

  // small line icons for the sidebar (24x24, drawn with the text colour)
  const NAV_ICONS = {
    dashboard: '<rect x="3" y="3" width="7" height="9" rx="1"/><rect x="14" y="3" width="7" height="5" rx="1"/><rect x="14" y="12" width="7" height="9" rx="1"/><rect x="3" y="16" width="7" height="5" rx="1"/>',
    counter: '<rect x="3" y="4" width="18" height="12" rx="2"/><path d="M8 20h8M12 16v4"/><path d="M7 9h6M7 12h3"/>',
    orders: '<path d="M6 3h12v18l-3-2-3 2-3-2-3 2z"/><path d="M9 8h6M9 12h6"/>',
    onlineorders: '<path d="M3 4h2l2.4 10.4a2 2 0 0 0 2 1.6h7.7a2 2 0 0 0 2-1.5L21 8H6"/><circle cx="10" cy="20" r="1.3"/><circle cx="17" cy="20" r="1.3"/>',
    returns: '<path d="M9 14L4 9l5-5"/><path d="M4 9h11a5 5 0 0 1 0 10h-3"/>',
    ledger: '<path d="M4 4h12a4 4 0 0 1 4 4v12H8a4 4 0 0 1-4-4z"/><path d="M8 9h8M8 13h5"/>',
    medicines: '<rect x="3" y="9" width="18" height="6" rx="3" transform="rotate(-35 12 12)"/><path d="M9.5 8.8l5 6.4"/>',
    categories: '<path d="M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z"/>',
    makers: '<path d="M3 21V8l6-4v6l6-4v6l6-3v12z"/><path d="M8 21v-4h3v4"/>',
    suppliers: '<path d="M2 7h11v9H2zM13 10h5l4 3v3h-9z"/><circle cx="7" cy="18" r="2"/><circle cx="17" cy="18" r="2"/>',
    po: '<path d="M7 3h10l3 3v15H4V3z"/><path d="M8 11h8M8 15h8M8 7h4"/>',
    receipts: '<path d="M21 8l-9-5-9 5 9 5z"/><path d="M3 8v8l9 5 9-5V8"/><path d="M12 13v8"/>',
    stock: '<path d="M3 21V9l9-6 9 6v12"/><path d="M8 21v-7h8v7"/>',
    reorder: '<path d="M3 12a9 9 0 0 1 15-6.7L21 8"/><path d="M21 3v5h-5"/><path d="M21 12a9 9 0 0 1-15 6.7L3 16"/><path d="M3 21v-5h5"/>',
    adjust: '<path d="M4 6h10M18 6h2M4 12h2M10 12h10M4 18h12M20 18h0"/><circle cx="16" cy="6" r="2"/><circle cx="8" cy="12" r="2"/><circle cx="18" cy="18" r="2"/>',
    movements: '<path d="M7 7h13l-3-3M17 17H4l3 3"/>',
    supret: '<path d="M9 14L4 9l5-5"/><path d="M4 9h10a6 6 0 0 1 6 6v2"/>',
    supacc: '<circle cx="12" cy="12" r="9"/><path d="M12 7v10M9.5 9.5C9.5 8.4 10.6 8 12 8s2.5.6 2.5 1.8c0 2.4-5 1.4-5 4 0 1.2 1.2 1.9 2.5 1.9s2.5-.6 2.5-1.7"/>',
    expenses: '<rect x="3" y="6" width="18" height="13" rx="2"/><path d="M3 10h18M7 15h3"/>',
    closing: '<rect x="4" y="11" width="16" height="10" rx="2"/><path d="M8 11V7a4 4 0 0 1 8 0v4"/>',
    reports: '<path d="M4 20V4M4 20h16"/><path d="M8 16v-5M12 16V8M16 16v-8"/>',
    patients: '<circle cx="9" cy="8" r="3.5"/><path d="M2.5 20c0-3.6 3-6 6.5-6s6.5 2.4 6.5 6"/><path d="M16 5a3.5 3.5 0 0 1 0 7M18 14c2 .6 3.5 2.4 3.5 5"/>',
    staff: '<circle cx="12" cy="8" r="4"/><path d="M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7"/>',
    roles: '<path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"/><path d="M9 12l2 2 4-4"/>',
    settings: '<circle cx="12" cy="12" r="3"/><path d="M19 12a7 7 0 0 0-.1-1.3l2-1.5-2-3.4-2.3 1a7 7 0 0 0-2.3-1.3L14 3h-4l-.3 2.5a7 7 0 0 0-2.3 1.3l-2.3-1-2 3.4 2 1.5A7 7 0 0 0 5 12c0 .4 0 .9.1 1.3l-2 1.5 2 3.4 2.3-1a7 7 0 0 0 2.3 1.3L10 21h4l.3-2.5a7 7 0 0 0 2.3-1.3l2.3 1 2-3.4-2-1.5c.1-.4.1-.9.1-1.3z"/>',
    audit: '<circle cx="11" cy="11" r="7"/><path d="M21 21l-5-5M11 8v3l2 2"/>',
    shop: '<path d="M4 7h16l-1 4a3 3 0 0 1-6 0 3 3 0 0 1-6 0z"/><path d="M5 11v9h14v-9"/>',
    myorders: '<path d="M6 3h12v18l-3-2-3 2-3-2-3 2z"/><path d="M9 8h6M9 12h6"/>',
  };
  const navIcon = (k) => '<svg class="nav-ico" viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' +
    (NAV_ICONS[k] || '<circle cx="12" cy="12" r="4"/>') + '</svg>';

  function buildNav() {
    const groups = isStaff()
      ? [['Overview', ['dashboard']],
         ['Sales', ['counter', 'orders', 'returns', 'ledger']],
         ['Online Shop', COUNTER_ONLY ? [] : ['onlineorders', 'patients']],
         ['Medicine Management', ['medicines', 'categories', 'makers']],
         ['Purchase & Inventory', ['suppliers', 'po', 'receipts', 'stock', 'reorder', 'adjust', 'movements', 'supret', 'supacc']],
         ['Finance', ['expenses', 'closing', 'reports']],
         ['Administration', ['staff', 'roles', 'settings', 'audit']]]
      : [['Menu', ['shop', 'myorders']]];
    $('#nav').innerHTML = groups
      .map(([label, keys]) => [label, keys.filter(allowed)])
      .filter(([, keys]) => keys.length)
      .map(([label, keys]) => '<div class="nav-label">' + label + '</div>' +
        keys.map((k) => '<a href="#/' + k + '" data-route="' + k + '">' + navIcon(k) + '<span>' + esc(routes[k].title) + '</span></a>').join('')).join('');
  }

  async function render() {
    if (!state.token) return;
    let key = location.hash.replace(/^#\/?/, '').split('?')[0];
    if (!allowed(key)) {
      key = homeRoute();
      if (location.hash !== '#/' + key) { location.hash = '#/' + key; return; }
    }
    const route = routes[key];
    const mySeq = ++renderSeq;
    const live = () => mySeq === renderSeq && !!state.token;

    $('#page-title').innerHTML = navIcon(key).replace('nav-ico','title-ico').replace('width="19" height="19"','width="24" height="24"') + '<span>' + esc(route.title) + '</span>';
    if (navStack[navStack.length - 1] !== key) navStack.push(key);
    if (navStack.length > 50) navStack.shift();
    $$('#nav a').forEach((a) => a.classList.toggle('active', a.dataset.route === key));
    document.body.classList.remove('sidebar-open');
    view().onclick = view().oninput = view().onchange = view().onkeydown = null;

    try {
      await route.render(live);
    } catch (e) {
      if (!live() || e.status === 401) return;
      view().innerHTML =
        '<div class="card"><h3>Could not load this page</h3><p class="muted">' + esc(e.message) +
        '</p><button class="btn primary" id="retry-btn">Try again</button></div>';
      $('#retry-btn').onclick = render;
    }
  }

  // ------------------------------------------------------------------ screens
  function showAuth() {
    navStack.length = 0;
    $('#app').classList.add('hidden');
    $('#auth-screen').classList.remove('hidden');
    $('#login-form').reset();
    const first = $('#login-form input');
    if (first) first.focus();
  }

  document.addEventListener('click', (e) => {
    if (!e.target.closest('#back-btn')) return;
    e.preventDefault();
    navStack.pop();
    const prev = navStack[navStack.length - 1] || homeRoute();
    if (location.hash === '#/' + prev) render(); else location.hash = '#/' + prev;
  });

  function showApp() {
    $('#auth-screen').classList.add('hidden');
    $('#app').classList.remove('hidden');
    $('#user-name').textContent = state.fullName || state.userName;
    $('#user-role').textContent = state.roles.map(roleLabel).join(', ') || 'Customer';
    $('#user-avatar').textContent = (state.fullName || state.userName || 'U').charAt(0).toUpperCase();
    buildNav();
    if (isStaff()) api('/Settings').then(applySettings).catch(() => {});
    if (!location.hash || !allowed(location.hash.replace(/^#\/?/, ''))) {
      location.hash = '#/' + homeRoute();
    } else render();
  }

  // ------------------------------------------------------------------ auth forms
  function showFormError(id, message) {
    const box = $(id);
    box.textContent = message;
    box.hidden = !message;
  }

  $$('[data-auth-tab]').forEach((btn) => btn.addEventListener('click', () => {
    const login = btn.dataset.authTab === 'login';
    $$('[data-auth-tab]').forEach((b) => b.classList.toggle('active', b === btn));
    $('#login-form').classList.toggle('hidden', !login);
    $('#register-form').classList.toggle('hidden', login);
    showFormError('#login-error', '');
    showFormError('#register-error', '');
  }));

  $('#login-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    const f = e.target;
    const submit = $('button[type=submit]', f);
    showFormError('#login-error', '');
    submit.disabled = true;
    try {
      const res = await api('/Auth/login', { method: 'POST', body: { userName: f.userName.value.trim(), password: f.password.value } });
      if (!res || !res.token || !setSession(res.token)) throw new Error('Login failed.');
      if (COUNTER_ONLY && !isStaff()) {
        storage.del();
        Object.assign(state, { token: null, roles: [], userName: '', fullName: '', address: '', exp: 0 });
        throw new Error('Online ordering is turned off. Please visit the pharmacy counter.');
      }
      storage.set(res.token);
      f.reset();
      showApp();
    } catch (err) {
      const msg = err.status === 401 || /credential/i.test(err.message) ? 'Invalid username or password.' : err.message;
      showFormError('#login-error', msg);
    } finally {
      submit.disabled = false;
    }
  });

  $('#register-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    const f = e.target;
    const submit = $('button[type=submit]', f);
    showFormError('#register-error', '');
    submit.disabled = true;
    try {
      await api('/Auth/register', {
        method: 'POST',
        body: {
          firstName: f.firstName.value.trim(), lastName: f.lastName.value.trim(),
          userName: f.userName.value.trim(), email: f.email.value.trim(), password: f.password.value,
          address: f.address.value.trim(), phone: f.phone.value.trim(),
        },
      });
      const user = f.userName.value.trim();
      f.reset();
      $('[data-auth-tab="login"]').click();
      $('#login-form').userName.value = user;
      $('#login-form').password.focus();
      toast('Account created. Please log in.', 'ok');
    } catch (err) {
      showFormError('#register-error', err.message);
    } finally {
      submit.disabled = false;
    }
  });

  $('#logout-btn').addEventListener('click', () => logout());
  $('#pw-btn').addEventListener('click', () => {
    modal({
      title: 'Change my password', submitText: 'Change password',
      body: '<label>Current password<input name="cur" type="password" autocomplete="current-password" required></label>' +
        '<label>New password (min 8 characters)<input name="pw" type="password" minlength="8" autocomplete="new-password" required></label>' +
        '<label>New password again<input name="pw2" type="password" minlength="8" autocomplete="new-password" required></label>',
      onSubmit: async (f) => {
        if (f.pw.value !== f.pw2.value) throw new Error('The two new passwords are not the same.');
        await api('/Auth/change-password', { method: 'POST', body: { currentPassword: f.cur.value, newPassword: f.pw.value } });
        toast('Password changed.', 'ok');
      },
    });
  });
  $('#menu-btn').addEventListener('click', () => document.body.classList.toggle('sidebar-open'));
  $('#sidebar-backdrop').addEventListener('click', () => document.body.classList.remove('sidebar-open'));
  window.addEventListener('hashchange', render);

  // ------------------------------------------------------------------ start
  const saved = storage.get();
  $$('.hero-name').forEach((el) => { el.textContent = SHOP_NAME; });
  api('/Settings/public').then(applySettings).catch(() => {});
  if (COUNTER_ONLY) {
    $('.auth-tabs').classList.add('hidden');
    $('#register-form').classList.add('hidden');
  }
  if (saved && setSession(saved) && (!COUNTER_ONLY || isStaff())) showApp(); else { storage.del(); showAuth(); }
})();
