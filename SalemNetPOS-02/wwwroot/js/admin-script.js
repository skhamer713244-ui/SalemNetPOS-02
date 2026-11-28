// @ts-nocheck
let reportRequestInProgress = false;

 document.addEventListener('DOMContentLoaded', () => {
    loadAdminData();
    fetchReports();
    loadBankDeposits();
    setInterval(loadAdminData, 3000);
    setInterval(loadBankDeposits, 3000);
});

async function loadAdminData() {
    try {
        const res = await fetch('/api/posapi/admin-data', { cache: 'no-store' });
        if (!res.ok) return;
        const data = await res.json();
        const terminals = data.terminals || [];
        const transactions = data.transactions || [];
        document.getElementById('statTotalPos').innerText = terminals.length;
        document.getElementById('statActivePos').innerText = terminals.filter(t => t.isActive).length;
        document.getElementById('statTotalRevenue').innerText = `${transactions.reduce((s, t) => s + Number(t.amount || 0), 0).toLocaleString()} ريال`;
        document.getElementById('statTotalMb').innerText = `${transactions.reduce((s, t) => s + Number(t.mbAdded || 0), 0).toLocaleString()} ميجا`;
        renderTerminals(terminals);
        renderTransactions(transactions);
        populateReportTerminals(terminals);
    } catch (err) {
        console.error('خطأ في جلب بيانات الإدارة:', err);
    }
}

function renderTerminals(terminals) {
    const body = document.getElementById('terminalsTableBody');
    if (!body) return;
    body.innerHTML = terminals.length ? terminals.map(term => `<tr class="hover:bg-slate-50 transition">
        <td class="py-3.5 px-4 font-mono font-bold text-indigo-700" dir="ltr">${safe(term.code)}</td>
        <td class="py-3.5 px-4 font-bold text-slate-800">${safe(term.terminalName)}</td>
        <td class="py-3.5 px-4 font-mono text-blue-600" dir="ltr">${safe(term.username)}</td>
        <td class="py-3.5 px-4 font-mono text-amber-600" dir="ltr">${safe(term.password || '******')}</td>
        <td class="py-3.5 px-4 text-center"><span class="px-3 py-1 rounded-full text-xs font-bold ${term.isActive ? 'bg-emerald-100 text-emerald-800' : 'bg-red-100 text-red-800'}">${term.isActive ? 'نشط' : 'موقوف'}</span></td>
        <td class="py-3.5 px-4 text-center space-x-1 space-x-reverse"><button onclick="toggleTerminal(${term.id})" class="px-3 py-1.5 rounded-lg text-xs font-bold text-white ${term.isActive ? 'bg-red-500 hover:bg-red-600' : 'bg-emerald-500 hover:bg-emerald-600'}">${term.isActive ? 'إيقاف' : 'تفعيل'}</button>${term.isActive ? '' : `<button onclick="deleteTerminal(${term.id}, '${safeAttr(term.code)}')" class="px-3 py-1.5 rounded-lg text-xs font-bold text-white bg-slate-700 hover:bg-red-700">حذف</button>`}</td>
    </tr>`).join('') : '<tr><td colspan="6" class="text-center py-6 text-gray-400">لا توجد نقاط بيع مسجلة حتى الآن</td></tr>';
}

function renderTransactions(transactions) {
    const body = document.getElementById('allTransactionsBody');
    if (!body) return;
    body.innerHTML = transactions.length ? transactions.map((tx, index) => `<tr class="hover:bg-slate-50 transition">
        <td class="py-3.5 px-4 text-slate-500">${index + 1}</td><td class="py-3.5 px-4 font-bold text-indigo-600">${safe(tx.posCode)}</td>
        <td class="py-3.5 px-4 font-semibold">${tx.operationType === 'Create' ? 'إنشاء حساب' : 'شحن رصيد'}</td>
        <td class="py-3.5 px-4 font-mono font-bold" dir="ltr">${safe(tx.accountSerial)}</td><td class="py-3.5 px-4 font-mono font-bold text-blue-700">${Number(tx.amount || 0).toLocaleString()} ريال</td>
        <td class="py-3.5 px-4 font-mono text-emerald-600">${Number(tx.mbAdded || 0).toLocaleString()} ميجا</td><td class="py-3.5 px-4 text-xs text-slate-500">${new Date(tx.date).toLocaleString('ar-YE')}</td>
    </tr>`).join('') : '<tr><td colspan="7" class="text-center py-6 text-gray-400">لا توجد عمليات مسجلة حتى الآن</td></tr>';
}

function populateReportTerminals(terminals) {
    const select = document.getElementById('reportPosFilter');
    if (!select) return;
    const selected = select.value || 'all';
    select.innerHTML = '<option value="all">جميع نقاط البيع</option>' + terminals.map(t => `<option value="${safeAttr(t.code)}">${safe(t.terminalName)} (${safe(t.code)})</option>`).join('');
    select.value = terminals.some(t => t.code === selected) ? selected : 'all';
}

