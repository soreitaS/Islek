import { whatsappTextUrl, canShareFile } from './whatsapp.js';
import { api, ApiError } from './api.js';
import { icon } from './icons.js';
import { BarcodeCamera } from './barcode-camera.js';
import { escape, renderAuth, renderChooser, renderShell, renderResults, renderModal, renderBootError, isOwner, receiptRow, money } from './views.js';

const root = document.querySelector('#app');
const modal = document.querySelector('#modal');
const state = {
  user: null, tenants: [], tenant: null, products: [], stockAlerts: null, receivables: null, accounts: null, expenses: null, parties: [], members: [], receipts: [], supplierBalances: [], sales: [], customerBalances: [],
  page: route(), search: '', filter: 'all', menuOpen: false,
  authMode: 'login', authEmail: '', authNotice: '', chooserError: '', dataStatus: 'loading', dataError: '', loadEpoch: 0, modalItem: null
};
const pageTitles = { overview: 'Genel bakış', products: 'Ürünler', parties: 'Cariler', receipts: 'Mal girişleri', sales: 'Satışlar', accounts: 'Kasa ve banka', expenses: 'Giderler', members: 'Ekip' };

function route() { const page = location.hash.slice(1); return ['overview', 'products', 'parties', 'receipts', 'sales', 'accounts', 'expenses', 'members'].includes(page) ? page : 'overview'; }
function rememberTenant(id) { try { sessionStorage.setItem(`islek.tenant.${state.user.userId}`, id); } catch { /* Tercih saklama zorunlu değil. */ } }
function preferredTenant() { try { return sessionStorage.getItem(`islek.tenant.${state.user.userId}`); } catch { return null; } }
function forgetTenant() { try { if (state.user) sessionStorage.removeItem(`islek.tenant.${state.user.userId}`); } catch { /* Depolama kapalı olabilir. */ } }

function render() {
  if (!state.user) { root.innerHTML = renderAuth(state); document.title = 'İşlek — İşinin yanında.'; return; }
  if (!state.tenant) { root.innerHTML = renderChooser(state); document.title = 'İşletmelerim · İşlek'; return; }
  if (['members', 'receipts', 'sales', 'accounts', 'expenses'].includes(state.page) && !isOwner(state)) state.page = 'overview';
  state.pendingReminder = pendingReceipt('reminder');
  state.pendingSaleShare = pendingReceipt('sale-share');
  state.pendingSaleDueDate = pendingReceipt('sale-due-date');
  state.pendingCardImport = pendingCardImport(state.page);
  state.pendingSupplierRefund = pendingReceipt('supplier-refund');
  state.pendingPurchaseReturn = pendingReceipt('purchase-return');
  state.pendingPayment = pendingReceipt('payment');
  root.innerHTML = renderShell(state);
  document.title = `${pageTitles[state.page]} · İşlek`;
}

function clearSession() {
  stopSaleBarcode();
  forgetTenant();
  state.loadEpoch++;
  Object.assign(state, { user: null, tenants: [], tenant: null, products: [], stockAlerts: null, receivables: null, accounts: null, expenses: null, parties: [], members: [], receipts: [], supplierBalances: [], sales: [], customerBalances: [], menuOpen: false,
    search: '', filter: 'all', authMode: 'login', authNotice: '', chooserError: '', modalItem: null });
  closeModal(true);
}

async function boot() {
  const epoch = ++state.loadEpoch;
  try {
    const user = await api.me();
    if (epoch !== state.loadEpoch) return;
    state.user = user;
    state.tenants = await api.tenants();
    if (epoch !== state.loadEpoch) return;
    const preferred = state.tenants.find(tenant => tenant.tenantId === preferredTenant());
    if (preferred || state.tenants.length === 1) await enterTenant(preferred || state.tenants[0]);
    else render();
  } catch (error) {
    if (epoch !== state.loadEpoch) return;
    if (error instanceof ApiError && error.status === 401) { clearSession(); render(); }
    else root.innerHTML = renderBootError(error instanceof ApiError ? error.message : 'Çalışma alanı açılamadı. Lütfen tekrar deneyin.');
  }
}

async function enterTenant(tenant) {
  state.tenant = tenant;
  state.expenses = null;
  state.menuOpen = false;
  state.search = '';
  state.filter = 'all';
  rememberTenant(tenant.tenantId);
  await refreshData();
}

async function refreshData() {
  stopSaleBarcode();
  if (!state.tenant) return;
  const epoch = ++state.loadEpoch;
  const tenantId = state.tenant.tenantId;
  const owner = isOwner(state);
  const expenseFilters = state.expenses?.filters || defaultExpenseFilters();
  state.dataStatus = 'loading';
  state.dataError = '';
  state.products = []; state.stockAlerts = null; state.receivables = null; state.accounts = null; state.expenses = null; state.parties = []; state.members = []; state.receipts = []; state.supplierBalances = []; state.sales = []; state.customerBalances = [];
  render();
  try {
    const [products, parties, members, receipts, supplierBalances, sales, customerBalances, stockAlerts, accounts, expenseResult, receivables] = await Promise.all([
      api.products(tenantId), api.parties(tenantId), owner ? api.members(tenantId) : Promise.resolve([]),
      owner ? api.receipts(tenantId) : Promise.resolve([]), owner ? api.supplierBalances(tenantId) : Promise.resolve([]),
      owner ? api.sales(tenantId) : Promise.resolve([]), owner ? api.customerBalances(tenantId) : Promise.resolve([]), api.stockAlerts(tenantId, { limit: 5 }), owner ? api.accounts(tenantId) : Promise.resolve(null), owner ? api.businessExpenses(tenantId, expenseFilters) : Promise.resolve(null), owner ? api.saleReceivables(tenantId, { limit: 5 }) : Promise.resolve(null)
    ]);
    if (epoch !== state.loadEpoch || state.tenant?.tenantId !== tenantId) return;
    Object.assign(state, { products, parties, members, receipts, supplierBalances, sales, customerBalances, stockAlerts, receivables, accounts, expenses: owner ? { filters: expenseFilters, status: 'ready', result: expenseResult } : null, dataStatus: 'ready' });
    render();
  } catch (error) {
    if (epoch !== state.loadEpoch) return;
    if (await accessError(error)) return;
    state.dataStatus = 'error';
    state.dataError = error instanceof ApiError ? error.message : 'Kartlar yüklenemedi. Lütfen tekrar deneyin.';
    render();
  }
}

async function accessError(error) {
  if (!(error instanceof ApiError)) return false;
  if (error.status === 401) {
    clearSession(); render(); toast('Oturumun sona erdi. Yeniden giriş yapabilirsin.', true); return true;
  }
  if (error.status === 403) {
    const previousTenant = state.tenant?.tenantId;
    state.loadEpoch++;
    closeModal(true);
    state.tenant = null; state.products = []; state.stockAlerts = null; state.receivables = null; state.accounts = null; state.expenses = null; state.parties = []; state.members = []; state.receipts = []; state.supplierBalances = []; state.sales = []; state.customerBalances = [];
    try { state.tenants = await api.tenants(); }
    catch (nextError) {
      if (nextError instanceof ApiError && nextError.status === 401) { clearSession(); render(); return true; }
      state.tenants = []; state.chooserError = 'İşletmeler yenilenemedi. Yeniden deneyebilirsin.';
    }
    const updated = state.tenants.find(tenant => tenant.tenantId === previousTenant);
    // Rol değişmişse yeni izinleri uygula; iptal edilmiş üyeliği yeniden açma.
    if (updated && updated.role === 'Employee') await enterTenant(updated);
    else render();
    toast('İşletme erişimin veya yetkin değişmiş. Güncel erişimlerin yüklendi.', true);
    return true;
  }
  return false;
}

function go(page, push = true) {
  stopSaleBarcode();
  if (!pageTitles[page] || (['members', 'receipts', 'sales', 'accounts', 'expenses'].includes(page) && !isOwner(state))) page = 'overview';
  Object.assign(state, { page, search: '', filter: 'all', menuOpen: false });
  if (push && location.hash !== `#${page}`) history.pushState(null, '', `#${page}`);
  render();
  document.querySelector('#main-content')?.scrollIntoView({ block: 'start' });
}

function openModal(kind, item = null) {
  if (!state.user || modal.dataset.busy === 'true') return;
  if (modal.open) closeModal();
  state.modalItem = item;
  modal.dataset.kind = kind;
  modal.classList.toggle('product-modal', ['product-details', 'product-edit', 'product-status', 'product-changes'].includes(kind));
  modal.classList.toggle('party-modal', ['party', 'party-details', 'party-contact'].includes(kind));
  modal.classList.toggle('receivables-modal', kind === 'receivables');
  modal.classList.toggle('reminder-modal', kind === 'sale-reminder');
  modal.classList.toggle('statement-modal', ['statement', 'stock-movements', 'stock-alerts', 'sales-report', 'profitability', 'pos-commissions', 'sale-shares', 'card-import', 'receivables'].includes(kind));
  modal.classList.toggle('receipt-modal', ['receipt', 'receipt-details', 'sale', 'sale-details', 'return', 'purchase-return'].includes(kind));
  modal.innerHTML = renderModal(kind, state, item);
  if (['receipt', 'sale', 'payment', 'return', 'refund', 'supplier-payment', 'purchase-return', 'supplier-refund', 'stock-count', 'account', 'transfer', 'expense'].includes(kind)) {
    const pending = pendingReceipt(kind);
    if (pending) modal.innerHTML = `<header class="modal-header"><div><h2 id="modal-title">${kind === 'expense' ? 'Gider' : kind === 'transfer' ? 'Transfer' : kind === 'account' ? 'Hesap açılışı' : kind === 'stock-count' ? 'Stok sayımı' : kind === 'supplier-refund' ? 'Tedarikçiden para iadesi' : kind === 'purchase-return' ? 'Alış iadesi' : kind === 'supplier-payment' ? 'Tedarikçi ödemesi' : kind === 'refund' ? 'Para iadesi' : kind === 'return' ? 'İade' : kind === 'payment' ? 'Tahsilat' : kind === 'sale' ? 'Satış' : 'Mal girişi'} sonucunu kontrol et</h2><p>Önceki isteğin sonucu henüz doğrulanmadı.</p></div></header><form data-form="${kind}"><div class="modal-body"><div class="form-error" role="alert"></div><p>Aynı işlemi güvenle tekrar göndererek sonucunu alabilirsin. İşlem ikinci kez kaydedilmez.</p><p>${kind === 'expense' ? `${escape(pending.accountCode)} · ${money(pending.payload.amount)} · ${escape(pending.payload.description)}` : kind === 'transfer' ? `${escape(pending.sourceCode)} → ${escape(pending.targetCode)} · ${money(pending.payload.amount)} · Komisyon: ${money(pending.payload.commissionAmount || 0)}` : kind === 'account' ? `${escape(pending.payload.code)} · ${money(pending.payload.openingBalance)}` : kind === 'stock-count' ? `${escape(pending.productName)} · Sayılan: ${escape(pending.payload.countedQuantity)}` : ['supplier-payment', 'supplier-refund'].includes(kind) ? `${escape(pending.receiptNumber)} · ${money(pending.payload.amount)}` : ['payment', 'refund'].includes(kind) ? `${escape(pending.saleNumber)} · ${money(pending.payload.amount)}` : `${escape(pending.payload.lines.length)} ürün satırı`} · ${escape(kind === 'account' ? pending.payload.openingDate : pending.payload.operationDate)}${kind === 'sale' ? ` · Vade: ${escape(pending.payload.dueDate || 'Belirtilmedi')}` : ''}</p></div><footer class="modal-footer"><button class="button secondary" type="button" data-action="close-modal">Kapat</button><button class="button" type="submit">Kaydı kontrol et / tekrar dene</button></footer></form>`;
  }
  modal.showModal();
}
function closeModal(force = false) {
  if (!force && modal.dataset.busy === 'true') return;
  stopSaleBarcode();
  clearSaleFile();
  if (modal.open) modal.close();
  modal.innerHTML = '';
  modal.dataset.busy = 'false';
  state.modalItem = null;
}
modal.addEventListener('cancel', event => { if (modal.dataset.busy === 'true') event.preventDefault(); else stopSaleBarcode(); });
modal.addEventListener('close', () => { if (!modal.open) clearSaleFile(); if (!modal.open) stopSaleBarcode(); if (!modal.open && modal.dataset.busy !== 'true') state.modalItem = null; });
modal.addEventListener('click', event => {
  if (event.target !== modal) return;
  const rect = modal.getBoundingClientRect();
  if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) closeModal();
});

function toast(message, error = false) {
  const node = document.createElement('div');
  node.className = `toast${error ? ' error' : ''}`;
  node.innerHTML = `${icon(error ? 'alert' : 'check')}<span>${escape(message)}</span><button type="button" aria-label="Bildirimi kapat">${icon('close')}</button>`;
  node.querySelector('button').addEventListener('click', () => node.remove());
  const region = document.querySelector('#toasts');
  while (region.children.length >= 2) region.firstElementChild.remove();
  region.append(node);
  setTimeout(() => node.remove(), error ? 7000 : 4500);
}

