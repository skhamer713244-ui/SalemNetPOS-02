// @ts-nocheck
let currentPos = JSON.parse(localStorage.getItem('salem_pos_device'));
let totalSales = 0;
let lastTransactionData = null;
const RATE_PER_RIAL = 7.5;
const NETWORK_PREFIX = '967';

window.addEventListener('load', () => {
    if (!currentPos) {
        const setupPosId = document.getElementById('setupPosId');
        if (setupPosId) setupPosId.value = `AL-SALEM-${Math.floor(100 + Math.random() * 899)}`;
        document.getElementById('setupScreen')?.classList.remove('hidden');
    } else {
        document.getElementById('setupScreen')?.classList.add('hidden');
        updatePosIdentity();
        showSecurityLock();
    }
    generateCredentials();
});

function updatePosIdentity() {
    if (!currentPos) return;
    const label = `${currentPos.terminalName || currentPos.TerminalName || 'نقطة البيع'} (${currentPos.code || currentPos.Code || '---'})`;
    const lockBadge = document.getElementById('lockScreenPosBadge');
    const headerName = document.getElementById('headerPosName');
    if (lockBadge) lockBadge.innerText = `نقطة البيع: ${label}`;
    if (headerName) headerName.innerText = label;
}

async function handleSetupPOS(e) {
    e.preventDefault();
    const payload = {
        code: document.getElementById('setupPosId').value.trim(),
        terminalName: document.getElementById('setupPosName').value.trim(),
        username: document.getElementById('setupUsername').value.trim(),
        password: document.getElementById('setupPassword').value.trim()
    };
    try {
        const res = await fetch('/api/posapi/setup', {
            method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload)
        });
        if (!res.ok) throw new Error('setup failed');
        currentPos = await res.json();
        localStorage.setItem('salem_pos_device', JSON.stringify(currentPos));
        document.getElementById('setupScreen')?.classList.add('hidden');
        updatePosIdentity();
        showSecurityLock();
    } catch {
        alert('حدث خطأ أثناء تفعيل النقطة أو المعرّف مستخدم مسبقاً.');
    }
}

async function handleExistingPosLogin(e) {
    e.preventDefault();
    const errorBox = document.getElementById('existingPosError');
    const username = document.getElementById('existingPosUsername').value.trim();
    const password = document.getElementById('existingPosPassword').value.trim();
    errorBox?.classList.add('hidden');

    try {
        const res = await fetch('/api/posapi/login-existing', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ username, password })
        });
        const body = await res.json().catch(() => ({}));
        if (!res.ok) throw new Error(body.message || `تعذر تسجيل الدخول (HTTP ${res.status}).`);

        currentPos = body;
        localStorage.setItem('salem_pos_device', JSON.stringify(currentPos));
        document.getElementById('setupScreen')?.classList.add('hidden');
        document.getElementById('securityLockScreen')?.classList.add('hidden');
        const mainApp = document.getElementById('mainPosApp');
        mainApp?.classList.remove('hidden');
        mainApp?.classList.add('flex');
        updatePosIdentity();
        loadPosTransactions();
    } catch (error) {
        if (errorBox) {
            errorBox.innerText = `⚠️ ${error.message || 'بيانات الدخول غير صحيحة.'}`;
            errorBox.classList.remove('hidden');
        }
    }
}

function showSecurityLock() {
    document.getElementById('securityLockScreen')?.classList.remove('hidden');
    const mainApp = document.getElementById('mainPosApp');
    mainApp?.classList.add('hidden');
    mainApp?.classList.remove('flex');
    document.getElementById('loginErrorMsg')?.classList.add('hidden');
    const pass = document.getElementById('loginPassword');
    if (pass) pass.value = '';
}

async function handleUnlockPOS(e) {
    e.preventDefault();
    const inputUser = document.getElementById('loginUsername').value.trim();
    const inputPass = document.getElementById('loginPassword').value.trim();
    if (!currentPos) return;

    try {
        const res = await fetch('/api/posapi/login', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ code: currentPos.code || currentPos.Code, username: inputUser, password: inputPass })
        });
        if (!res.ok) {
            const errorBody = await res.json().catch(() => ({}));
            throw new Error(errorBody.message || (res.status === 401 ? 'بيانات الدخول غير صحيحة.' : `تعذر تسجيل الدخول (HTTP ${res.status}).`));
        }
        currentPos = await res.json();
        localStorage.setItem('salem_pos_device', JSON.stringify(currentPos));
        document.getElementById('securityLockScreen').classList.add('hidden');
        const mainApp = document.getElementById('mainPosApp');
        mainApp.classList.remove('hidden');
        mainApp.classList.add('flex');
        loadPosTransactions();
    } catch (error) {
        const errBox = document.getElementById('loginErrorMsg');
        errBox.innerText = `⚠️ ${error.message || 'تعذر تسجيل الدخول. تحقق من الاتصال بالخادم.'}`;
        errBox.classList.remove('hidden');
    }
}

