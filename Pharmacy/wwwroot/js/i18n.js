/* Urdu / English switch. Translates the screen text by exact match; text that is not in the list stays in English. */
(function () {
  'use strict';

  const UR = {
    // ----- navigation
    'Overview': 'جائزہ', 'Sales': 'فروخت', 'Medicine Management': 'ادویات کا انتظام', 'Purchase & Inventory': 'خریداری اور اسٹاک',
    'Finance': 'مالیات', 'Customers': 'گاہک', 'Administration': 'انتظامیہ', 'Menu': 'مینو',
    'Dashboard': 'ڈیش بورڈ', 'Counter POS': 'کاؤنٹر سیل', 'Sales History': 'فروخت کی تاریخ', 'Sales Returns': 'فروخت کی واپسی',
    'Customer Ledger': 'گاہکوں کا کھاتہ', 'Medicine Catalog': 'ادویات کی فہرست', 'Categories': 'اقسام', 'Companies': 'کمپنیاں',
    'Suppliers': 'سپلائرز', 'Purchase Orders': 'خریداری کے آرڈر', 'Goods Receipts': 'مال کی وصولی', 'Stock': 'اسٹاک',
    'Stock Adjustment': 'اسٹاک ایڈجسٹمنٹ', 'Stock Movements': 'اسٹاک کی نقل و حرکت', 'Supplier Returns': 'سپلائر کو واپسی',
    'Supplier Accounts': 'سپلائر کے کھاتے', 'Expenses': 'اخراجات', 'Daily Closing': 'روزانہ حساب بندی', 'Reports': 'رپورٹس',
    'Staff': 'عملہ', 'Roles & Permissions': 'کردار اور اجازتیں', 'Settings': 'ترتیبات', 'Audit Log': 'سرگرمی کا ریکارڈ',
    'Shop': 'دکان', 'My Orders': 'میرے آرڈر', 'Pharmacy Management System': 'فارمیسی مینجمنٹ سسٹم',
    // ----- page headings
    'Customer ledger (udhaar)': 'گاہکوں کا کھاتہ (ادھار)', 'Companies / manufacturers': 'کمپنیاں / بنانے والے',
    'Goods receipts (GRN)': 'مال کی وصولی (GRN)', 'Medicine catalog': 'ادویات کی فہرست', 'Returns to supplier': 'سپلائر کو واپسی',
    'Roles & permissions': 'کردار اور اجازتیں', 'Staff accounts': 'عملے کے اکاؤنٹس', 'Pharmacy settings': 'فارمیسی کی ترتیبات',
    'Audit log': 'سرگرمی کا ریکارڈ', 'Sales returns': 'فروخت کی واپسی', 'Stock adjustment': 'اسٹاک ایڈجسٹمنٹ',
    'Stock movements': 'اسٹاک کی نقل و حرکت', 'Supplier accounts': 'سپلائر کے کھاتے', 'Purchase orders': 'خریداری کے آرڈر',
    'Daily closing': 'روزانہ حساب بندی', 'Customer orders': 'گاہکوں کے آرڈر', 'My orders': 'میرے آرڈر',
    '1. Add medicines': '۱۔ ادویات شامل کریں', '2. Bill': '۲۔ بل', 'Sales - last 7 days': 'فروخت - پچھلے ۷ دن',
    'Database backup': 'ڈیٹا بیس کا بیک اپ', 'Change my password': 'میرا پاس ورڈ تبدیل کریں',
    // ----- dashboard
    "Today's sales": 'آج کی فروخت', 'Total bills today': 'آج کے کل بل', 'Low stock items': 'کم اسٹاک والی ادویات',
    'Near expiry batches': 'ایکسپائری کے قریب بیچ', 'Out of stock': 'اسٹاک ختم', 'Expired batches': 'ایکسپائر بیچ',
    'Medicines in catalog': 'فہرست میں ادویات',
    // ----- login
    'Pharmacy Login': 'فارمیسی لاگ اِن', 'Sign in to continue': 'جاری رکھنے کے لیے لاگ اِن کریں', 'Login': 'لاگ اِن', 'Register': 'رجسٹر',
    'Username': 'یوزر نیم', 'Password': 'پاس ورڈ', 'Create account': 'اکاؤنٹ بنائیں', 'First name': 'پہلا نام', 'Last name': 'آخری نام',
    'Email': 'ای میل', 'Phone': 'فون', 'Address': 'پتہ',
    // ----- common buttons
    'Add': 'شامل کریں', 'Add 1': '۱ شامل کریں', 'Alt.': 'متبادل', 'Substitutes': 'متبادل ادویات', 'Unavailable': 'دستیاب نہیں',
    'Cancel': 'منسوخ', 'Save': 'محفوظ کریں', 'Close': 'بند کریں', 'Done': 'مکمل', 'Edit': 'ترمیم', 'Delete': 'حذف کریں',
    'Disable': 'بند کریں', 'Enable': 'چالو کریں', 'View': 'دیکھیں', 'View bill': 'بل دیکھیں', 'Print': 'پرنٹ', 'Print bill': 'بل پرنٹ کریں',
    'Print receipt (80mm)': 'رسید پرنٹ کریں (80mm)', 'Send on WhatsApp': 'واٹس ایپ پر بھیجیں', 'Label': 'لیبل', 'Batches': 'بیچ',
    'Ledger': 'کھاتہ', 'Ledger / history': 'کھاتہ / تاریخ', 'Pay': 'ادائیگی', 'Receive payment': 'ادائیگی وصول کریں',
    'Reset password': 'پاس ورڈ ری سیٹ', 'Change password': 'پاس ورڈ تبدیل کریں', 'Save settings': 'ترتیبات محفوظ کریں',
    'Export CSV': 'CSV ڈاؤن لوڈ', 'Import from Excel': 'ایکسل سے امپورٹ', 'Sample catalog': 'نمونے کی فہرست', 'Download template': 'ٹیمپلیٹ ڈاؤن لوڈ',
    'Import': 'امپورٹ', 'Backup now': 'ابھی بیک اپ لیں', 'Try again': 'دوبارہ کوشش کریں', 'Close the day': 'دن بند کریں',
    'Complete sale and make bill': 'فروخت مکمل کریں اور بل بنائیں', 'Adjust / write off': 'ایڈجسٹ / ضائع',
    '+ Add medicine': '+ دوا شامل کریں', '+ Add category': '+ قسم شامل کریں', '+ Add company': '+ کمپنی شامل کریں',
    '+ Add supplier': '+ سپلائر شامل کریں', '+ Add staff': '+ عملہ شامل کریں', '+ Add expense': '+ خرچہ شامل کریں',
    '+ New customer': '+ نیا گاہک', '+ New customer (needed for udhaar / credit)': '+ نیا گاہک (ادھار کے لیے ضروری)',
    '+ New purchase order': '+ نیا خریداری آرڈر', '+ New receipt': '+ نئی وصولی', '+ New return': '+ نئی واپسی', '+ Add another item': '+ ایک اور آئٹم',
    'Receive stock': 'اسٹاک وصول کریں', 'Save return': 'واپسی محفوظ کریں', 'Return items': 'اشیاء واپس کریں',
    'Void sale (return stock)': 'فروخت منسوخ (اسٹاک واپس)', 'Logout': 'لاگ آؤٹ',
    // ----- table headers
    'Action': 'عمل', 'Already returned': 'پہلے واپس', 'Amount': 'رقم', 'Availability': 'دستیابی', 'Available': 'دستیاب',
    'Balance (udhaar)': 'بقایا (ادھار)', 'Balance': 'بقایا', 'Barcode': 'بار کوڈ', 'Batch no': 'بیچ نمبر', 'Batch': 'بیچ',
    'Bill': 'بل', 'Bills': 'بل', 'By': 'بذریعہ', 'Cash paid back': 'نقد واپس', 'Category': 'قسم', 'Closed by': 'بند کرنے والا',
    'Company': 'کمپنی', 'Cost value': 'لاگت کی مالیت', 'Cost': 'لاگت', 'Counted': 'گنتی', 'Credit': 'ادھار', 'Customer': 'گاہک',
    'Date': 'تاریخ', 'Details': 'تفصیل', 'Difference': 'فرق', 'Discount (Rs)': 'رعایت (روپے)', 'Discount': 'رعایت',
    'Expected cash': 'متوقع نقد', 'Expected': 'متوقع', 'Expired qty': 'ایکسپائر مقدار', 'Expiry': 'ایکسپائری', 'File': 'فائل',
    'GRN #': 'GRN نمبر', 'Generic': 'جینرک', 'In stock': 'اسٹاک میں', 'Invoice': 'انوائس', 'Items': 'آئٹمز', 'Left': 'باقی',
    'Line total': 'لائن کل', 'Medicine': 'دوا', 'Medicines': 'ادویات', 'Method': 'طریقہ', 'Mfg': 'تیاری', 'Name': 'نام',
    'Nearest expiry': 'قریب ترین ایکسپائری', 'Net': 'خالص', 'Note': 'نوٹ', 'Order': 'آرڈر', 'Ordered': 'آرڈر شدہ', 'PO': 'PO',
    'Paid': 'ادا شدہ', 'Payment': 'ادائیگی', 'Prescription': 'نسخہ', 'Price': 'قیمت', 'Purchased': 'خریدا', 'Qty': 'مقدار',
    'Quantity': 'مقدار', 'Reason': 'وجہ', 'Received': 'وصول', 'Reference': 'حوالہ', 'Refund': 'رقم واپسی', 'Remaining': 'باقی',
    'Return qty': 'واپسی مقدار', 'Return': 'واپسی', 'Returned': 'واپس', 'Returns': 'واپسیاں', 'Revenue': 'آمدنی', 'Role': 'کردار',
    'Sale price': 'فروخت کی قیمت', 'Sale value': 'فروخت کی مالیت', 'Size': 'سائز', 'Sold': 'فروخت', 'Status': 'حالت',
    'Subtotal': 'ذیلی کل', 'Supplier': 'سپلائر', 'Tax': 'ٹیکس', 'Total cost': 'کل لاگت', 'Total': 'کل', 'Type': 'قسم',
    'Udhaar reduced': 'ادھار کم', 'Unit cost': 'فی یونٹ لاگت', 'Units sold': 'فروخت شدہ یونٹ', 'User': 'صارف', 'We owe': 'ہم نے دینا ہے',
    'What the user can do': 'صارف کیا کر سکتا ہے', 'When': 'کب',
    // ----- POS
    'Walk-in customer (no account)': 'عام گاہک (بغیر اکاؤنٹ)', 'Name (optional)': 'نام (اختیاری)', 'Phone (optional)': 'فون (اختیاری)',
    'Prescription needed': 'نسخہ ضروری', 'Grand total': 'کل رقم', 'Extra discount on whole bill (Rs)': 'پورے بل پر اضافی رعایت (روپے)',
    'Tax %': 'ٹیکس %', 'Amount received': 'وصول شدہ رقم', 'Cash': 'نقد', 'Card': 'کارڈ', 'Bank transfer': 'بینک ٹرانسفر', 'Cash + Card': 'نقد + کارڈ',
    'Prescription checked (customer showed it)': 'نسخہ چیک کر لیا (گاہک نے دکھایا)', 'Customer name': 'گاہک کا نام',
    'No medicine added yet. Search above and press Add.': 'ابھی کوئی دوا شامل نہیں۔ اوپر تلاش کریں اور شامل کریں دبائیں۔',
    // ----- states
    'Active': 'فعال', 'Inactive': 'غیر فعال', 'Placed': 'موصول', 'Confirmed': 'تصدیق شدہ', 'Delivered': 'مکمل', 'Cancelled': 'منسوخ',
    'Approved': 'منظور', 'Rejected': 'مسترد', 'Pending': 'زیر التواء', 'Loading...': 'لوڈ ہو رہا ہے...',
    'Yes': 'ہاں', 'No': 'نہیں', 'All': 'سب', 'Please confirm': 'براہ کرم تصدیق کریں', 'Admin': 'ایڈمن', 'Pharmacist': 'فارماسسٹ',
    'Cashier': 'کیشئر', 'Inventory Manager': 'انوینٹری مینیجر', 'Accountant': 'اکاؤنٹنٹ',
    // ----- dialogs / forms
    'Current password': 'موجودہ پاس ورڈ', 'New password (min 8 characters)': 'نیا پاس ورڈ (کم از کم ۸ حروف)', 'New password again': 'نیا پاس ورڈ دوبارہ',
    'Number of labels': 'لیبلز کی تعداد', 'Show price on label': 'لیبل پر قیمت دکھائیں', 'CSV file': 'CSV فائل',
    'Medicine name (brand)': 'دوا کا نام (برانڈ)', 'Generic name': 'جینرک نام', 'Company / manufacturer': 'کمپنی / بنانے والا',
    'Strength': 'طاقت', 'Dosage form': 'خوراک کی شکل', 'Pack size': 'پیک سائز', 'Sale price (per pack)': 'فروخت کی قیمت (فی پیک)',
    'Prescription required': 'نسخہ ضروری ہے', 'Active (can be sold)': 'فعال (فروخت ہو سکتی ہے)', 'Notes (optional)': 'نوٹس (اختیاری)',
    'Pharmacy name (shown on bills and login)': 'فارمیسی کا نام (بل اور لاگ اِن پر)', 'Default tax % on bills': 'بل پر طے شدہ ٹیکس %',
    'Low stock limit (units)': 'کم اسٹاک کی حد (یونٹ)', 'Expiry alert (days)': 'ایکسپائری الرٹ (دن)', 'Text at the bottom of the bill': 'بل کے نیچے لکھا جانے والا متن',
    'Import finished': 'امپورٹ مکمل', 'New medicines': 'نئی ادویات', 'Already in catalog': 'پہلے سے فہرست میں', 'Stock batches added': 'اسٹاک بیچ شامل', 'Rows skipped': 'چھوڑی گئی قطاریں',
    'Rows that need fixing': 'جن قطاروں کو درست کرنا ہے', 'All rows were imported.': 'تمام قطاریں امپورٹ ہو گئیں۔',
    'Import medicines from Excel / CSV': 'ایکسل / CSV سے ادویات امپورٹ کریں', 'New customer': 'نیا گاہک', 'Add expense': 'خرچہ شامل کریں',
    'Add staff account': 'عملے کا اکاؤنٹ شامل کریں', 'New goods receipt': 'مال کی نئی وصولی', 'New purchase order': 'نیا خریداری آرڈر',
    'Return medicines to supplier': 'سپلائر کو ادویات واپس کریں', 'Return items': 'اشیاء واپس کریں', 'Reject prescription': 'نسخہ مسترد کریں',
    'Supplier': 'سپلائر', 'Invoice no': 'انوائس نمبر', 'Batch No': 'بیچ نمبر', 'Mfg date': 'تیاری کی تاریخ', 'Expiry date': 'ایکسپائری کی تاریخ',
    'Cost price': 'لاگت کی قیمت', 'Sale Price': 'فروخت کی قیمت', 'MFG DATE': 'تیاری', 'EXPIRY DATE': 'ایکسپائری', 'QTY': 'مقدار', 'COST': 'لاگت',
    // ----- toasts
    'Password changed.': 'پاس ورڈ تبدیل ہو گیا۔', 'Settings saved.': 'ترتیبات محفوظ ہو گئیں۔', 'Customer added.': 'گاہک شامل ہو گیا۔',
    'Done.': 'مکمل۔', 'Enter the quantity to return.': 'واپسی کی مقدار لکھیں۔', 'Add at least one medicine.': 'کم از کم ایک دوا شامل کریں۔',
  };

  // texts that start with a known phrase and end with a name (bill number, medicine, ...)
  const PREFIX = [
    ['Bill ', 'بل '], ['Return items - ', 'اشیاء کی واپسی - '], ['Batches - ', 'بیچ - '], ['Receive payment from ', 'ادائیگی وصول کریں از '],
    ['Barcode labels - ', 'بار کوڈ لیبل - '], ['Substitutes for ', 'متبادل ادویات برائے '], ['Reset password for ', 'پاس ورڈ ری سیٹ برائے '],
    ['Subtotal ', 'ذیلی کل '], ['Discount ', 'رعایت '],
  ];

  let lang = 'en';
  try { lang = localStorage.getItem('lang') || 'en'; } catch (e) { /* ignore */ }

  const SKIP = new Set(['SCRIPT', 'STYLE', 'TEXTAREA', 'CODE', 'SVG']);

  function translate(text) {
    const t = text.trim();
    if (!t) return null;
    if (Object.prototype.hasOwnProperty.call(UR, t)) return text.replace(t, UR[t]);
    for (const [en, ur] of PREFIX) {
      if (t.length > en.length && t.startsWith(en)) return text.replace(en, ur);
    }
    return null;
  }

  function walk(root) {
    const w = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
    let n;
    const nodes = [];
    while ((n = w.nextNode())) nodes.push(n);
    for (const node of nodes) {
      const p = node.parentElement;
      if (!p || SKIP.has(p.tagName.toUpperCase())) continue;
      if (lang === 'ur') {
        if (node.__en === undefined) {
          const r = translate(node.nodeValue);
          if (r !== null) { node.__en = node.nodeValue; node.nodeValue = r; }
        }
      } else if (node.__en !== undefined) {
        node.nodeValue = node.__en;
        delete node.__en;
      }
    }
    if (root.querySelectorAll) {
      root.querySelectorAll('[placeholder],[title]').forEach((el) => {
        ['placeholder', 'title'].forEach((a) => {
          const v = el.getAttribute(a);
          if (!v) return;
          const key = 'data-en-' + a;
          if (lang === 'ur') {
            if (!el.hasAttribute(key)) {
              const r = translate(v);
              if (r !== null) { el.setAttribute(key, v); el.setAttribute(a, r); }
            }
          } else if (el.hasAttribute(key)) {
            el.setAttribute(a, el.getAttribute(key));
            el.removeAttribute(key);
          }
        });
      });
    }
  }

  let queued = false;
  function schedule() {
    if (queued) return;
    queued = true;
    requestAnimationFrame(() => { queued = false; if (lang === 'ur') walk(document.body); });
  }

  function apply() {
    document.body.classList.toggle('lang-ur', lang === 'ur');
    document.documentElement.lang = lang === 'ur' ? 'ur' : 'en';
    const btn = document.getElementById('lang-btn');
    if (btn) btn.textContent = lang === 'ur' ? 'English' : 'اردو';
    walk(document.body);
  }

  function init() {
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.id = 'lang-btn';
    btn.title = 'Urdu / English';
    btn.addEventListener('click', () => {
      lang = lang === 'ur' ? 'en' : 'ur';
      try { localStorage.setItem('lang', lang); } catch (e) { /* ignore */ }
      apply();
    });
    document.body.appendChild(btn);
    new MutationObserver(schedule).observe(document.body, { childList: true, subtree: true });
    apply();
  }

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
  else init();
})();