async function refreshTenants() {
  state.loadEpoch++;
  state.tenant = null; state.products = []; state.stockAlerts = null; state.receivables = null; state.accounts = null; state.expenses = null; state.parties = []; state.members = []; state.receipts = []; state.supplierBalances = []; state.sales = []; state.customerBalances = []; state.menuOpen = false;
  closeModal(true);
  try {
    state.tenants = await api.tenants();
    state.chooserError = '';
  } catch (error) {
    if (await accessError(error)) return;
    state.chooserError = error instanceof ApiError ? error.message : 'İşletmeler yüklenemedi.';
  }
  render();
}

async function logout(button) {
  button.disabled = true;
  try { await api.logout(); clearSession(); render(); toast('Oturumların kapatıldı. Görüşmek üzere!'); }
  catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Çıkış yapılamadı.', true); }
  finally { button.disabled = false; }
}

async function copyCode(button) {
  try {
    await navigator.clipboard.writeText(state.user.userId);
    button.innerHTML = `${icon('check')}Kopyalandı`;
    setTimeout(() => { if (button.isConnected) button.innerHTML = `${icon('copy')}Kodu kopyala`; }, 2500);
  } catch {
    const code = modal.querySelector('code');
    if (code) { const range = document.createRange(); range.selectNodeContents(code); const selection = window.getSelection(); selection.removeAllRanges(); selection.addRange(range); }
    button.textContent = 'Kod seçildi; kopyalayabilirsin';
  }
}