function switchTab(tabName) {
    ['recharge', 'create', 'logs'].forEach(t => {
        document.getElementById(`section-${t}`)?.classList.add('hidden');
        const btn = document.getElementById(`tab-${t}`);
        btn?.classList.remove('tab-active');
        btn?.classList.add('text-gray-500');
    });
    document.getElementById(`section-${tabName}`)?.classList.remove('hidden');
    const activeBtn = document.getElementById(`tab-${tabName}`);
    activeBtn?.classList.add('tab-active');
    activeBtn?.classList.remove('text-gray-500');
    if (tabName === 'logs') loadPosTransactions();
}

function setQuickAmount(value) {
    document.getElementById('rechargeAmount').value = value;
    calculateMbPreview();
}

function calculateValidityHours(amount) {
    if (amount <= 0) return 0;
    const days = Math.min(30, Math.max(1, Math.ceil((amount / 100 + 1) / 2)));
    return days * 24;
}

function calculateMbPreview() {
    const amount = parseFloat(document.getElementById('rechargeAmount')?.value) || 0;
    const mb = amount * RATE_PER_RIAL;
    const hours = calculateValidityHours(amount);
    const days = hours ? (hours / 24).toFixed(1).replace('.0', '') : '0';
    const mbPrev = document.getElementById('mbPreview');
    const gbPrev = document.getElementById('gbPreview');
    if (mbPrev) mbPrev.innerText = `${mb.toLocaleString()} ميجابايت`;
    if (gbPrev) gbPrev.innerText = `${(mb / 1024).toFixed(2)} جيجا (صلاحية: ${hours} ساعة / ${days} يوم)`;
}

function generateCredentials() {
    const serial = `${NETWORK_PREFIX}${Math.floor(100000 + Math.random() * 900000)}`;
    const serialInput = document.getElementById('newSerial');
    if (serialInput) serialInput.value = serial;
    checkSerialStatus(serial);
}

async function checkSerialStatus(serial) {
    if (!serial) return;
    try {
        const res = await fetch(`/api/posapi/check-user/${encodeURIComponent(serial)}`);
        if (!res.ok) return;
        await res.json();
    } catch (err) {
        console.error('خطأ في فحص الحساب:', err);
    }
}

async function searchAccountsByPhone() {
    const input = document.getElementById('rechargePhoneLookup');
    const select = document.getElementById('rechargeAccountChoices');
    const message = document.getElementById('rechargePhoneLookupMessage');
    const phone = input?.value.trim() || '';
    select?.classList.add('hidden');
    if (message) message.classList.add('hidden');
    if (!phone) return showAlert('أدخل رقم هاتف المشترك أولاً.', 'error');

    try {
        const res = await fetch(`/api/posapi/accounts-by-phone?phone=${encodeURIComponent(phone)}`);
        const data = await res.json().catch(() => []);
        if (!res.ok) throw new Error(data.message || 'تعذر البحث برقم الهاتف.');
        if (!data.length) throw new Error('لا توجد حسابات مرتبطة بهذا الرقم.');

        select.innerHTML = '<option value="">اختر الحساب المطلوب للشحن</option>' + data.map(account =>
            `<option value="${escapeHtml(account.accountSerial)}">${escapeHtml(account.accountSerial)} — ${escapeHtml(account.customerName || 'بدون اسم')} — ${escapeHtml(account.lastProfileName || 'بدون باقة')}</option>`
        ).join('');
        select.classList.remove('hidden');
        if (data.length === 1) select.value = data[0].accountSerial;
        if (data.length === 1) selectRechargeAccount(data[0].accountSerial);
    } catch (error) {
        if (message) {
            message.innerText = error.message || 'لا توجد نتائج.';
            message.className = 'mt-2 text-xs font-bold text-red-700';
            message.classList.remove('hidden');
        }
    }
}

function selectRechargeAccount(serial) {
    if (!serial) return;
    const input = document.getElementById('rechargeSerial');
    if (input) input.value = serial;
    showAlert(`تم اختيار الحساب ${serial}. أدخل مبلغ الشحن ثم أكد العملية.`, 'success');
}