async function fetchReports() {
    if (reportRequestInProgress) return;
    reportRequestInProgress = true;
    try {
        const params = new URLSearchParams({ posCode: document.getElementById('reportPosFilter')?.value || 'all' });
        const from = document.getElementById('reportDateFrom')?.value;
        const to = document.getElementById('reportDateTo')?.value;
        if (from) params.set('dateFrom', from);
        if (to) params.set('dateTo', to);
        const res = await fetch(`/api/posapi/reports?${params.toString()}`, { cache: 'no-store' });
        if (!res.ok) return;
        const data = await res.json();
        const summary = data.summary || {};
        document.getElementById('repTotalRevenue').innerText = `${Number(summary.totalRevenue || 0).toLocaleString()} ريال`;
        document.getElementById('repTotalCount').innerText = `${summary.totalTransactions || 0} عملية`;
        document.getElementById('repBreakdown').innerText = `${summary.newAccountsCount || 0} جديد | ${summary.rechargeCount || 0} شحن`;
        const body = document.getElementById('dailyReportsBody');
        const days = data.dailySales || [];
        body.innerHTML = days.length ? days.map(day => `<tr class="hover:bg-slate-50 border-b"><td class="py-3 px-4 font-mono font-bold text-indigo-700">${safe(day.date)}</td><td class="py-3 px-4 font-bold">${day.count} عمليات</td><td class="py-3 px-4 font-mono font-bold text-blue-800">${Number(day.revenue || 0).toLocaleString()} ريال</td><td class="py-3 px-4 font-mono text-emerald-600">${Number(day.mb || 0).toLocaleString()} ميجا</td></tr>`).join('') : '<tr><td colspan="4" class="text-center py-4 text-slate-400">لا توجد بيانات مطابقة للفلترة المحددة</td></tr>';
    } catch (err) {
        console.error('خطأ في جلب التقارير:', err);
    } finally {
        reportRequestInProgress = false;
    }
}

async function toggleTerminal(id) {
    try {
        const res = await fetch(`/api/posapi/toggle/${id}`, { method: 'POST' });
        if (res.ok) loadAdminData();
        else alert('تعذر تغيير حالة نقطة البيع.');
    } catch (err) { console.error('خطأ في تغيير حالة النقطة:', err); }
}

async function deleteTerminal(id, code) {
    if (!confirm(`هل أنت متأكد من حذف نقطة البيع ${code} نهائياً؟ لا يمكن التراجع عن هذا الإجراء.`)) return;
    try {
        const res = await fetch(`/api/posapi/delete/${id}`, { method: 'DELETE' });
        if (res.ok) {
            await loadAdminData();
            alert('تم حذف نقطة البيع غير النشطة بنجاح.');
        } else {
            const error = await res.json().catch(() => ({}));
            alert(error.message || 'تعذر حذف نقطة البيع.');
        }
    } catch (err) {
        console.error('خطأ في حذف نقطة البيع:', err);
        alert('تعذر الاتصال بالخادم لحذف نقطة البيع.');
    }
}

function safe(value) { return String(value ?? '').replace(/[&<>'"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', "'": '&#39;', '"': '&quot;' }[c])); }
function safeAttr(value) { return safe(value).replace(/`/g, '&#96;'); }

async function loadBankDeposits() {
    try {
        const status = document.getElementById('depositStatusFilter')?.value || 'all';
        const res = await fetch(`/api/posapi/bank-deposits?status=${encodeURIComponent(status)}`, { cache: 'no-store' });
        if (!res.ok) return;
        const deposits = await res.json();
        const body = document.getElementById('bankDepositsBody');
        if (!body) return;
        const counts = { Processed: 0, Pending: 0, Failed: 0 };
        deposits.forEach(d => { if (counts[d.status] !== undefined) counts[d.status]++; });
        document.getElementById('depTotal').innerText = deposits.length;
        document.getElementById('depProcessed').innerText = counts.Processed;
        document.getElementById('depPending').innerText = counts.Pending;
        document.getElementById('depFailed').innerText = counts.Failed;
        document.getElementById('depAmount').innerText = `${deposits.reduce((sum, d) => sum + Number(d.amount || 0), 0).toLocaleString()} ريال`;
        body.innerHTML = deposits.length ? deposits.map(d => `<tr class="hover:bg-slate-50">
            <td class="py-3 px-3 font-mono font-bold" dir="ltr">${safe(d.reference)}</td>
            <td class="py-3 px-3 font-bold text-blue-700">${Number(d.amount || 0).toLocaleString()} ريال</td>
            <td class="py-3 px-3 max-w-xs truncate" title="${safe(d.notes)}">${safe(d.notes)}</td>
            <td class="py-3 px-3 font-mono text-indigo-600">${safe(d.matchedIdentifier || '—')}</td>
            <td class="py-3 px-3"><span class="px-2 py-1 rounded-full text-xs font-bold ${depositStatusClass(d.status)}">${depositStatusText(d.status)}</span></td>
            <td class="py-3 px-3 text-xs text-slate-500">${new Date(d.receivedAt).toLocaleString('ar-YE')}</td>
        </tr>`).join('') : '<tr><td colspan="6" class="text-center py-6 text-slate-400">لا توجد إيداعات مسجلة</td></tr>';
    } catch (err) { console.error('خطأ في جلب الإيداعات البنكية:', err); }
}

function depositStatusText(status) {    
    return { Processed: 'تم الشحن', Pending: 'قيد المعالجة', Unmatched: 'غير مرتبط', Failed: 'فشل', Simulated: 'محاكاة' }[status] || status;
}
function depositStatusClass(status) {
    return { Processed: 'bg-emerald-100 text-emerald-800', Pending: 'bg-amber-100 text-amber-800', Unmatched: 'bg-slate-100 text-slate-700', Failed: 'bg-red-100 text-red-800', Simulated: 'bg-blue-100 text-blue-800' }[status] || 'bg-slate-100 text-slate-700';
}