document.addEventListener('click', async event => {
  const button = event.target.closest('[data-action]');
  if (!button || button.disabled) return;
  const action = button.dataset.action;
  if (action === 'auth-mode') {
    state.authEmail = document.querySelector('#email')?.value || state.authEmail;
    state.authMode = button.dataset.mode; state.authNotice = ''; render();
  } else if (action === 'reveal-password') {
    const input = button.parentElement.querySelector('input');
    const reveal = input.type === 'password'; input.type = reveal ? 'text' : 'password';
    button.setAttribute('aria-label', reveal ? 'Parolayı gizle' : 'Parolayı göster'); button.setAttribute('aria-pressed', String(reveal));
  } else if (action === 'retry-boot') { button.disabled = true; await boot(); }
  else if (action === 'logout') await logout(button);
  else if (action === 'choose-tenant') { const tenant = state.tenants.find(item => item.tenantId === button.dataset.id); if (tenant) await enterTenant(tenant); }
  else if (action === 'switch-tenant' || action === 'refresh-tenants') { button.disabled = true; await refreshTenants(); }
  else if (action === 'nav') go(button.dataset.page);
  else if (action === 'go-products') go('products');
  else if (action === 'toggle-menu') { state.menuOpen = !state.menuOpen; render(); }
  else if (action === 'close-menu') { state.menuOpen = false; render(); }
  else if (action === 'filter') {
    state.filter = button.dataset.filter;
    document.querySelectorAll('[data-filter]').forEach(item => { const active = item.dataset.filter === state.filter; item.classList.toggle('active', active); item.setAttribute('aria-pressed', String(active)); });
    updateResults();
  } else if (action === 'refresh-data') await refreshData();
  else if (action === 'close-modal') closeModal();
  else if (action === 'profile') openModal('profile');
  else if (action === 'copy-user-code') await copyCode(button);
  else if (action === 'new-tenant') openModal('tenant');
  else if (isOwner(state) && action === 'new-expense') await showExpenseForm();
  else if (isOwner(state) && action === 'expense-details') await showExpenseDetails(button.dataset.id);
  else if (isOwner(state) && action === 'expenses-clear') await loadExpenses({ from: '', to: '', category: '' });
  else if (isOwner(state) && action === 'expenses-retry') await loadExpenses(state.expenses.filters);
  else if (isOwner(state) && (action === 'expenses-prev' || action === 'expenses-next')) {
    const item = state.expenses;
    await loadExpenses({ ...item.filters, offset: Math.max(0, item.result.offset + (action === 'expenses-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (isOwner(state) && action === 'pos-commissions') await showPosCommissions();
  else if (isOwner(state) && action === 'commissions-clear') await showPosCommissions({ from: '', to: '' });
  else if (isOwner(state) && action === 'commissions-retry') await showPosCommissions(state.modalItem.filters);
  else if (isOwner(state) && (action === 'commissions-prev' || action === 'commissions-next')) {
    const item = state.modalItem;
    await showPosCommissions({ ...item.filters, offset: Math.max(0, item.result.offset + (action === 'commissions-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (isOwner(state) && action === 'new-transfer') await showTransferForm();
  else if (isOwner(state) && action === 'transfer-details') await showTransferDetails(button.dataset.id);
  else if (isOwner(state) && action === 'create-payment-account') { closeModal(); go('accounts'); openModal('account'); }
  else if (isOwner(state) && (action === 'account-movements-prev' || action === 'account-movements-next')) {
    const item = state.modalItem;
    await showAccount(item.account.id, Math.max(0, item.offset + (action === 'account-movements-next' ? item.limit : -item.limit)));
  }
  else if (isOwner(state) && action === 'new-account') openModal('account');
  else if (isOwner(state) && action === 'account-details') await showAccount(button.dataset.id);
  else if (isOwner(state) && (action === 'accounts-prev' || action === 'accounts-next')) await loadAccounts(Math.max(0, state.accounts.offset + (action === 'accounts-next' ? state.accounts.limit : -state.accounts.limit)));
  else if (isOwner(state) && action === 'new-purchase-return') await showPurchaseReturnForm();
  else if (isOwner(state) && action === 'profitability') await showProfitability();
  else if (isOwner(state) && action === 'profitability-clear') await showProfitability({ from: '', to: '' });
  else if (isOwner(state) && action === 'profitability-retry') await showProfitability(state.modalItem.filters);
  else if (isOwner(state) && action === 'sales-report') await showSalesReport();
  else if (isOwner(state) && action === 'report-clear') await showSalesReport({ from: '', to: '' });
  else if (isOwner(state) && action === 'report-retry') await showSalesReport(state.modalItem.filters);
  else if (isOwner(state) && (action === 'report-prev' || action === 'report-next')) {
    const item = state.modalItem;
    await showSalesReport({ ...item.filters, offset: Math.max(0, item.result.offset + (action === 'report-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (action === 'stock-alerts') await showStockAlerts({ filter: button.dataset.filter || 'All' });
  else if (action === 'alerts-retry') await showStockAlerts(state.modalItem.filters);
  else if (action === 'alerts-prev' || action === 'alerts-next') {
    const item = state.modalItem;
    await showStockAlerts({ ...item.filters, offset: Math.max(0, item.result.offset + (action === 'alerts-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (action === 'alert-product-details') await showProductDetails(button.dataset.id);
  else if (isOwner(state) && action === 'stock-threshold') await showStockThreshold(state.modalItem.id);
  else if (isOwner(state) && ['product-edit', 'product-status'].includes(action)) {
    const tenantId = state.tenant.tenantId; const id = state.modalItem.id;
    try { const product = await api.product(tenantId, id); if (state.tenant?.tenantId === tenantId) openModal(action, product); }
    catch (error) { if (!(await accessError(error))) toast(error.message, true); }
  }
  else if (isOwner(state) && action.startsWith('product-changes')) {
    const item = state.modalItem; const product = item.product || item;
    const offset = action.endsWith('-next') ? item.page.offset + 25 : action.endsWith('-prev') ? Math.max(0, item.page.offset - 25) : 0;
    const tenantId = state.tenant.tenantId;
    try { const page = await api.productChanges(tenantId, product.id, offset); if (state.tenant?.tenantId === tenantId) openModal('product-changes', { product, page }); }
    catch (error) { if (!(await accessError(error))) toast(error.message, true); }
  }
  else if (isOwner(state) && action === 'product-barcode') openModal('product-barcode', state.modalItem);
  else if (isOwner(state) && action === 'new-stock-count') await showStockCount(state.modalItem.product?.id || state.modalItem.id);
  else if (isOwner(state) && action === 'product-stock') await showStockMovements(state.modalItem.id);
  else if (isOwner(state) && action === 'stock-clear') await showStockMovements(state.modalItem.product.id);
  else if (isOwner(state) && action === 'stock-retry') await showStockMovements(state.modalItem.product.id, state.modalItem.filters);
  else if (isOwner(state) && (action === 'stock-prev' || action === 'stock-next')) {
    const item = state.modalItem;
    await showStockMovements(item.product.id, { ...item.filters, offset: Math.max(0, item.result.offset + (action === 'stock-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (isOwner(state) && action === 'party-contact') await showPartyContact(state.modalItem.id);
  else if (isOwner(state) && action === 'party-statement') await showStatement(state.modalItem.id);
  else if (isOwner(state) && action === 'statement-clear') await showStatement(state.modalItem.party.id);
  else if (isOwner(state) && action === 'statement-retry') await showStatement(state.modalItem.party.id, state.modalItem.filters);
  else if (isOwner(state) && (action === 'statement-prev' || action === 'statement-next')) {
    const item = state.modalItem;
    await showStatement(item.party.id, { ...item.filters, offset: Math.max(0, item.result.offset + (action === 'statement-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (isOwner(state) && action === 'new-sale') openModal('sale');
  else if (isOwner(state) && action === 'sale-file-share') showSaleFileShare();
  else if (isOwner(state) && action === 'prepare-sale-file') await prepareSaleFile(button.dataset.format);
  else if (isOwner(state) && action === 'share-sale-file') await shareSaleFile();
  else if (isOwner(state) && action === 'file-whatsapp') window.open(whatsappTextUrl(state.modalItem.caption || 'Satış özeti', state.modalItem.phone), '_blank', 'noopener,noreferrer');
  else if (isOwner(state) && action === 'sale-reminder') await showSaleReminder(button.dataset.id);
  else if (isOwner(state) && action === 'reminder-retry') await showSaleReminder(state.modalItem.id);
  else if (isOwner(state) && action === 'copy-reminder') await copyReminder();
  else if (isOwner(state) && action === 'open-reminder-whatsapp') openReminderWhatsApp();
  else if (isOwner(state) && action === 'receivables') await showReceivables({ filter: button.dataset.filter || 'All' });
  else if (isOwner(state) && action === 'receivables-retry') await showReceivables(state.modalItem.filters);
  else if (isOwner(state) && ['receivables-prev', 'receivables-next'].includes(action)) {
    const item = state.modalItem; await showReceivables({ ...item.filters, offset: Math.max(0, item.result.offset + (action === 'receivables-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (isOwner(state) && action === 'receivable-sale') await showSaleDetails(button.dataset.id, button);
  else if (isOwner(state) && action === 'barcode-find') await addSaleBarcode();
  else if (isOwner(state) && action === 'barcode-camera') await startSaleCamera();
  else if (isOwner(state) && action === 'barcode-stop') { barcodeCamera.stop(); barcodeStatus('Kamera kapatıldı. Barkodu elle girebilirsiniz.'); }
  else if (isOwner(state) && action === 'sale-due-date') await showSaleDueDate(button.dataset.id || state.modalItem?.id);
  else if (isOwner(state) && action === 'sale-details') await showSaleDetails(button.dataset.id, button);
  else if (isOwner(state) && action === 'sale-shares') await showSaleShares(state.modalItem?.id || pendingReceipt('sale-share')?.saleId);
  else if (isOwner(state) && action === 'sale-shares-retry') await showSaleShares(state.modalItem.id);
  else if (isOwner(state) && action === 'revoke-sale-share') await revokeSaleShare(button.dataset.id);
  else if (isOwner(state) && action === 'copy-sale-share') await copySaleShare(button);
  else if (isOwner(state) && action === 'new-refund') await showMoneyForm('refund');
  else if (isOwner(state) && action === 'new-return') openModal('return', state.modalItem);
  else if (isOwner(state) && action === 'new-payment') await showMoneyForm('payment');
  else if (isOwner(state) && action === 'new-receipt') openModal('receipt');
  else if (isOwner(state) && action === 'receipt-details') await showReceiptDetails(button.dataset.id, button);
  else if (isOwner(state) && action === 'new-supplier-refund') await showSupplierRefundForm();
  else if (isOwner(state) && action === 'new-supplier-payment') await showMoneyForm('supplier-payment');
  else if (isOwner(state) && action === 'add-receipt-line') {
    const region = modal.querySelector('#receipt-lines');
    if (region && region.children.length < 100) region.insertAdjacentHTML('beforeend', receiptRow(state, ++receiptRowIndex, modal.dataset.kind === 'sale'));
  }
  else if (isOwner(state) && action === 'remove-receipt-line') {
    if (modal.querySelectorAll('[data-receipt-line]').length > 1) { button.closest('[data-receipt-line]').remove(); previewReceipt(); }
  }
  else if (isOwner(state) && action === 'card-export') await exportCards(button);
  else if (isOwner(state) && action === 'card-import') openModal('card-import', { kind: state.page, pending: pendingCardImport(state.page) });
  else if (isOwner(state) && action === 'new-product') openModal('product');
  else if (isOwner(state) && action === 'new-party') openModal('party');
  else if (isOwner(state) && action === 'new-member') openModal('member');
  else if (action === 'product-details') await showProductDetails(button.dataset.id);
  else if (action === 'party-details') { const item = state.parties.find(item => item.id === button.dataset.id); if (item) openModal('party-details', item); }
  else if (isOwner(state) && action === 'remove-member') { const item = state.members.find(item => item.id === button.dataset.id); if (item) openModal('remove-member', item); }
  else if (isOwner(state) && action === 'reactivate-member') {
    const member = state.members.find(item => item.id === button.dataset.id);
    if (!member) return;
    const tenantId = state.tenant.tenantId;
    button.disabled = true;
    try { await api.addEmployee(tenantId, member.userId); toast('Çalışanın erişimi yeniden açıldı.'); await refreshData(); }
    catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Erişim açılamadı.', true); }
    finally { button.disabled = false; }
  }
});


function defaultExpenseFilters() {
  const now = new Date(); const today = new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
  return { from: `${today.slice(0, 7)}-01`, to: today, category: '', offset: 0 };
}
let expenseListEpoch = 0;
async function loadExpenses(filters) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const token = ++expenseListEpoch; const epoch = state.loadEpoch;
  const selected = { from: filters.from || '', to: filters.to || '', category: filters.category || '', offset: filters.offset || 0 };
  state.expenses = { filters: selected, status: 'loading', result: null }; render();
  const current = () => token === expenseListEpoch && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId;
  try {
    const result = await api.businessExpenses(tenantId, selected); if (!current()) return;
    state.expenses = { filters: selected, status: 'ready', result };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.expenses = { filters: selected, status: 'error', result: null, error: error.message };
  }
  if (current()) render();
}
let expenseFormEpoch = 0;
async function showExpenseForm() {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const token = ++expenseFormEpoch; const epoch = state.loadEpoch;
  if (pendingReceipt('expense')) { openModal('expense'); return; }
  try {
    const accounts = []; let offset = 0;
    while (true) {
      const page = await api.accounts(tenantId, offset); accounts.push(...page.entries.filter(x => x.kind !== 'Pos'));
      if (!page.hasMore) break; offset += page.limit;
    }
    if (token === expenseFormEpoch && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId && state.page === 'expenses' && !modal.open && isOwner(state))
      openModal('expense', { availableAccounts: accounts });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
async function showExpenseDetails(id) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  try {
    const item = await api.businessExpense(tenantId, id);
    if (state.tenant?.tenantId === tenantId && isOwner(state)) openModal('expense-details', item);
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
let commissionsEpoch = 0;
async function showPosCommissions(filters = null) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const token = ++commissionsEpoch;
  const now = new Date(); const today = new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
  const selected = filters ? { from: filters.from || '', to: filters.to || '', offset: filters.offset || 0 } : { from: `${today.slice(0, 7)}-01`, to: today, offset: 0 };
  openModal('pos-commissions', { filters: selected, status: 'loading', result: null });
  const current = () => token === commissionsEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'pos-commissions';
  try {
    const result = await api.posCommissions(tenantId, selected); if (!current()) return;
    state.modalItem = { filters: selected, status: 'ready', result };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { filters: selected, status: 'error', result: null, error: error.message };
  }
  if (current()) modal.innerHTML = renderModal('pos-commissions', state, state.modalItem);
}
let transferFormEpoch = 0;
async function showTransferForm() {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const token = ++transferFormEpoch; const loadEpoch = state.loadEpoch;
  if (pendingReceipt('transfer')) { openModal('transfer'); return; }
  try {
    const accounts = []; let offset = 0;
    while (true) {
      const page = await api.accounts(tenantId, offset); accounts.push(...page.entries);
      if (!page.hasMore) break; offset += page.limit;
    }
    if (token === transferFormEpoch && loadEpoch === state.loadEpoch && state.tenant?.tenantId === tenantId && isOwner(state) && state.page === 'accounts' && !modal.open)
      openModal('transfer', { availableAccounts: accounts });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
async function showTransferDetails(id) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  try {
    const item = await api.transfer(tenantId, id);
    if (state.tenant?.tenantId === tenantId && isOwner(state)) openModal('transfer-details', item);
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
function updateTransferAccounts(form) {
  const source = form.elements.sourceAccountId.value;
  const target = form.elements.targetAccountId;
  for (const option of target.options) option.disabled = !!source && option.value === source;
  if (target.value === source) target.value = '';
  const accounts = state.modalItem?.availableAccounts || [];
  const dates = accounts.filter(x => [source, target.value].includes(x.id)).map(x => x.openingDate);
  form.elements.operationDate.min = dates.sort().at(-1) || '2000-01-01';
  const commission = form.elements.commissionAmount;
  const allowed = accounts.find(x => x.id === source)?.kind === 'Pos' && accounts.find(x => x.id === target.value)?.kind === 'Bank';
  commission.closest('[data-transfer-commission]').hidden = !allowed; commission.disabled = !allowed;
  if (!allowed) { commission.value = '0'; commission.setCustomValidity(''); }
  previewTransfer(form);
}
function previewTransfer(form) {
  const amount = Number(form.elements.amount.value.trim().replace(',', '.'));
  const commission = Number(form.elements.commissionAmount.value.trim().replace(',', '.') || '0');
  const preview = form.querySelector('#transfer-preview'); if (!preview) return;
  preview.textContent = Number.isFinite(amount) && Number.isFinite(commission) && amount > 0 && commission >= 0 && commission < amount
    ? `Kaynak çıkışı: ${money(amount)} · Komisyon gideri: ${money(commission)} · Hedefe net giriş: ${money(Math.round((amount - commission) * 100) / 100)}`
    : 'Geçerli transfer ve komisyon tutarları girin.';
}
async function showMoneyForm(kind) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const item = state.modalItem; if (!item) return;
  if (pendingReceipt(kind)) { openModal(kind, item); return; }
  const origin = modal.dataset.kind;
  const button = modal.querySelector(`[data-action="${kind === 'refund' ? 'new-refund' : kind === 'payment' ? 'new-payment' : 'new-supplier-payment'}"]`);
  if (button) button.disabled = true;
  try {
    const accounts = []; let offset = 0;
    while (true) {
      const page = await api.accounts(tenantId, offset); accounts.push(...page.entries);
      if (!page.hasMore) break; offset += page.limit;
    }
    if (state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === origin && state.modalItem === item)
      openModal(kind, { ...item, availableAccounts: accounts });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
  finally { if (button) button.disabled = false; }
}
function updatePaymentAccounts(form) {
  const select = form.elements.accountId; if (!select) return;
  const method = form.elements.method.value;
  const kind = method === 'Cash' ? 'Cash' : method === 'Bank' || form.dataset.form === 'supplier-payment' ? 'Bank' : 'Pos';
  const selected = select.value;
  const accounts = (state.modalItem.availableAccounts || []).filter(x => x.kind === kind);
  select.innerHTML = '<option value="">Hesap seçin</option>' + accounts.map(x => `<option value="${escape(x.id)}">${escape(x.code)} · ${escape(x.name)} (${escape(money(x.balance))})</option>`).join('');
  if (accounts.some(x => x.id === selected)) select.value = selected;
}
let accountsEpoch = 0;
async function loadAccounts(offset) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const epoch = ++accountsEpoch; const loadEpoch = state.loadEpoch;
  document.querySelectorAll('[data-action^="accounts-"]').forEach(x => { x.disabled = true; });
  try {
    const accounts = await api.accounts(tenantId, offset);
    if (epoch === accountsEpoch && loadEpoch === state.loadEpoch && state.tenant?.tenantId === tenantId) { state.accounts = accounts; render(); }
  } catch (error) { if (!(await accessError(error))) { toast(error.message, true); render(); } }
}
async function showAccount(accountId, offset = 0) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  try {
    const item = await api.account(tenantId, accountId, offset);
    if (state.tenant?.tenantId === tenantId) openModal('account-details', item);
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
let profitabilityEpoch = 0;
async function showProfitability(filters = null) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const token = ++profitabilityEpoch;
  const defaults = defaultExpenseFilters();
  const selected = filters ? { from: filters.from || '', to: filters.to || '' } : { from: defaults.from, to: defaults.to };
  openModal('profitability', { filters: selected, status: 'loading', result: null });
  const current = () => token === profitabilityEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'profitability';
  try {
    const result = await api.profitability(tenantId, selected); if (!current()) return;
    state.modalItem = { filters: selected, status: 'ready', result };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { filters: selected, status: 'error', result: null, error: error.message };
  }
  if (current()) modal.innerHTML = renderModal('profitability', state, state.modalItem);
}
let reportEpoch = 0;
async function showSalesReport(filters = null) {
  if (!state.tenant || !isOwner(state)) return;
  const tenantId = state.tenant.tenantId; const token = ++reportEpoch;
  const today = new Date(); const localDate = new Date(today.getTime() - today.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
  const selected = filters ? { from: filters.from || '', to: filters.to || '', offset: filters.offset || 0 }
    : { from: `${localDate.slice(0, 7)}-01`, to: localDate, offset: 0 };
  openModal('sales-report', { filters: selected, status: 'loading', result: null });
  const current = () => token === reportEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sales-report';
  try {
    const result = await api.salesReport(tenantId, selected); if (!current()) return;
    state.modalItem = { filters: selected, status: 'ready', result };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { filters: selected, status: 'error', result: null, error: error instanceof ApiError ? error.message : 'Rapor yüklenemedi.' };
  }
  if (current()) modal.innerHTML = renderModal('sales-report', state, state.modalItem);
}
let alertsEpoch = 0;
async function showStockAlerts(filters = {}) {
  if (!state.tenant) return;
  const tenantId = state.tenant.tenantId; const selected = { filter: filters.filter || 'All', offset: filters.offset || 0 };
  const token = ++alertsEpoch;
  openModal('stock-alerts', { filters: selected, status: 'loading', result: null });
  const current = () => token === alertsEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'stock-alerts';
  try {
    const result = await api.stockAlerts(tenantId, selected);
    if (!current()) return;
    state.modalItem = { filters: selected, status: 'ready', result }; modal.innerHTML = renderModal('stock-alerts', state, state.modalItem);
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { filters: selected, status: 'error', result: null, error: error instanceof ApiError ? error.message : 'Stok uyarıları yüklenemedi.' };
    modal.innerHTML = renderModal('stock-alerts', state, state.modalItem);
  }
}
async function showProductDetails(productId) {
  const tenantId = state.tenant?.tenantId; if (!tenantId) return;
  try {
    const product = await api.product(tenantId, productId);
    if (state.tenant?.tenantId === tenantId) openModal('product-details', product);
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Ürün açılamadı.', true); }
}
async function showStockThreshold(productId) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  try {
    const product = await api.product(tenantId, productId);
    if (state.tenant?.tenantId === tenantId && product.kind === 'Stock') openModal('stock-threshold', product);
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Stok seviyesi açılamadı.', true); }
}

async function showStockCount(productId) {
  if (!isOwner(state)) return;
  const pending = pendingReceipt('stock-count');
  if (pending) productId = pending.productId;
  const product = state.products.find(x => x.id === productId && x.kind === 'Stock') || { id: productId, kind: 'Stock', sku: 'Ürün', name: '', unit: '' };
  const tenantId = state.tenant.tenantId;
  try {
    const info = await api.stockCountState(tenantId, productId);
    if (state.tenant?.tenantId !== tenantId) return;
    openModal('stock-count', { ...product, ...info });
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Sayım açılamadı.', true); }
}

let stockEpoch = 0;
async function showStockMovements(productId, filters = {}) {
  if (!isOwner(state)) return;
  const product = state.products.find(x => x.id === productId && x.kind === 'Stock') || { id: productId, kind: 'Stock', sku: 'Ürün', name: '', unit: '' };
  const tenantId = state.tenant.tenantId;
  const selected = { from: filters.from || '', to: filters.to || '', offset: filters.offset || 0 };
  const token = ++stockEpoch;
  openModal('stock-movements', { product, filters: selected, status: 'loading', result: null });
  const current = () => token === stockEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'stock-movements';
  try {
    const result = await api.stockMovements(tenantId, productId, selected);
    if (!current()) return;
    state.modalItem = { product: { ...product, sku: result.sku, name: result.name, unit: result.unit }, filters: selected, status: 'ready', result };
    modal.innerHTML = renderModal('stock-movements', state, state.modalItem);
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { product, filters: selected, status: 'error', result: null, error: error instanceof ApiError ? error.message : 'Stok hareketleri yüklenemedi.' };
    modal.innerHTML = renderModal('stock-movements', state, state.modalItem);
  }
}

let statementEpoch = 0;
async function showPartyContact(id) {
  const tenantId = state.tenant?.tenantId;
  try {
    const party = await api.party(tenantId, id);
    if (state.tenant?.tenantId === tenantId) openModal('party-contact', party);
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'İletişim bilgileri yüklenemedi.', true); }
}

async function showStatement(partyId, filters = {}) {
  if (!isOwner(state)) return;
  const party = state.parties.find(x => x.id === partyId); if (!party) return;
  const tenantId = state.tenant.tenantId;
  const selected = { from: filters.from || '', to: filters.to || '', offset: filters.offset || 0 };
  const token = ++statementEpoch;
  openModal('statement', { party, filters: selected, status: 'loading', result: null });
  const current = () => token === statementEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'statement';
  try {
    const result = await api.partyStatement(tenantId, partyId, selected);
    if (!current()) return;
    state.modalItem = { party, filters: selected, status: 'ready', result };
    modal.innerHTML = renderModal('statement', state, state.modalItem);
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { party, filters: selected, status: 'error', result: null, error: error instanceof ApiError ? error.message : 'Ekstre yüklenemedi.' };
    modal.innerHTML = renderModal('statement', state, state.modalItem);
  }
}

async function showReceiptDetails(id, button = null) {
  if (!isOwner(state)) return;
  const tenantId = state.tenant.tenantId;
  if (button) button.disabled = true;
  try {
    const [item, returns, refunds] = await Promise.all([api.receipt(tenantId, id), api.purchaseReturns(tenantId, id), api.supplierRefunds(tenantId, id)]);
    const settlement = await api.supplierPayments(tenantId, id);
    if (state.tenant?.tenantId !== tenantId) return;
    state.pendingSupplierPayment = pendingReceipt('supplier-payment');
    openModal('receipt-details', { ...item, ...settlement, ...returns, ...refunds });
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Tedarikçi ödemeleri yüklenemedi.', true); }
  finally { if (button) button.disabled = false; }
}

async function showSupplierRefundForm() {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const pending = pendingReceipt('supplier-refund');
  if (pending) { openModal('supplier-refund'); return; }
  const item = state.modalItem; if (!item || modal.dataset.kind !== 'receipt-details') return;
  try {
    const accounts = []; let offset = 0;
    while (true) {
      const page = await api.accounts(tenantId, offset); accounts.push(...page.entries.filter(x => x.kind !== 'Pos'));
      if (!page.hasMore) break; offset += page.limit;
    }
    const refunds = await api.supplierRefunds(tenantId, item.id);
    if (state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'receipt-details' && state.modalItem === item)
      openModal('supplier-refund', { ...item, ...refunds, availableAccounts: accounts });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}

async function showPurchaseReturnForm() {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const pending = pendingReceipt('purchase-return');
  const id = pending?.receiptId || state.modalItem?.id; if (!id) return;
  if (pending) { openModal('purchase-return', { id, number: pending.receiptNumber }); return; }
  try {
    const [item, returns] = await Promise.all([api.receipt(tenantId, id), api.purchaseReturns(tenantId, id)]);
    if (state.tenant?.tenantId === tenantId) openModal('purchase-return', { ...item, ...returns });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}

async function exportCards(button) {
  const tenantId = state.tenant?.tenantId, userId = state.user?.userId, kind = state.page, epoch = state.loadEpoch;
  if (!tenantId || !['products', 'parties'].includes(kind) || button.disabled) return;
  button.disabled = true; const previous = button.innerHTML; button.textContent = 'Dosya hazırlanıyor…';
  try {
    const file = await api.exportCards(tenantId, kind);
    if (state.tenant?.tenantId !== tenantId || state.user?.userId !== userId || state.loadEpoch !== epoch || !isOwner(state)) return;
    const url = URL.createObjectURL(file), link = document.createElement('a');
    link.href = url; link.download = kind === 'products' ? 'urunler.csv' : 'cariler.csv';
    document.body.append(link); link.click(); link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 30000);
    toast('CSV dosyası hazır. İndirme başlatıldı; dosya tüm kartları kapsar.');
  } catch (error) { if (state.tenant?.tenantId === tenantId && state.user?.userId === userId && state.loadEpoch === epoch && !(await accessError(error))) toast(error.message, true); }
  finally { if (button.isConnected) { button.disabled = false; button.innerHTML = previous; } }
}

function cardImportStorageKey(kind) { return state.user && state.tenant ? `islek.cardImport.${state.user.userId}.${state.tenant.tenantId}.${kind}` : null; }
function pendingCardImport(kind) {
  try { const value = JSON.parse(sessionStorage.getItem(cardImportStorageKey(kind)) || 'null'); return value?.key && typeof value.token === 'string' && value.kind === kind ? value : null; } catch { return null; }
}
async function previewCardImport(form) {
  const item = state.modalItem, tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!item || !tenantId || !isOwner(state) || modal.dataset.busy === 'true' || pendingCardImport(item.kind)) return;
  const file = form.elements.file.files[0]; if (!file) return;
  item.preview = null; item.error = '';
  modal.dataset.busy = 'true'; modal.querySelectorAll('button,input').forEach(x => x.disabled = true);
  const current = () => state.loadEpoch === epoch && state.tenant?.tenantId === tenantId && state.modalItem === item;
  try {
    if (file.size > 1048576) throw new Error('Dosya en fazla 1 MiB olabilir.');
    let csv; try { csv = new TextDecoder('utf-8', { fatal: true }).decode(await file.arrayBuffer()); } catch { throw new Error('Dosyayı UTF-8 CSV olarak kaydedip tekrar seçin.'); }
    const preview = await api.previewCards(tenantId, item.kind, csv); if (!current()) return;
    item.preview = preview; item.fileName = file.name;
  } catch (error) { if (current() && !(await accessError(error))) item.error = error.message; }
  finally { if (current()) { modal.dataset.busy = 'false'; modal.innerHTML = renderModal('card-import', state, item); } }
}
async function confirmCardImport() {
  const item = state.modalItem, tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!item || !tenantId || !isOwner(state) || modal.dataset.busy === 'true') return;
  const storageKey = cardImportStorageKey(item.kind);
  const pending = pendingCardImport(item.kind) || (item.preview?.token ? { key: crypto.randomUUID(), token: item.preview.token, kind: item.kind, rowCount: item.preview.rows.length, fileName: item.fileName } : null);
  if (!pending) return;
  try { sessionStorage.setItem(storageKey, JSON.stringify(pending)); }
  catch { item.error = 'Güvenli tekrar için tarayıcı oturum depolaması gerekli. Depolamaya izin verip yeniden deneyin.'; modal.innerHTML = renderModal('card-import', state, item); return; }
  item.pending = pending; item.error = ''; modal.dataset.busy = 'true'; modal.querySelectorAll('button,input').forEach(x => x.disabled = true);
  const current = () => state.loadEpoch === epoch && state.tenant?.tenantId === tenantId && state.modalItem === item;
  try {
    const result = await api.confirmCards(tenantId, item.kind, pending.token, pending.key);
    sessionStorage.removeItem(storageKey);
    if (!current()) return;
    closeModal(true); toast(`${result.rowCount} ${item.kind === 'products' ? 'ürün' : 'cari'} kaydı ${result.replayed ? 'doğrulandı' : 'aktarıldı'}.`); await refreshData();
  } catch (error) {
    if (!current() || await accessError(error)) return;
    if (error instanceof ApiError && [400, 409, 413].includes(error.status)) { sessionStorage.removeItem(storageKey); item.pending = null; item.preview = null; }
    item.error = error.message;
  } finally { if (current()) { modal.dataset.busy = 'false'; modal.innerHTML = renderModal('card-import', state, item); render(); } }
}

let saleFileEpoch = 0;
let saleFile = null;
let saleFileAbort = null;
function clearSaleFile() {
  ++saleFileEpoch; saleFileAbort?.abort(); saleFileAbort = null;
  if (saleFile?.url) URL.revokeObjectURL(saleFile.url);
  saleFile = null;
}
function showSaleFileShare() {
  const source = state.modalItem; if (!source || !isOwner(state)) return;
  const reminder = modal.dataset.kind === 'sale-reminder';
  const caption = reminder ? reminderText() : `${source.number} satış özeti`;
  if (reminder && !caption) return;
  const id = source.id; const number = source.number || source.result?.reminder?.number;
  openModal('sale-file-share', { id, number, caption, phone: reminder ? source.result.reminder.phone : source.customerPhone, status: 'idle' });
}
async function prepareSaleFile(format) {
  if (!['png', 'pdf'].includes(format) || modal.dataset.busy === 'true') return;
  const item = state.modalItem; const tenantId = state.tenant?.tenantId;
  clearSaleFile(); const token = saleFileEpoch;
  item.status = 'loading'; item.format = format; item.error = '';
  modal.innerHTML = renderModal('sale-file-share', state, item);
  const current = () => token === saleFileEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale-file-share';
  saleFileAbort = new AbortController();
  try {
    const blob = await api.saleFile(tenantId, item.id, format, saleFileAbort.signal);
    if (!current()) return;
    const file = new File([blob], `${item.number}-satis-ozeti.${format}`, { type: blob.type });
    saleFile = { file, url: URL.createObjectURL(file) };
    Object.assign(item, { status: 'ready', canShare: canShareFile(file), url: saleFile.url, filename: file.name });
  } catch (error) {
    if (!current() || await accessError(error)) return;
    item.status = 'error'; item.error = error.message;
  }
  if (current()) modal.innerHTML = renderModal('sale-file-share', state, item);
}
async function shareSaleFile() {
  if (!saleFile || modal.dataset.busy === 'true') return;
  const file = saleFile.file; const status = modal.querySelector('[data-file-share-status]');
  const button = modal.querySelector('[data-action=share-sale-file]');
  modal.dataset.busy = 'true'; button.disabled = true;
  try {
    // Kept on a separate click from file preparation to preserve transient activation.
    await navigator.share({ files: [file], title: 'Satış özeti', text: state.modalItem.caption });
    status.textContent = 'Paylaşım menüsü kapandı. Gönderim durumunu WhatsApp üzerinden kontrol edebilirsiniz.';
  } catch (error) {
    status.textContent = error.name === 'AbortError' ? 'Paylaşım iptal edildi. Dosya hazır.' : 'Paylaşım açılamadı. Dosyayı indirip WhatsApp’a ekleyebilirsiniz.';
  } finally { modal.dataset.busy = 'false'; button.disabled = false; }
}

let reminderEpoch = 0;
async function showSaleReminder(saleId) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const pending = pendingReceipt('reminder'); if (pending) saleId = pending.saleId;
  if (!saleId) return;
  const token = ++reminderEpoch; const epoch = state.loadEpoch;
  openModal('sale-reminder', { id: saleId, status: 'loading' });
  const current = () => token === reminderEpoch && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale-reminder';
  try {
    const result = await api.saleReminder(tenantId, saleId); if (!current()) return;
    state.modalItem = { id: saleId, status: 'ready', result, pending };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    const closed = error instanceof ApiError && (error.code === 'receivable_closed' || error.status === 404);
    if (closed && pending) savePendingReceipt(null, 'reminder');
    state.modalItem = { id: saleId, status: 'error', error: error.message, closed };
  }
  if (current()) modal.innerHTML = renderModal('sale-reminder', state, state.modalItem);
}
async function addReminderLink(form) {
  const item = state.modalItem; const tenantId = state.tenant?.tenantId;
  if (!item?.result?.publicBaseConfigured || item.result.link || modal.dataset.busy === 'true') return;
  const pending = pendingReceipt('reminder') || { key: crypto.randomUUID(), saleId: item.id, payload: { days: Number(new FormData(form).get('days')) } };
  if (pending.saleId !== item.id) { await showSaleReminder(pending.saleId); return; }
  item.draft = modal.querySelector('[data-reminder-message]').value;
  savePendingReceipt(pending, 'reminder'); modal.dataset.busy = 'true';
  modal.querySelectorAll('button,input,select,textarea').forEach(x => { x.disabled = true; });
  const current = () => state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale-reminder';
  try {
    const result = await api.reminderLink(tenantId, pending.saleId, pending.payload, pending.key);
    if (!current()) return;
    savePendingReceipt(null, 'reminder');
    const before = item.result.reminder; const after = result.reminder;
    const unchanged = before.remainingAmount === after.remainingAmount && before.dueDate === after.dueDate && before.customerName === after.customerName;
    item.result = result; item.pending = null;
    item.draft = unchanged ? item.draft.trimEnd() + '\n\nSatış özeti: ' + result.link.url : after.message;
    item.error = unchanged ? '' : 'Alacak bilgileri değişti; mesaj güncel tutar ve vadeyle yeniden hazırlandı. Kontrol edin.';
  } catch (error) {
    if (!current() || await accessError(error)) return;
    const known = error instanceof ApiError && [400, 404, 409].includes(error.status);
    if (known) savePendingReceipt(null, 'reminder');
    item.pending = pendingReceipt('reminder'); item.error = error.message;
    if (known && (error.code === 'receivable_closed' || error.code === 'reminder_changed' || error.status === 404)) {
      modal.dataset.busy = 'false'; await showSaleReminder(item.id); toast(error.message, true); return;
    }
  } finally {
    if (current()) { modal.dataset.busy = 'false'; modal.innerHTML = renderModal('sale-reminder', state, state.modalItem); render(); }
  }
}
function reminderText() {
  if (modal.dataset.busy === 'true') return null;
  const input = modal.querySelector('[data-reminder-message]');
  if (!input) return null;
  const message = input.value.trim();
  if (!message || message.length > 4000) { input.setCustomValidity('1–4000 karakter arasında bir mesaj girin.'); input.reportValidity(); return null; }
  return message;
}
async function copyReminder() {
  const message = reminderText(); if (!message) return;
  try { await navigator.clipboard.writeText(message); toast('Hatırlatma mesajı kopyalandı.'); }
  catch { const input = modal.querySelector('[data-reminder-message]'); input.focus(); input.select(); toast('Mesaj seçildi; kopyalayabilirsiniz.'); }
}
function openReminderWhatsApp() {
  const message = reminderText(); if (!message) return;
  window.open(whatsappTextUrl(message, state.modalItem.result.reminder.phone), '_blank', 'noopener,noreferrer');
  modal.querySelector('[data-reminder-status]').textContent = 'WhatsApp’ta alıcıyı seçip gönderimi tamamlayın. Uygulama gönderim durumunu takip etmez.';
}

let receivablesEpoch = 0;
async function showReceivables(filters = {}) {
  const tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!tenantId || !isOwner(state)) return;
  const token = ++receivablesEpoch;
  const selected = { filter: filters.filter || 'All', offset: filters.offset || 0 };
  openModal('receivables', { filters: selected, status: 'loading', result: null });
  const current = () => token === receivablesEpoch && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'receivables';
  try {
    const result = await api.saleReceivables(tenantId, selected); if (!current()) return;
    state.modalItem = { filters: selected, status: 'ready', result };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { filters: selected, status: 'error', error: error.message, result: null };
  }
  if (current()) modal.innerHTML = renderModal('receivables', state, state.modalItem);
}

let saleSharesEpoch = 0;
async function showSaleShares(saleId) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !saleId || !isOwner(state)) return;
  const epoch = ++saleSharesEpoch;
  const number = state.sales.find(x => x.id === saleId)?.number || pendingReceipt('sale-share')?.saleNumber || 'Satış';
  openModal('sale-shares', { id: saleId, number, status: 'loading', entries: [] });
  const current = () => epoch === saleSharesEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale-shares';
  try {
    const sale = await api.sale(tenantId, saleId); if (!current()) return;
    const entries = []; let offset = 0, configured = false;
    while (true) {
      const page = await api.saleShares(tenantId, saleId, offset); if (!current()) return;
      entries.push(...page.entries); configured = page.publicBaseConfigured;
      if (!page.hasMore) break; offset += page.limit;
    }
    state.modalItem = { id: saleId, number: sale.number, phone: sale.customerPhone, status: 'ready', entries, publicBaseConfigured: configured, pending: pendingReceipt('sale-share') };
  } catch (error) {
    if (!current() || await accessError(error)) return;
    state.modalItem = { id: saleId, number, status: 'error', entries: [], error: error.message };
  }
  if (current()) modal.innerHTML = renderModal('sale-shares', state, state.modalItem);
}
async function createSaleShare(form) {
  const tenantId = state.tenant?.tenantId; const item = state.modalItem;
  if (!tenantId || !item || modal.dataset.busy === 'true') return;
  const previous = pendingReceipt('sale-share');
  const pending = previous || { key: crypto.randomUUID(), saleId: item.id, saleNumber: item.number, payload: { days: Number(new FormData(form).get('days')) } };
  if (pending.saleId !== item.id) { await showSaleShares(pending.saleId); return; }
  savePendingReceipt(pending, 'sale-share'); modal.dataset.busy = 'true'; form.querySelectorAll('button,select').forEach(x => x.disabled = true);
  let refresh = false;
  try { await api.createSaleShare(tenantId, pending.saleId, pending.payload, pending.key); savePendingReceipt(null, 'sale-share'); refresh = true; }
  catch (error) {
    if (await accessError(error)) return;
    if (!previous && error instanceof ApiError && error.status >= 400 && error.status < 500 && error.status !== 409) savePendingReceipt(null, 'sale-share');
    item.pending = pendingReceipt('sale-share'); item.error = item.pending ? 'Bağlantı oluşturma sonucu doğrulanmadı. Aynı isteği tekrar doğrulayabilirsiniz.' : error.message;
  } finally {
    modal.dataset.busy = 'false';
    if (state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale-shares') {
      if (refresh) await showSaleShares(item.id); else modal.innerHTML = renderModal('sale-shares', state, item);
    }
  }
}
async function revokeSaleShare(id) {
  const tenantId = state.tenant?.tenantId, saleId = state.modalItem?.id; if (!tenantId || !saleId || modal.dataset.busy === 'true') return;
  modal.dataset.busy = 'true';
  try { await api.revokeSaleShare(tenantId, saleId, id); modal.dataset.busy = 'false'; await showSaleShares(saleId); toast('Paylaşım bağlantısı iptal edildi.'); }
  catch (error) { if (!(await accessError(error))) toast(error.message, true); }
  finally { modal.dataset.busy = 'false'; }
}
async function copySaleShare(button) {
  const input = button.closest('article').querySelector('input');
  try { await navigator.clipboard.writeText(input.value); toast('Bağlantı kopyalandı.'); }
  catch { input.focus(); input.select(); toast('Bağlantı seçildi; kopyalayabilirsiniz.'); }
}

async function showSaleDueDate(saleId) {
  const tenantId = state.tenant?.tenantId;
  const pending = pendingReceipt('sale-due-date');
  if (pending) saleId = pending.saleId;
  try {
    const item = await api.saleDueDate(tenantId, saleId);
    if (state.tenant?.tenantId === tenantId) openModal('sale-due-date', { ...item, pending });
  } catch (error) { toast(error instanceof ApiError ? error.message : 'Vade bilgisi yüklenemedi.', true); }
}

async function submitSaleDueDate(form) {
  const item = state.modalItem; const tenantId = state.tenant?.tenantId;
  let pending = pendingReceipt('sale-due-date');
  const errorNode = form.querySelector('.form-error'); errorNode.textContent = '';
  if (!pending) {
    const data = new FormData(form); const dueDate = String(data.get('dueDate') || '') || null;
    const reason = String(data.get('reason') || '').trim();
    if (!reason) { form.elements.reason.setCustomValidity('Değişiklik nedenini girin.'); form.reportValidity(); return; }
    if (!form.reportValidity()) return;
    if (dueDate === item.dueDate) { errorNode.textContent = 'Vade değişmedi. Farklı bir tarih seçin veya mevcut vadeyi kaldırın.'; return; }
    pending = { key: crypto.randomUUID(), saleId: item.saleId, payload: { dueDate, expectedRevision: item.revision, reason } };
    savePendingReceipt(pending, 'sale-due-date');
  }
  setFormBusy(form, true);
  try {
    await api.changeSaleDueDate(tenantId, pending.saleId, pending.payload, pending.key);
    if (state.tenant?.tenantId !== tenantId) return;
    savePendingReceipt(null, 'sale-due-date'); closeModal(true);
    await refreshData(); await showSaleDetails(pending.saleId); toast('Vade kaydedildi. Vade takibi güncellendi.');
  } catch (error) {
    if (state.tenant?.tenantId !== tenantId) return;
    if (await accessError(error)) return;
    if (error instanceof ApiError && (error.status === 400 || error.status === 404 || error.status === 409)) {
      savePendingReceipt(null, 'sale-due-date'); setFormBusy(form, false);
      if (error.status === 404) closeModal(true); else await showSaleDueDate(pending.saleId);
      toast(error.message, true); return;
    } else {
      setFormBusy(form, false);
      openModal('sale-due-date', { ...item, pending });
      modal.querySelector('.form-error').textContent = error instanceof ApiError ? error.message : 'Sonuç doğrulanamadı. Kaydı kontrol edin.';
    }
  } finally { if (form.isConnected) setFormBusy(form, false); }
}

async function showSaleDetails(id, button = null) {
  if (!id || !isOwner(state)) return;
  const tenantId = state.tenant.tenantId;
  if (button) button.disabled = true;
  try {
    const [item, settlement, returns, refunds] = await Promise.all([api.sale(tenantId, id), api.salePayments(tenantId, id), api.saleReturns(tenantId, id), api.saleRefunds(tenantId, id)]);
    if (state.tenant?.tenantId !== tenantId) return;
    state.pendingPayment = pendingReceipt('payment');
    state.pendingReturn = pendingReceipt('return');
    state.pendingRefund = pendingReceipt('refund');
    openModal('sale-details', { ...item, ...settlement, ...returns, ...refunds });
  } catch (error) { if (!(await accessError(error))) toast(error instanceof ApiError ? error.message : 'Tahsilatlar yüklenemedi.', true); }
  finally { if (button) button.disabled = false; }
}

function updateResults() { const region = document.querySelector('#results-region'); if (region) region.innerHTML = renderResults(state); }
function updateInitialStock(form) {
  const service = form.elements.kind.value === 'Service';
  const section = form.querySelector('[data-initial-stock]'); section.hidden = service; section.disabled = service;
  const quantity = form.elements.initialStockQuantity;
  if (service) quantity.value = '';
  const positive = !service && Number(quantity.value.replace(',', '.')) > 0;
  form.querySelector('[data-initial-stock-details]').hidden = !positive;
  for (const name of ['initialUnitCost', 'initialStockDate']) {
    form.elements[name].disabled = !positive; form.elements[name].required = positive;
    form.elements[name].setCustomValidity('');
  }
  if (!positive) form.elements.initialUnitCost.value = '';
}

document.addEventListener('change', event => { if (event.target.form?.dataset.form === 'expense' && event.target.name === 'accountId') { const account = state.modalItem?.availableAccounts.find(x => x.id === event.target.value); event.target.form.elements.operationDate.min = account?.openingDate || '2000-01-01'; } if (event.target.matches('[name=method]')) updatePaymentAccounts(event.target.form); if (event.target.form?.dataset.form === 'transfer') updateTransferAccounts(event.target.form); });
document.addEventListener('change', event => {
  const form = event.target.form;
  if (form?.dataset.form === 'card-import-preview' && event.target.name === 'file' && state.modalItem) {
    state.modalItem.preview = null;
    modal.querySelector('[aria-label="Aktarım önizlemesi"]')?.remove();
    modal.querySelector('[data-form="card-import-confirm"]')?.remove();
  }
  if (form?.dataset.form !== 'supplier-refund' || !['method', 'accountId'].includes(event.target.name)) return;
  const opening = state.modalItem.availableAccounts.find(x => x.id === form.elements.accountId.value)?.openingDate || '2000-01-01';
  form.elements.operationDate.min = opening > state.modalItem.minimumRefundDate ? opening : state.modalItem.minimumRefundDate;
});
document.addEventListener('input', event => {
  if (event.target.form?.dataset.form === 'sale' && ['operationDate', 'dueDate'].includes(event.target.name)) {
    const form = event.target.form; form.elements.dueDate?.setCustomValidity('');
    if (form.elements.dueDate) form.elements.dueDate.min = form.elements.operationDate.value || '2000-01-01';
  }
  if (event.target.form?.dataset.form === 'profitability-filter') event.target.form.elements.to.setCustomValidity('');
  if (event.target.form?.dataset.form === 'transfer') previewTransfer(event.target.form);
  if (event.target.matches('[data-reminder-message]')) state.modalItem.draft = event.target.value;
  if (event.target.matches('[data-search]')) { state.search = event.target.value; updateResults(); }
  event.target.setCustomValidity?.('');
  if (event.target.closest('[data-form=receipt],[data-form=sale]')) previewReceipt();
  if (event.target.closest('[data-form=stock-count]')) previewStockCount();
  if (event.target.form?.dataset.form === 'product' && event.target.name === 'initialStockQuantity') updateInitialStock(event.target.form);
});
document.addEventListener('change', event => { if (event.target.form?.dataset.form === 'expense' && event.target.name === 'accountId') { const account = state.modalItem?.availableAccounts.find(x => x.id === event.target.value); event.target.form.elements.operationDate.min = account?.openingDate || '2000-01-01'; }
  if (event.target.matches('[data-form=product] [name=kind]')) {
    const field = event.target.form.querySelector('[data-minimum-stock]'); const service = event.target.value === 'Service';
    if (field) { field.hidden = service; const input = field.querySelector('input'); input.disabled = service; if (service) input.value = ''; }
    updateInitialStock(event.target.form);
  }
  if (event.target.matches('[data-receipt-line] [name=productId]')) {
    const product = state.products.find(x => x.id === event.target.value);
    if (product) {
      const row = event.target.closest('[data-receipt-line]');
      row.querySelector('[name=taxRate]').value = product.taxRate;
      if (event.target.form.dataset.form === 'sale') {
        row.querySelector('[name=unitPrice]').value = product.unitPrice;
        row.querySelector('[name=priceMode]').value = product.priceMode;
        let hint = row.querySelector('.stock-hint');
        if (!hint) { hint = document.createElement('p'); hint.className = 'stock-hint muted small'; row.append(hint); }
        hint.textContent = product.kind === 'Stock' ? `Mevcut stok: ${product.stockQuantity ?? 0} ${product.unit}` : 'Hizmet · stoktan düşmez';
      }
    }
  }
  if (event.target.closest('[data-form=receipt],[data-form=sale]')) previewReceipt();
  if (event.target.closest('[data-form=stock-count]')) previewStockCount();
  if (event.target.form?.dataset.form === 'product' && event.target.name === 'initialStockQuantity') updateInitialStock(event.target.form);
  if (event.target.matches('[name=isCustomer],[name=isSupplier]')) event.target.form?.elements.isCustomer?.setCustomValidity('');
});
window.addEventListener('popstate', () => { if (state.tenant) go(route(), false); });
document.addEventListener('keydown', event => { if (event.key === 'Escape' && state.menuOpen && !modal.open) { state.menuOpen = false; render(); } });

function validatedPayload(form, kind) {
  const data = new FormData(form);
  const text = key => String(data.get(key) || '').trim();
  if (kind === 'product-status') return { isActive: !state.modalItem.isActive, version: state.modalItem.version, reason: text('reason') };
  if (kind === 'product-edit') {
    if (!text('name') || !text('reason')) { form.elements[!text('name') ? 'name' : 'reason'].setCustomValidity('Bu alan boş bırakılamaz.'); return null; }
    const unitPrice = Number(text('unitPrice').replace(',', '.'));
    if (!Number.isFinite(unitPrice) || unitPrice < 0 || unitPrice > 1000000000) { form.elements.unitPrice.setCustomValidity('0–1.000.000.000 arasında bir tutar girin.'); return null; }
    return { name: text('name'), category: text('category') || null, brand: text('brand') || null, unitPrice,
      taxRate: Number(text('taxRate')), priceMode: text('priceMode'), version: state.modalItem.version, reason: text('reason') };
  }
  if (kind === 'product-barcode') return { barcode: text('barcode') || null, version: state.modalItem.version };
  if (kind === 'login' || kind === 'register') {
    const payload = { email: text('email'), password: String(data.get('password') || '') };
    if (kind === 'register') {
      payload.displayName = text('displayName');
      if (!payload.displayName) { form.elements.displayName.setCustomValidity('Adınızı soyadınızı girin.'); return null; }
      if (!/\p{Lu}/u.test(payload.password) || !/\p{Ll}/u.test(payload.password) || !/\d/.test(payload.password)) {
        form.elements.password.setCustomValidity('Büyük harf, küçük harf ve rakam içeren bir parola girin.'); return null;
      }
    }
    return payload;
  }
  if (kind === 'tenant') {
    if (!text('name')) { form.elements.name.setCustomValidity('İşletme adını girin.'); return null; }
    return { name: text('name') };
  }
  if (kind === 'expense') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const amount = Number(text('amount').replace(',', '.'));
    if (!Number.isFinite(amount) || amount <= 0 || amount > 1000000000 || Math.round(amount * 100) / 100 !== amount) {
      form.elements.amount.setCustomValidity('Pozitif, en fazla iki ondalıklı tutar girin.'); return null;
    }
    if (!text('description')) { form.elements.description.setCustomValidity('Gider açıklaması girin.'); return null; }
    return { accountId: text('accountId'), category: text('category'), amount, operationDate: text('operationDate'), description: text('description'), reference: text('reference') || null };
  }
  if (kind === 'transfer') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const amount = Number(text('amount').replace(',', '.'));
    if (!Number.isFinite(amount) || amount <= 0 || amount > 1000000000 || Math.round(amount * 100) / 100 !== amount) {
      form.elements.amount.setCustomValidity('Pozitif, en fazla iki ondalıklı tutar girin.'); return null;
    }
    if (text('sourceAccountId') && text('sourceAccountId') === text('targetAccountId')) {
      form.elements.targetAccountId.setCustomValidity('Farklı bir hedef hesap seçin.'); return null;
    }
    const commissionAmount = Number(text('commissionAmount').replace(',', '.') || '0');
    if (!Number.isFinite(commissionAmount) || commissionAmount < 0 || commissionAmount >= amount || Math.round(commissionAmount * 100) / 100 !== commissionAmount) {
      form.elements.commissionAmount.setCustomValidity('Komisyon sıfır veya pozitif, iki ondalıklı ve transferden küçük olmalıdır.'); return null;
    }
    return { sourceAccountId: text('sourceAccountId'), targetAccountId: text('targetAccountId'), amount, commissionAmount, operationDate: text('operationDate'), description: text('description') || null };
  }
  if (kind === 'account') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const openingBalance = Number(text('openingBalance').replace(',', '.'));
    if (!Number.isFinite(openingBalance) || Math.abs(openingBalance) > 1000000000 || Math.abs(openingBalance * 100 - Math.round(openingBalance * 100)) > 0.00001 || (text('kind') === 'Cash' && openingBalance < 0)) {
      form.elements.openingBalance.setCustomValidity('En fazla iki ondalıklı tutar girin. Nakit kasa eksi açılamaz.'); return null;
    }
    if (!text('code') || !text('name')) { (text('code') ? form.elements.name : form.elements.code).setCustomValidity('Bu alan boş bırakılamaz.'); return null; }
    return { code: text('code'), name: text('name'), kind: text('kind'), openingDate: text('openingDate'), openingBalance, description: text('description') || null };
  }
  if (kind === 'stock-threshold') {
    const value = text('minimumStockQuantity'); const minimumStockQuantity = value ? Number(value.replace(',', '.')) : null;
    if (minimumStockQuantity !== null && (!Number.isFinite(minimumStockQuantity) || minimumStockQuantity < 0 || minimumStockQuantity > 1000000 || Math.round(minimumStockQuantity * 10000) / 10000 !== minimumStockQuantity)) {
      form.elements.minimumStockQuantity.setCustomValidity('0–1.000.000 arasında, en fazla dört ondalıklı miktar girin veya boş bırakın.'); return null;
    }
    return { minimumStockQuantity, version: state.modalItem.version };
  }
  if (kind === 'product') {
    const initialStockQuantity = text('kind') === 'Stock' && text('initialStockQuantity') ? Number(text('initialStockQuantity').replace(',', '.')) : null;
    if (initialStockQuantity !== null && (!Number.isFinite(initialStockQuantity) || initialStockQuantity < 0 || initialStockQuantity > 1000000 || Math.round(initialStockQuantity * 10000) / 10000 !== initialStockQuantity)) {
      form.elements.initialStockQuantity.setCustomValidity('0–1.000.000 arasında, en fazla dört ondalıklı miktar girin.'); return null;
    }
    const initialUnitCost = initialStockQuantity > 0 && text('initialUnitCost') ? Number(text('initialUnitCost').replace(',', '.')) : null;
    if (initialStockQuantity > 0 && (initialUnitCost === null || !Number.isFinite(initialUnitCost) || initialUnitCost < 0 || initialUnitCost > 1000000000 || Math.round(initialUnitCost * 10000) / 10000 !== initialUnitCost)) {
      form.elements.initialUnitCost.setCustomValidity('KDV hariç birim maliyeti girin; bedelsiz ürün için 0 yazın. En fazla dört ondalık kullanın.'); return null;
    }
    const minimum = text('minimumStockQuantity'); const minimumStockQuantity = text('kind') === 'Stock' && minimum ? Number(minimum.replace(',', '.')) : null;
    if (minimumStockQuantity !== null && (!Number.isFinite(minimumStockQuantity) || minimumStockQuantity < 0 || minimumStockQuantity > 1000000 || Math.round(minimumStockQuantity * 10000) / 10000 !== minimumStockQuantity)) {
      form.elements.minimumStockQuantity.setCustomValidity('0–1.000.000 arasında, en fazla dört ondalıklı miktar girin veya boş bırakın.'); return null;
    }
    const unitPrice = Number(text('unitPrice').replace(',', '.'));
    if (!Number.isFinite(unitPrice) || unitPrice < 0 || unitPrice > 1000000000) { form.elements.unitPrice.setCustomValidity('0 ile 1.000.000.000 arasında bir tutar girin.'); return null; }
    if (!text('name') || !text('sku')) { (text('name') ? form.elements.sku : form.elements.name).setCustomValidity('Bu alan boş bırakılamaz.'); return null; }
    return { name: text('name'), category: text('category') || null, brand: text('brand') || null, sku: text('sku'), barcode: text('barcode') || null, kind: text('kind'), unit: text('unit'),
      unitPrice, taxRate: Number(data.get('taxRate')), priceMode: text('priceMode'), minimumStockQuantity, initialStockQuantity, initialUnitCost, initialStockDate: initialStockQuantity > 0 ? text('initialStockDate') : null };
  }
  if (kind === 'party-contact') return { phone: text('phone') || null, email: text('email') || null, version: state.modalItem.version };
  if (kind === 'party') {
    if (!data.has('isCustomer') && !data.has('isSupplier')) { form.elements.isCustomer.setCustomValidity('Müşteri veya tedarikçi türlerinden en az birini seçin.'); return null; }
    if (!text('name') || !text('code')) { (text('name') ? form.elements.code : form.elements.name).setCustomValidity('Bu alan boş bırakılamaz.'); return null; }
    return { name: text('name'), code: text('code'), isCustomer: data.has('isCustomer'), isSupplier: data.has('isSupplier'), phone: text('phone') || null, email: text('email') || null };
  }
  if (kind === 'stock-count') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const countedQuantity = Number(text('countedQuantity').replace(',', '.'));
    if (!Number.isFinite(countedQuantity) || countedQuantity < 0 || countedQuantity > 1000000 || Math.round(countedQuantity * 10000) / 10000 !== countedQuantity) {
      form.elements.countedQuantity.setCustomValidity('0–1.000.000 arasında ve en fazla dört ondalıklı sayım miktarı girin.'); return null;
    }
    if (!text('reason')) { form.elements.reason.setCustomValidity('Sayım nedenini girin.'); return null; }
    let initialUnitCost = null;
    if (state.modalItem.requiresUnitCost && countedQuantity > 0) {
      initialUnitCost = Number(text('initialUnitCost').replace(',', '.'));
      if (!text('initialUnitCost') || !Number.isFinite(initialUnitCost) || initialUnitCost < 0 || initialUnitCost > 1000000000 || Math.round(initialUnitCost * 10000) / 10000 !== initialUnitCost) {
        form.elements.initialUnitCost.setCustomValidity('KDV hariç birim maliyeti girin; en fazla dört ondalıklı olabilir.'); return null;
      }
    }
    return { expectedQuantity: state.modalItem.systemQuantity, expectedRevision: state.modalItem.expectedRevision,
      countedQuantity, operationDate: text('operationDate'), reason: text('reason'), initialUnitCost };
  }
  if (kind === 'purchase-return') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const fields = [...form.querySelectorAll('[data-purchase-return-line]')];
    const lines = fields.map(input => ({ receiptLineId: input.dataset.purchaseReturnLine, quantity: Number(input.value.replace(',', '.')) }));
    const invalid = lines.findIndex((x, i) => !Number.isFinite(x.quantity) || x.quantity < 0 || x.quantity > Number(fields[i].max));
    if (invalid >= 0 || !lines.some(x => x.quantity > 0)) { fields[Math.max(0, invalid)]?.setCustomValidity('Stok ve iade edilebilir miktarı aşmayan pozitif miktar girin.'); return null; }
    if (!text('reason')) { form.elements.reason.setCustomValidity('İade nedenini girin.'); return null; }
    return { operationDate: text('operationDate'), reason: text('reason'), lines: lines.filter(x => x.quantity > 0) };
  }
  if (kind === 'return') {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const fields = [...form.querySelectorAll('[data-return-line]')];
    const lines = fields.map(input => ({ saleLineId: input.dataset.returnLine, quantity: Number(input.value.replace(',', '.')) }));
    const invalid = lines.findIndex((line, i) => !Number.isFinite(line.quantity) || line.quantity < 0 || line.quantity > Number(fields[i].max) || Math.round(line.quantity * 10000) / 10000 !== line.quantity);
    if (invalid >= 0 || !lines.some(x => x.quantity > 0)) { fields[Math.max(0, invalid)].setCustomValidity('En az bir üründe kalan iade miktarını aşmayan pozitif miktar girin.'); return null; }
    if (!text('reason')) { form.elements.reason.setCustomValidity('İade nedenini girin.'); return null; }
    return { operationDate: text('operationDate'), reason: text('reason'), lines: lines.filter(x => x.quantity > 0) };
  }
  if (['payment', 'refund', 'supplier-payment', 'supplier-refund'].includes(kind)) {
    const pending = pendingReceipt(kind); if (pending) return pending.payload;
    const amount = Number(text('amount').replace(',', '.'));
    if (!Number.isFinite(amount) || amount <= 0 || Math.round(amount * 100) / 100 !== amount || amount > (['refund', 'supplier-refund'].includes(kind) ? state.modalItem.refundDueAmount : state.modalItem.remainingAmount)) {
      form.elements.amount.setCustomValidity(kind === 'supplier-refund' ? 'Pozitif, en fazla geri alınacak tutar kadar ve iki ondalıklı tutar girin.' : kind === 'refund' ? 'Pozitif, en fazla geri ödenecek tutar kadar ve iki ondalıklı tutar girin.' : 'Pozitif, en fazla kalan borç kadar ve iki ondalıklı tutar girin.'); return null;
    }
    return { amount, accountId: text('accountId'), method: text('method'), operationDate: text('operationDate'), reference: text('reference') || null };
  }
  if (kind === 'receipt' || kind === 'sale') {
    const pending = pendingReceipt(kind);
    if (pending) return pending.payload;
    const lines = [...form.querySelectorAll('[data-receipt-line]')].map(row => {
      const value = name => row.querySelector(`[name=${name}]`).value;
      return { productId: value('productId'), quantity: Number(value('quantity').replace(',', '.')), unitPrice: Number(value('unitPrice').replace(',', '.')), taxRate: Number(value('taxRate')), priceMode: value('priceMode') };
    });
    if (lines.some(x => !Number.isFinite(x.quantity) || x.quantity <= 0 || x.quantity > 1000000 || !Number.isFinite(x.unitPrice) || x.unitPrice < 0 || x.unitPrice > 1000000000)) {
      const input = form.querySelector('[name=quantity]'); input.setCustomValidity('Miktar 0’dan büyük ve en fazla 1.000.000; fiyat en fazla 1.000.000.000 olmalıdır.'); return null;
    }
    if (kind === 'sale' && text('dueDate') && text('dueDate') < text('operationDate')) { form.elements.dueDate.setCustomValidity('Vade tarihi satış tarihinden önce olamaz.'); return null; }
    return { [kind === 'sale' ? 'customerId' : 'supplierId']: text(kind === 'sale' ? 'customerId' : 'supplierId'), operationDate: text('operationDate'), reference: text('reference') || null, lines, ...(kind === 'sale' ? { dueDate: text('dueDate') || null } : {}) };
  }
  if (kind === 'member') return { userId: text('userId') };
  return {};
}

function setFormBusy(form, busy) {
  form.dataset.busy = String(busy);
  form.setAttribute('aria-busy', String(busy));
  form.querySelectorAll('input,select,button').forEach(element => { element.disabled = busy; });
  const submit = form.querySelector('button[type=submit]');
  if (busy) {
    submit.dataset.original = submit.innerHTML;
    const label = form.dataset.form === 'login' ? 'Giriş yapılıyor…' : form.dataset.form === 'register' ? 'Hesabın oluşturuluyor…' : 'Kaydediliyor…';
    submit.innerHTML = `<span class="spinner" aria-hidden="true"></span> ${label}`;
  }
  else if (submit?.dataset.original) submit.innerHTML = submit.dataset.original;
  if (!busy && form.dataset.form === 'product') updateInitialStock(form);
  if (modal.contains(form)) {
    modal.dataset.busy = String(busy);
    modal.querySelector('.modal-header button')?.toggleAttribute('disabled', busy);
  }
}

document.addEventListener('submit', async event => {
  const form = event.target.closest('form[data-form]');
  if (!form) return;
  event.preventDefault();
  if (form.dataset.busy === 'true') return;
  const kind = form.dataset.form;
  if (kind === 'sale-due-date') { await submitSaleDueDate(form); return; }
  if (kind === 'reminder-link') { if (form.reportValidity()) await addReminderLink(form); return; }
  if (kind === 'receivables-filter') { if (form.reportValidity()) await showReceivables({ filter: String(new FormData(form).get('filter') || 'All') }); return; }
  if (kind === 'sale') { if (form.dataset.barcodeBusy === 'true') return; stopSaleBarcode(); }
  if (kind === 'card-import-preview') { if (form.reportValidity()) await previewCardImport(form); return; }
  if (kind === 'card-import-confirm') { await confirmCardImport(); return; }
  if (kind === 'sale-share') { if (form.reportValidity()) await createSaleShare(form); return; }
  if (kind === 'expense-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await loadExpenses({ from, to, category: String(data.get('category') || '') }); return;
  }
  if (kind === 'commissions-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await showPosCommissions({ from, to }); return;
  }
  if (kind === 'profitability-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await showProfitability({ from, to }); return;
  }
  if (kind === 'report-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await showSalesReport({ from, to });
    return;
  }
  if (kind === 'alerts-filter') { if (form.reportValidity()) await showStockAlerts({ filter: String(new FormData(form).get('filter')) }); return; }
  if (kind === 'stock-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await showStockMovements(String(data.get('productId')), { from, to });
    return;
  }
  if (kind === 'statement-filter') {
    const data = new FormData(form); const from = String(data.get('from') || ''); const to = String(data.get('to') || '');
    if (from && to && from > to) { form.elements.to.setCustomValidity('Bitiş tarihi başlangıç tarihinden önce olamaz.'); form.reportValidity(); return; }
    if (form.reportValidity()) await showStatement(state.modalItem.party.id, { from, to });
    return;
  }
  const payload = validatedPayload(form, kind);
  if (!payload || !form.reportValidity()) { form.reportValidity(); return; }
  const errorNode = form.querySelector('.form-error');
  errorNode.textContent = '';
  const tenantId = state.tenant?.tenantId;
  const thresholdProductId = state.modalItem?.id;
  const memberId = state.modalItem?.id;
  const paymentSaleId = pendingReceipt(kind)?.saleId || state.modalItem?.id;
  const saleNumber = state.modalItem?.number;
  const countProductId = pendingReceipt(kind)?.productId || state.modalItem?.id;
  const countProductName = state.modalItem?.name;
  const supplierReceiptId = pendingReceipt(kind)?.receiptId || state.modalItem?.id;
  setFormBusy(form, true);
  let postedTransferId = null;
  let postedExpenseId = null;
  try {
    if (kind === 'login' || kind === 'register') {
      state.authEmail = payload.email;
      if (kind === 'register') {
        await api.register(payload);
        state.authMode = 'login';
        state.authNotice = 'Hesabın oluşturuldu. Giriş yapabilirsin.';
      }
      await api.login({ email: payload.email, password: payload.password });
      form.reset();
      state.authNotice = '';
      await boot();
    } else if (kind === 'tenant') {
      const tenant = await api.createTenant(payload.name);
      closeModal(true);
      state.tenants = [...state.tenants, tenant];
      state.page = 'overview';
      history.replaceState(null, '', '#overview');
      toast('İşletmen hazır. Hoş geldin!');
      await enterTenant(tenant);
    } else {
      if (!tenantId || !isOwner(state)) throw new ApiError(403, 'Bu işlem için işletme sahibi olmalısın.');
      if (['receipt', 'sale', 'payment', 'return', 'refund', 'supplier-payment', 'purchase-return', 'supplier-refund', 'stock-count', 'account', 'transfer', 'expense'].includes(kind)) {
        const previousPending = pendingReceipt(kind);
        const pending = previousPending || { key: crypto.randomUUID(), payload, ...(kind === 'expense' ? { accountCode: state.modalItem.availableAccounts.find(x => x.id === payload.accountId)?.code } : {}), ...(kind === 'transfer' ? { sourceCode: state.modalItem.availableAccounts.find(x => x.id === payload.sourceAccountId)?.code, targetCode: state.modalItem.availableAccounts.find(x => x.id === payload.targetAccountId)?.code } : {}), ...(kind === 'stock-count' ? { productId: countProductId, productName: countProductName } : {}), ...(['supplier-payment', 'purchase-return', 'supplier-refund'].includes(kind) ? { receiptId: supplierReceiptId, receiptNumber: saleNumber } : {}), ...(['payment', 'return', 'refund'].includes(kind) ? { saleId: paymentSaleId, saleNumber } : {}) };
        savePendingReceipt(pending, kind);
        try {
          if (kind === 'expense') postedExpenseId = (await api.postBusinessExpense(tenantId, pending.payload, pending.key)).id;
          else if (kind === 'transfer') postedTransferId = (await api.postTransfer(tenantId, pending.payload, pending.key)).id;
          else if (kind === 'account') await api.openAccount(tenantId, pending.payload, pending.key);
          else if (kind === 'stock-count') await api.postStockCount(tenantId, pending.productId, pending.payload, pending.key);
          else if (kind === 'supplier-refund') await api.recordSupplierRefund(tenantId, pending.receiptId, pending.payload, pending.key);
          else if (kind === 'purchase-return') await api.createPurchaseReturn(tenantId, pending.receiptId, pending.payload, pending.key);
          else if (kind === 'supplier-payment') await api.paySupplier(tenantId, pending.receiptId, pending.payload, pending.key);
          else if (kind === 'refund') await api.recordRefund(tenantId, pending.saleId, pending.payload, pending.key);
          else if (kind === 'return') await api.createSaleReturn(tenantId, pending.saleId, pending.payload, pending.key);
          else if (kind === 'payment') await api.receivePayment(tenantId, pending.saleId, pending.payload, pending.key);
          else await (kind === 'sale' ? api.createSale : api.receiveGoods)(tenantId, pending.payload, pending.key);
          savePendingReceipt(null, kind);
        }
        catch (error) {
          if (error instanceof ApiError && ((!previousPending && error.status >= 400 && error.status < 500 && error.status !== 409) || ['insufficient_stock', 'payment_exceeds_remaining', 'return_exceeds_quantity', 'purchase_return_exceeds_quantity', 'refund_exceeds_due', 'supplier_refund_exceeds_due', 'supplier_payment_exceeds_remaining', 'stock_changed', 'account_code_exists', 'insufficient_cash', 'account_required', 'insufficient_transfer_balance'].includes(error.code))) savePendingReceipt(null, kind);
          throw error;
        }
      }
      else if (kind === 'product-edit') await api.editProduct(tenantId, thresholdProductId, payload);
      else if (kind === 'product-status') await api.setProductStatus(tenantId, thresholdProductId, payload);
      else if (kind === 'stock-threshold') await api.setStockThreshold(tenantId, thresholdProductId, payload);
      else if (kind === 'product-barcode') await api.setProductBarcode(tenantId, thresholdProductId, payload);
      else if (kind === 'product') await api.createProduct(tenantId, payload);
      else if (kind === 'party-contact') await api.setPartyContact(tenantId, memberId, payload);
      else if (kind === 'party') await api.createParty(tenantId, payload);
      else if (kind === 'member') await api.addEmployee(tenantId, payload.userId);
      else if (kind === 'remove-member') await api.deactivate(tenantId, memberId);
      closeModal(true);
      toast(({ 'product-edit': 'Ürün kartı ve fiyatı kaydedildi.', 'product-status': 'Ürün durumu güncellendi.', 'party-contact': 'Cari iletişim bilgileri kaydedildi.', expense: 'Gider kaydedildi. Hesap bakiyesi güncellendi.', transfer: 'Transfer kaydedildi. İki hesabın bakiyesi güncellendi.', account: 'Hesap ve açılış bakiyesi kaydedildi.', 'product-barcode': 'Ürün barkodu kaydedildi.', 'stock-threshold': 'Minimum stok seviyesi kaydedildi.', 'stock-count': 'Stok sayımı kaydedildi. Stok miktarı güncellendi.', 'supplier-refund': 'Tedarikçiden para iadesi kaydedildi. Hesap ve cari bakiye güncellendi.', 'purchase-return': 'Alış iadesi kaydedildi. Stok ve tedarikçi bakiyesi güncellendi.', 'supplier-payment': 'Tedarikçi ödemesi kaydedildi. Kalan borç güncellendi.', refund: 'Para iadesi kaydedildi. Müşteriye geri ödenecek tutar güncellendi.', return: 'Satış iadesi kaydedildi. Stok ve müşteri bakiyesi güncellendi.', payment: 'Tahsilat kaydedildi. Kalan borç güncellendi.', sale: 'Satış kaydedildi. Stok ve müşteri borcu güncellendi.', receipt: 'Mal girişi kaydedildi. Stok ve tedarikçi borcu güncellendi.', product: 'Ürün kartı eklendi.', party: 'Cari kartı eklendi.', member: 'Çalışan ekibine eklendi.', 'remove-member': 'Çalışanın işletme erişimi kaldırıldı.' })[kind]);
      if (state.tenant?.tenantId === tenantId) { await refreshData(); if (kind === 'party-contact') { const party = await api.party(tenantId, memberId); openModal('party-details', party); } if (kind === 'expense' && postedExpenseId) await showExpenseDetails(postedExpenseId); if (kind === 'transfer' && postedTransferId) await showTransferDetails(postedTransferId); if (['payment', 'return', 'refund'].includes(kind)) await showSaleDetails(paymentSaleId); if (['supplier-payment', 'purchase-return', 'supplier-refund'].includes(kind)) await showReceiptDetails(supplierReceiptId); if (kind === 'stock-count') await showStockMovements(countProductId); if (['stock-threshold', 'product-barcode', 'product-edit', 'product-status'].includes(kind)) await showProductDetails(thresholdProductId); }
    }
  } catch (error) {
    if ((kind === 'login' || kind === 'register')) {
      if (kind === 'register' && state.authNotice) { render(); document.querySelector('form .form-error').textContent = error instanceof ApiError ? error.message : 'Giriş yapılamadı.'; }
      else errorNode.textContent = error instanceof ApiError ? error.message : 'İşlem tamamlanamadı.';
    } else if (!(await accessError(error))) {
      errorNode.textContent = error instanceof ApiError ? error.message : 'İşlem tamamlanamadı. Lütfen tekrar deneyin.';
      if (kind === 'party-contact' && error instanceof ApiError && error.code === 'party_changed') { setFormBusy(form, false); toast(error.message, true); await refreshData(); await showPartyContact(memberId); }
      if (['product-barcode', 'product-edit', 'product-status'].includes(kind) && error instanceof ApiError && error.code === 'product_changed') {
        setFormBusy(form, false); toast(error.message, true); await refreshData(); const latest = await api.product(tenantId, thresholdProductId); openModal(kind, latest);
      }
      if (kind === 'stock-threshold' && error instanceof ApiError && error.code === 'product_changed') {
        setFormBusy(form, false); toast(error.message, true); await refreshData(); await showStockThreshold(thresholdProductId);
      }
      if (kind === 'stock-count' && error instanceof ApiError && error.code === 'stock_changed') {
        setFormBusy(form, false); toast(error.message, true); await refreshData(); await showStockCount(countProductId);
      }
      if (kind === 'supplier-refund' && error instanceof ApiError && error.code === 'supplier_refund_exceeds_due') {
        closeModal(true); await showReceiptDetails(supplierReceiptId); toast(error.message, true);
      }
      if (kind === 'purchase-return' && error instanceof ApiError && ['purchase_return_exceeds_quantity', 'insufficient_stock'].includes(error.code)) {
        closeModal(true); await showReceiptDetails(supplierReceiptId); toast(error.message, true);
      }
      if (['return', 'refund'].includes(kind) && error instanceof ApiError && ['return_exceeds_quantity', 'purchase_return_exceeds_quantity', 'refund_exceeds_due'].includes(error.code)) {
        toast(error.message, true); await refreshData(); await showSaleDetails(paymentSaleId);
      }
      if (['payment', 'supplier-payment'].includes(kind) && error instanceof ApiError && ['payment_exceeds_remaining', 'supplier_payment_exceeds_remaining'].includes(error.code)) {
        try {
          const updated = await (kind === 'supplier-payment' ? api.supplierPayments(tenantId, supplierReceiptId) : api.salePayments(tenantId, paymentSaleId));
          state.modalItem.remainingAmount = updated.remainingAmount;
          const remaining = form.querySelector(kind === 'supplier-payment' ? '#supplier-payment-remaining' : '#payment-remaining'); if (remaining) remaining.textContent = money(updated.remainingAmount);
        } catch { /* İlk işlem hatasını koru; yeniden açma güncel bakiyeyi getirir. */ }
      }
      if (error instanceof ApiError && error.status === 409 && kind === 'product') errorNode.textContent = 'Bu ürün kodu veya barkod zaten kullanılıyor. Farklı bir değer girin.';
      if (error instanceof ApiError && error.status === 404 && kind === 'member') errorNode.textContent = 'Bu kullanıcı koduyla bir hesap bulunamadı. Kodu kontrol edin.';
    }
  } finally {
    setFormBusy(form, false);
    if (['receipt', 'sale', 'payment', 'return', 'refund', 'supplier-payment', 'purchase-return', 'supplier-refund', 'stock-count', 'account', 'transfer', 'expense'].includes(kind) && pendingReceipt(kind) && form.isConnected) {
      form.querySelectorAll('input,select,[data-action=add-receipt-line],[data-action=remove-receipt-line]').forEach(x => { x.disabled = true; });
      errorNode.textContent += ' Önceki isteğin sonucu doğrulanmadı. Tekrar kaydettiğinde aynı isteğin sonucunu kontrol edeceğiz.';
    }
  }
});

const barcodeCamera = new BarcodeCamera();
let barcodeLookup = 0;
let barcodeAbort = null;
function barcodeStatus(message) { const status = modal.querySelector('#barcode-status'); if (status) status.textContent = message; }
function barcodeBusy(form, busy) {
  form.dataset.barcodeBusy = String(busy);
  form.querySelectorAll('#sale-barcode,[data-action=barcode-find],[data-action=barcode-camera],button[type=submit]').forEach(x => x.disabled = busy);
}
function stopSaleBarcode() {
  const wasScanning = !!barcodeCamera.video;
  barcodeLookup++; barcodeAbort?.abort(); barcodeAbort = null; barcodeCamera.stop();
  if (wasScanning) barcodeStatus('Kamera kapatıldı. Yeniden açabilir veya barkodu elle girebilirsiniz.');
  const form = modal.querySelector('[data-form=sale]');
  if (form && form.dataset.busy !== 'true') barcodeBusy(form, false);
}
async function startSaleCamera() {
  const form = modal.querySelector('[data-form=sale]'), tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!form || form.dataset.busy === 'true' || form.dataset.barcodeBusy === 'true' || pendingReceipt('sale')) return;
  const cameraButton = form.querySelector('[data-action=barcode-camera]'), region = form.querySelector('#barcode-camera-region');
  cameraButton.disabled = true; cameraButton.setAttribute('aria-expanded', 'true'); region.hidden = false;
  const current = () => modal.open && modal.dataset.kind === 'sale' && form.isConnected && state.tenant?.tenantId === tenantId && state.loadEpoch === epoch && isOwner(state) && form.dataset.busy !== 'true';
  await barcodeCamera.start(form.querySelector('#barcode-video'), {
    isCurrent: current,
    onStatus: message => { if (current()) barcodeStatus(message); },
    onStop: () => { region.hidden = true; cameraButton.setAttribute('aria-expanded', 'false'); if (form.dataset.busy !== 'true' && form.dataset.barcodeBusy !== 'true') cameraButton.disabled = false; },
    onCode: code => { if (current()) { form.querySelector('#sale-barcode').value = code; void addSaleBarcode(); } }
  });
  // Unsupported contexts return before a stream is created.
  if (current() && !barcodeCamera.video) { region.hidden = true; cameraButton.disabled = false; cameraButton.setAttribute('aria-expanded', 'false'); }
}
async function addSaleBarcode() {
  const form = modal.querySelector('[data-form=sale]'), tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!form || !tenantId || !isOwner(state) || form.dataset.busy === 'true' || form.dataset.barcodeBusy === 'true' || pendingReceipt('sale')) return;
  const input = form.querySelector('#sale-barcode'), code = input.value.trim();
  if (!code || code.length > 128) { barcodeStatus('1–128 karakter arasında bir barkod girin.'); input.focus(); return; }
  barcodeCamera.stop();
  const token = ++barcodeLookup;
  barcodeAbort?.abort(); barcodeAbort = new AbortController();
  barcodeBusy(form, true); barcodeStatus('Barkod aranıyor…');
  const current = () => token === barcodeLookup && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale' && form.isConnected && isOwner(state);
  try {
    const product = await api.productByBarcode(tenantId, code, barcodeAbort.signal);
    if (!current()) return;
    const rows = [...form.querySelectorAll('[data-receipt-line]')];
    const matching = rows.filter(row => row.querySelector('[name=productId]').value === product.id);
    let row;
    if (matching.length === 1) {
      row = matching[0];
      const quantity = row.querySelector('[name=quantity]'), value = Number(quantity.value.replace(',', '.'));
      if (!/^[0-9]+([.,][0-9]{1,4})?$/.test(quantity.value) || !Number.isFinite(value) || value <= 0 || value + 1 > 1000000)
        throw new Error('Bu ürünün miktarını kontrol edin. Miktar artırılamadı.');
      quantity.value = String(Math.round((value + 1) * 10000) / 10000);
    } else {
      row = rows.find(x => !x.querySelector('[name=productId]').value && !x.querySelector('[name=unitPrice]').value && x.querySelector('[name=quantity]').value === '1');
      if (!row) {
        if (rows.length >= 100) throw new Error('Bir satışta en fazla 100 ürün satırı olabilir.');
        form.querySelector('#receipt-lines').insertAdjacentHTML('beforeend', receiptRow(state, ++receiptRowIndex, true));
        row = form.querySelector('[data-receipt-line]:last-child');
      }
      const select = row.querySelector('[name=productId]');
      if (![...select.options].some(option => option.value === product.id)) select.add(new Option(`${product.sku} · ${product.name}`, product.id));
      select.value = product.id;
      row.querySelector('[name=unitPrice]').value = product.unitPrice;
      row.querySelector('[name=taxRate]').value = product.taxRate;
      row.querySelector('[name=priceMode]').value = product.priceMode;
    }
    const index = state.products.findIndex(x => x.id === product.id);
    if (index < 0) state.products.push(product); else state.products[index] = product;
    let hint = row.querySelector('.stock-hint');
    if (!hint) { hint = document.createElement('p'); hint.className = 'stock-hint muted small'; row.append(hint); }
    hint.textContent = product.kind === 'Stock' ? `Mevcut stok: ${product.stockQuantity ?? 0} ${product.unit}` : 'Hizmet · stoktan düşmez';
    previewReceipt(); input.value = '';
    barcodeStatus(`${product.sku} · ${product.name}: ${matching.length === 1 ? 'miktar 1 artırıldı' : `1 ${product.unit} eklendi`}. Satışı kaydetmeden önce kontrol edin.`);
  } catch (error) {
    if (!current() || await accessError(error)) return;
    barcodeStatus(error instanceof ApiError && error.status === 404 ? 'Bu barkodla aktif ürün bulunamadı. Ürün kartındaki barkodu kontrol edin veya listeden ürün seçin.' : error.message);
  } finally {
    if (current()) { barcodeAbort = null; barcodeBusy(form, false); input.focus(); }
  }
}
document.addEventListener('keydown', event => {
  if (event.target.id === 'sale-barcode' && event.key === 'Enter') { event.preventDefault(); event.stopPropagation(); if (!event.isComposing && !event.repeat) void addSaleBarcode(); }
});
document.addEventListener('visibilitychange', () => { if (document.hidden) stopSaleBarcode(); });
window.addEventListener('pagehide', stopSaleBarcode);
window.addEventListener('pagehide', clearSaleFile);

let receiptRowIndex = 0;
const pendingReceipts = new Map();
function pendingKey(kind = 'receipt') { return state.user && state.tenant ? `islek.${kind === 'reminder' ? 'pendingReminder' : kind === 'sale-due-date' ? 'pendingSaleDueDate' : kind === 'sale-share' ? 'pendingSaleShare' : kind === 'expense' ? 'pendingExpense' : kind === 'transfer' ? 'pendingTransfer' : kind === 'account' ? 'pendingAccount' : kind === 'stock-count' ? 'pendingStockCount' : kind === 'supplier-refund' ? 'pendingSupplierRefund' : kind === 'purchase-return' ? 'pendingPurchaseReturn' : kind === 'supplier-payment' ? 'pendingSupplierPayment' : kind === 'refund' ? 'pendingRefund' : kind === 'return' ? 'pendingReturn' : kind === 'payment' ? 'pendingPayment' : kind === 'sale' ? 'pendingSale' : 'pendingReceipt'}.${state.user.userId}.${state.tenant.tenantId}` : null; }
function pendingReceipt(kind = 'receipt') {
  const key = pendingKey(kind); if (!key) return null;
  if (pendingReceipts.has(key)) return pendingReceipts.get(key);
  try { const value = JSON.parse(sessionStorage.getItem(key) || 'null'); if (value?.key && (kind === 'reminder' ? value.saleId && [1, 7, 30].includes(value.payload?.days) : kind === 'sale-due-date' ? value.saleId && Number.isInteger(value.payload?.expectedRevision) && typeof value.payload?.reason === 'string' : kind === 'sale-share' ? value.saleId && [1, 7, 30].includes(value.payload?.days) : kind === 'expense' ? value.payload?.accountId && typeof value.payload?.amount === 'number' && typeof value.payload?.description === 'string' : kind === 'transfer' ? value.payload?.sourceAccountId && value.payload?.targetAccountId && typeof value.payload?.amount === 'number' : kind === 'account' ? typeof value.payload?.openingBalance === 'number' && typeof value.payload?.code === 'string' : kind === 'stock-count' ? value.productId && typeof value.payload?.countedQuantity === 'number' : ['supplier-payment', 'supplier-refund'].includes(kind) ? value.receiptId && typeof value.payload?.amount === 'number' : ['payment', 'refund'].includes(kind) ? value.saleId && typeof value.payload?.amount === 'number' : Array.isArray(value?.payload?.lines) && (kind !== 'return' || value.saleId) && (kind !== 'purchase-return' || value.receiptId))) { pendingReceipts.set(key, value); return value; } } catch { /* Depolama kapalı olabilir. */ }
  return null;
}
function savePendingReceipt(value, kind = 'receipt') {
  const key = pendingKey(kind); if (!key) return;
  pendingReceipts.set(key, value);
  try { if (value) sessionStorage.setItem(key, JSON.stringify(value)); else sessionStorage.removeItem(key); } catch { /* Bellekteki anahtar aynı oturumda korunur. */ }
}
function previewStockCount() {
  const region = modal.querySelector('#count-preview'); const input = modal.querySelector('[name=countedQuantity]');
  if (!region || !input) return;
  const quantity = Number(input.value.replace(',', '.')); const difference = Math.round((quantity - state.modalItem.systemQuantity) * 10000) / 10000;
  const format = value => new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 4 }).format(value);
  region.textContent = Number.isFinite(difference) ? `${difference === 0 ? 'Fark yok' : `${format(Math.abs(difference))} ${state.modalItem.unit} ${difference < 0 ? 'eksik' : 'fazla'}`} · Kayıt sonrası stok: ${format(quantity)} ${state.modalItem.unit}` : 'Sayılan miktarı girin.';
}

function previewReceipt() {
  const region = modal.querySelector('#receipt-preview'); if (!region) return;
  let total = 0;
  modal.querySelectorAll('[data-receipt-line]').forEach(row => {
    const value = name => row.querySelector(`[name=${name}]`).value;
    const amount = Math.round(Number(value('quantity').replace(',', '.')) * Number(value('unitPrice').replace(',', '.')) * 100) / 100;
    total += value('priceMode') === 'TaxInclusive' ? amount : amount + Math.round(amount * Number(value('taxRate'))) / 100;
  });
  region.textContent = `${modal.dataset.kind === 'sale' ? 'Müşteriye' : 'Tedarikçiye'} eklenecek tahmini borç: ${money(Number.isFinite(total) ? total : 0)}`;
}
boot();