async function sendTransactionToServer(payload) {
    try {
        const res = await fetch('/api/posapi/transaction', {
            method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(payload)
        });
        if (res.status === 403) {
            alert('⚠️ تم إيقاف أو حذف هذه النقطة من قبل الإدارة!');
            showSecurityLock();
            return null;
        }
        if (!res.ok) {
            const error = await res.json().catch(() => ({}));
            showAlert(error.message || 'فشل تنفيذ العملية', 'error');
            return null;
        }
        const data = await res.json();
        return data.transaction || data;
    } catch (err) {
        console.error('خطأ في الاتصال بالخادم:', err);
        showAlert('خطأ في الاتصال بالخادم', 'error');
        return null;
    }
}

async function handleRecharge(e) {
    e.preventDefault();
    const serial = document.getElementById('rechargeSerial').value.trim();
    const amount = parseFloat(document.getElementById('rechargeAmount').value);
    if (!/^\d{9}$/.test(serial)) return showAlert('يجب أن يتكون الرقم التسلسلي من 9 أرقام!', 'error');
    if (!amount || amount <= 0) return showAlert('أدخل مبلغاً صحيحاً أكبر من صفر.', 'error');

    const tx = await sendTransactionToServer({ posCode: currentPos.code, accountSerial: serial, amount });
    if (!tx) return;
    showAlert(`تم شحن الحساب (${serial}) بمبلغ ${amount} ريال بنجاح!`, 'success');
    document.getElementById('rechargeForm').reset();
    calculateMbPreview();
    await loadPosTransactions();
    const phone = tx.customerPhone || '';
    showReceiptModal(tx, { phone });
    if (phone) shareViaWhatsApp();
}

async function handleCreateAccount(e) {
    e.preventDefault();
    const serial = document.getElementById('newSerial').value.trim();
    const customerName = document.getElementById('customerName')?.value.trim() || '';
    const phone = document.getElementById('customerPhone')?.value.trim() || '';
    if (!customerName || !phone) return showAlert('اسم المشترك ورقم هاتفه مطلوبان لتفعيل الشحن البنكي التلقائي.', 'error');
    const amount = parseFloat(document.getElementById('initialDeposit').value) || 0;
    const tx = await sendTransactionToServer({
        posCode: currentPos.code, accountSerial: serial, customerName, customerPhone: phone, amount
    });
    if (!tx) return;
    showAlert(`تم إنشاء الحساب (${serial}) وحفظه بنجاح!`, 'success');
    await loadPosTransactions();
    showReceiptModal(tx, { phone });
    if (phone) shareViaWhatsApp();
    document.getElementById('initialDeposit').value = '0';
    document.getElementById('customerName').value = '';
    document.getElementById('customerPhone').value = '';
    generateCredentials();
}

async function loadPosTransactions() {
    if (!currentPos?.code) return;
    try {
        const res = await fetch(`/api/posapi/pos-transactions/${encodeURIComponent(currentPos.code)}`);
        if (!res.ok) return;
        const transactions = await res.json();
        const tbody = document.getElementById('logsTableBody');
        if (!tbody) return;
        totalSales = transactions.reduce((sum, tx) => sum + Number(tx.amount || 0), 0);
        document.getElementById('totalSalesDisplay').innerText = `${totalSales.toLocaleString()} ريال`;
        document.getElementById('logsCount').innerText = transactions.length;
        if (!transactions.length) {
            tbody.innerHTML = '<tr><td colspan="6" class="text-center py-6 text-gray-400">لا توجد عمليات مسجلة حتى الآن</td></tr>';
            return;
        }
        tbody.innerHTML = transactions.map((tx, index) => {
            const isCreate = tx.operationType === 'Create';
            return `<tr class="hover:bg-slate-50 text-center border-b">
                <td class="py-3 px-4 text-slate-500">${index + 1}</td>
                <td class="py-3 px-4 font-mono font-bold text-indigo-600" dir="ltr">${escapeHtml(tx.accountSerial)}</td>
                <td class="py-3 px-4 font-semibold"><span class="${isCreate ? 'bg-emerald-100 text-emerald-800' : 'bg-blue-100 text-blue-800'} px-2 py-1 rounded text-xs font-bold">${isCreate ? 'إنشاء جديد' : 'شحن رصيد'}</span></td>
                <td class="py-3 px-4 font-mono">${Number(tx.amount).toLocaleString()} ريال</td>
                <td class="py-3 px-4 font-mono text-emerald-600">${Number(tx.mbAdded).toLocaleString()} ميجا</td>
                <td class="py-3 px-4 text-xs text-slate-500">${new Date(tx.date).toLocaleString('ar-YE')}</td>
            </tr>`;
        }).join('');
    } catch (err) {
        console.error('فشل جلب سجل العمليات:', err);
    }
}

function showAlert(message, type) {
    const box = document.getElementById('alertBox');
    if (!box) return;
    box.className = `mb-6 p-4 rounded-xl shadow-md border flex items-center justify-between fade-in ${type === 'success' ? 'bg-emerald-50 border-emerald-300 text-emerald-900' : 'bg-red-50 border-red-300 text-red-900'}`;
    document.getElementById('alertIcon').innerText = type === 'success' ? '✅' : '⚠️';
    document.getElementById('alertMessage').innerText = message;
    box.classList.remove('hidden');
}

function showReceiptModal(txData, details = {}) {
    lastTransactionData = { ...txData, customerPhone: details.phone || txData.customerPhone || '' };
    document.getElementById('recPosCode').innerText = txData.posCode || currentPos?.code || '---';
    document.getElementById('recType').innerText = txData.operationType === 'Create' ? 'إنشاء حساب جديد' : 'شحن رصيد';
    document.getElementById('recSerial').innerText = txData.accountSerial || '---';
    document.getElementById('recAmount').innerText = `${Number(txData.amount || 0).toLocaleString()} ريال`;
    document.getElementById('recMb').innerText = `${Number(txData.mbAdded || 0).toLocaleString()} ميجا`;
    document.getElementById('recPhone').innerText = lastTransactionData.customerPhone || '---';
    document.getElementById('recDate').innerText = new Date(txData.date).toLocaleString('ar-YE');
    document.getElementById('receiptModal').classList.remove('hidden');
}

function closeReceiptModal() { document.getElementById('receiptModal')?.classList.add('hidden'); }

function printReceipt() {
    const content = document.getElementById('receiptContent')?.innerHTML || '';
    const win = window.open('', '_blank', 'width=420,height=650');
    if (!win) return;
    win.document.write(`<html dir="rtl"><head><title>إيصال شبكة السالم نت</title><style>body{font-family:Arial,sans-serif;width:80mm;margin:auto;padding:8px;font-size:13px}h3{text-align:center}#receiptContent>div{display:flex;justify-content:space-between;margin:8px 0;border-bottom:1px dashed #ddd;padding-bottom:4px}@media print{button{display:none}}</style></head><body><h3>شبكة السالم نت</h3><div id="receiptContent">${content}</div><script>window.onload=()=>{window.print();window.close();}<\/script></body></html>`);
    win.document.close();
}

function shareViaWhatsApp() {
    if (!lastTransactionData) return;
    const type = lastTransactionData.operationType === 'Create' ? 'إنشاء حساب إنترنت جديد' : 'شحن رصيد باقة';
    const message = `*شبكة السالم نت - إيصال سداد*\n━━━━━━━━━━━━━━━\n🔹 نوع الخدمة: ${type}\n👤 رقم الحساب: ${lastTransactionData.accountSerial}\n💰 المبلغ: ${lastTransactionData.amount} ريال يمني\n📡 الرصيد المضاف: ${lastTransactionData.mbAdded} ميجابايت\n🏪 نقطة البيع: ${lastTransactionData.posCode}\n📞 هاتف الزبون: ${lastTransactionData.customerPhone || '---'}\n⏱️ الوقت: ${new Date(lastTransactionData.date).toLocaleString('ar-YE')}\n━━━━━━━━━━━━━━━\nشكراً لاختياركم شبكة السالم نت!`;
    const phone = String(lastTransactionData.customerPhone || '').replace(/\D/g, '');
    const internationalPhone = phone.startsWith('0') ? `967${phone.slice(1)}` : (phone.startsWith('967') ? phone : `967${phone}`);
    const url = internationalPhone.length >= 12
        ? `https://wa.me/${internationalPhone}?text=${encodeURIComponent(message)}`
        : `https://api.whatsapp.com/send?text=${encodeURIComponent(message)}`;
    window.open(url, '_blank');
}

function escapeHtml(value) {
    return String(value ?? '').replace(/[&<>'"]/g, char => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', "'": '&#39;', '"': '&quot;' }[char]));
}

document.addEventListener('DOMContentLoaded', () => {
    const rechargeSerial = document.getElementById('rechargeSerial');
    rechargeSerial?.addEventListener('input', function () { this.value = this.value.replace(/[^0-9]/g, '').slice(0, 9); });
    const newSerial = document.getElementById('newSerial');
    newSerial?.addEventListener('input', function () { checkSerialStatus(this.value); });
});
