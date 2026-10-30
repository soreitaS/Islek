import { whatsappTextUrl, canShareFile } from './whatsapp.js';
import { DraftStore, DraftConflict } from './sale-drafts.js';
import { captureSaleForm, catalogSnapshot, meaningful, draftReview } from './sale-draft-ui.js';
import { amountCents, centsText, saleTotalCents } from './sale-totals.js';
import { api, ApiError } from './api.js';
import { icon } from './icons.js';
import { BarcodeCamera } from './barcode-camera.js';
import { escape, renderAuth, renderChooser, renderShell, renderResults, renderModal, renderBootError, isOwner, canSell, canCollect, canCredit, canReturn, canRefund, canPrice, discountLimit, receiptRow, checkoutPaymentRow, money } from './views.js';

let saleDraftSession = null;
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
  if ((['members', 'receipts', 'accounts', 'expenses'].includes(state.page) && !isOwner(state)) || (state.page === 'sales' && !canSell(state))) state.page = 'overview';
  state.pendingCollection = pendingReceipt('collection');
  state.pendingPartyOpening = pendingReceipt('party-opening');
  state.pendingCashCount = pendingReceipt('cash-count');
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
  let owner = isOwner(state);
  const expenseFilters = state.expenses?.filters || defaultExpenseFilters();
  state.dataStatus = 'loading';
  state.dataError = '';
  state.products = []; state.stockAlerts = null; state.receivables = null; state.accounts = null; state.expenses = null; state.parties = []; state.members = []; state.receipts = []; state.supplierBalances = []; state.sales = []; state.customerBalances = [];
  render();
  try {
    const memberships = await api.tenants();
    if (epoch !== state.loadEpoch || state.tenant?.tenantId !== tenantId) return;
    const current = memberships.find(x => x.tenantId === tenantId);
    if (!current) throw new ApiError(403, 'İşletme erişimin kaldırılmış.');
    state.tenants = memberships; state.tenant = current; owner = isOwner(state);
    const [products, parties, members, receipts, supplierBalances, sales, customerBalances, stockAlerts, accounts, expenseResult, receivables] = await Promise.all([
      api.products(tenantId), api.parties(tenantId), owner ? api.members(tenantId) : Promise.resolve([]),
      owner ? api.receipts(tenantId) : Promise.resolve([]), owner ? api.supplierBalances(tenantId) : Promise.resolve([]),
      canSell(state) ? api.sales(tenantId) : Promise.resolve([]), owner ? api.customerBalances(tenantId) : Promise.resolve([]), api.stockAlerts(tenantId, { limit: 5 }), owner ? api.accounts(tenantId) : Promise.resolve(null), owner ? api.businessExpenses(tenantId, expenseFilters) : Promise.resolve(null), owner ? api.saleReceivables(tenantId, { limit: 5 }) : Promise.resolve(null)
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
    if (updated) await enterTenant(updated);
    else render();
    toast('İşletme erişimin veya yetkin değişmiş. Güncel erişimlerin yüklendi.', true);
    return true;
  }
  return false;
}

function go(page, push = true) {
  stopSaleBarcode();
  if (!pageTitles[page] || ((['members', 'receipts', 'accounts', 'expenses'].includes(page) && !isOwner(state)) || (page === 'sales' && !canSell(state)))) page = 'overview';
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
    if (pending) modal.innerHTML = `<header class="modal-header"><div><h2 id="modal-title">${kind === 'expense' ? 'Gider' : kind === 'transfer' ? 'Transfer' : kind === 'account' ? 'Hesap açılışı' : kind === 'stock-count' ? 'Stok sayımı' : kind === 'supplier-refund' ? 'Tedarikçiden para iadesi' : kind === 'purchase-return' ? 'Alış iadesi' : kind === 'supplier-payment' ? 'Tedarikçi ödemesi' : kind === 'refund' ? 'Para iadesi' : kind === 'return' ? 'İade' : kind === 'payment' ? 'Tahsilat' : kind === 'sale' ? 'Satış' : 'Mal girişi'} sonucunu kontrol et</h2><p>Önceki isteğin sonucu henüz doğrulanmadı.</p></div></header><form data-form="${kind}"><div class="modal-body"><div class="form-error" role="alert"></div><p>Aynı işlemi güvenle tekrar göndererek sonucunu alabilirsin. İşlem ikinci kez kaydedilmez.</p><p>${kind === 'expense' ? `${escape(pending.accountCode)} · ${money(pending.payload.amount)} · ${escape(pending.payload.description)}` : kind === 'transfer' ? `${escape(pending.sourceCode)} → ${escape(pending.targetCode)} · ${money(pending.payload.amount)} · Komisyon: ${money(pending.payload.commissionAmount || 0)}` : kind === 'account' ? `${escape(pending.payload.code)} · ${money(pending.payload.openingBalance)}` : kind === 'stock-count' ? `${escape(pending.productName)} · Sayılan: ${escape(pending.payload.countedQuantity)}` : ['supplier-payment', 'supplier-refund'].includes(kind) ? `${escape(pending.receiptNumber)} · ${money(pending.payload.amount)}` : ['payment', 'refund'].includes(kind) ? `${escape(pending.saleNumber)} · ${money(pending.payload.amount)}` : `${escape(pending.payload.lines.length)} ürün satırı`} · ${escape(kind === 'account' ? pending.payload.openingDate : pending.payload.operationDate)}${kind === 'sale' ? pending.payload.immediatePayments ? ` · Karma ödeme · ${(pending.checkoutParts || pending.payload.immediatePayments).map(p => escape(`${({ Cash: 'Nakit', Card: 'Kart', Bank: 'Banka' })[p.method]} · ${p.accountCode || 'Seçilen hesap'} · ${money(p.amount)}`)).join(' / ')}` : pending.payload.immediatePayment ? ` · Peşin · ${escape(({ Cash: "Nakit", Card: "Kart", Bank: "Banka" })[pending.payload.immediatePayment.method] || pending.payload.immediatePayment.method)} · ${escape(pending.checkoutAccountCode || 'Seçilen hesap')}` : ` · Veresiye · Vade: ${escape(pending.payload.dueDate || 'Belirtilmedi')}` : ''}</p></div><footer class="modal-footer"><button class="button secondary" type="button" data-action="close-modal">Kapat</button><button class="button" type="submit">Kaydı kontrol et / tekrar dene</button></footer></form>`;
  }
  modal.showModal();
  if (kind === 'collection' && !item.pending) { const form=modal.querySelector('[data-form=collection]'); updatePaymentAccounts(form); previewCollection(form); }
  if (kind === 'party-opening' && !item.pending) updateOpeningForm(modal.querySelector('[data-form=party-opening]'), true);
  if (kind === 'sale') updateSaleCheckout(modal.querySelector('[data-form="sale"]'));
}
function closeModal(force = false) {
  if (!force && modal.dataset.busy === 'true') return;
  stopPriceMemory();
  captureCurrentDraft();
  saleDraftSession = null;
  stopSaleBarcode();
  clearSaleFile();
  if (modal.open) modal.close();
  modal.innerHTML = '';
  modal.dataset.busy = 'false';
  state.modalItem = null;
}
modal.addEventListener('cancel', event => { if (modal.dataset.busy === 'true') event.preventDefault(); else { captureCurrentDraft(); stopSaleBarcode(); } });
modal.addEventListener('close', () => { if (!modal.open && saleDraftSession) { captureCurrentDraft(); saleDraftSession = null; } if (!modal.open) clearSaleFile(); if (!modal.open) stopSaleBarcode(); if (!modal.open && modal.dataset.busy !== 'true') state.modalItem = null; });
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
  else if (isOwner(state) && action === 'cash-count') await showCashCount(button.dataset.id);
  else if (isOwner(state) && action === 'cash-count-pending') await showCashCount(pendingReceipt('cash-count')?.accountId);
  else if (isOwner(state) && action === 'cash-count-day') await showCashCount(state.modalItem.preview.accountId, button.dataset.date);
  else if (isOwner(state) && ['cash-count-prev','cash-count-next'].includes(action)) {
    const item = state.modalItem;
    await showCashCount(item.preview.accountId, item.preview.date, Math.max(0, item.history.offset + (action === 'cash-count-next' ? item.history.limit : -item.history.limit)));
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
  else if (isOwner(state) && action === 'customer-collection') await showCollection(state.modalItem.id);
  else if (isOwner(state) && action === 'collection-pending') await showCollection(pendingReceipt('collection')?.customerId);
  else if (isOwner(state) && action === 'collection-again') await showCollection(button.dataset.customer);
  else if (isOwner(state) && action === 'collection-details') await showCollectionDetails(button.dataset.customer,button.dataset.id);
  else if (isOwner(state) && action === 'collection-auto') autoCollection();
  else if (isOwner(state) && ['collection-prev','collection-next'].includes(action)) {
    const item=state.modalItem; await showCollection(item.party.id,Math.max(0,item.history.offset+(action==='collection-next'?item.history.limit:-item.history.limit)));
  }
  else if (isOwner(state) && action === 'party-opening') await showPartyOpening(state.modalItem.id);
  else if (isOwner(state) && action === 'party-opening-pending') await showPartyOpening(pendingReceipt('party-opening')?.partyId);
  else if (isOwner(state) && action === 'opening-statement') await showStatement(state.modalItem.party.id);
  else if (isOwner(state) && ['party-opening-prev','party-opening-next'].includes(action)) {
    const item = state.modalItem;
    await showPartyOpening(item.party.id, Math.max(0, item.data.offset + (action === 'party-opening-next' ? item.data.limit : -item.data.limit)));
  }
  else if (isOwner(state) && action === 'party-contact') await showPartyContact(state.modalItem.id);
  else if (isOwner(state) && action === 'party-statement') await showStatement(state.modalItem.id);
  else if (isOwner(state) && action === 'statement-clear') await showStatement(state.modalItem.party.id);
  else if (isOwner(state) && action === 'statement-retry') await showStatement(state.modalItem.party.id, state.modalItem.filters);
  else if (isOwner(state) && (action === 'statement-prev' || action === 'statement-next')) {
    const item = state.modalItem;
    await showStatement(item.party.id, { ...item.filters, offset: Math.max(0, item.result.offset + (action === 'statement-next' ? item.result.limit : -item.result.limit)) });
  }
  else if (canSell(state) && ['add-checkout-part', 'remove-checkout-part', 'checkout-fill-rest'].includes(action)) {
    const form = button.closest('[data-form=sale]'); if (!form || form.dataset.busy === 'true') return;
    if (action === 'add-checkout-part') {
      if (form.querySelectorAll('[data-checkout-part]').length >= 10) { toast('En fazla 10 ödeme satırı ekleyebilirsiniz.', true); return; }
      form.querySelector('[data-checkout-parts]').insertAdjacentHTML('beforeend', checkoutPaymentRow(++checkoutRowIndex));
    } else if (action === 'remove-checkout-part') {
      if (form.querySelectorAll('[data-checkout-part]').length > 1) button.closest('[data-checkout-part]').remove();
    } else {
      const row = button.closest('[data-checkout-part]'), total = currentSaleTotal(form);
      if (total === null) { toast('Önce ürün miktar, fiyat ve iskontolarını kontrol edin.', true); return; }
      const other = [...form.querySelectorAll('[data-checkout-part]')].filter(x => x !== row).reduce((sum, x) => sum + (amountCents(x.querySelector('[name=splitAmount]').value) ?? 0n), 0n);
      row.querySelector('[name=splitAmount]').value = centsText(total > other ? total - other : 0n);
    }
    updateSaleCheckout(form);
  }
  else if (canSell(state) && action === 'sale-drafts') await showSaleDrafts();
  else if (canSell(state) && action === 'fresh-sale') { clearDraftBackup(draftStore()); await showSaleForm({ fresh: true }); }
  else if (canSell(state) && action === 'open-sale-draft') await showSaleForm({ id: button.dataset.id });
  else if (canSell(state) && action === 'hold-sale-draft') await holdSaleDraft();
  else if (canSell(state) && action === 'discard-sale-draft') await discardSaleDraft();
  else if (canSell(state) && action === 'delete-sale-draft') {
    if (pendingReceipt('sale')?.key === button.dataset.id) { toast('Önce satış sonucunu doğrulayın.', true); return; }
    try { await draftStore().remove(button.dataset.id, Number(button.dataset.revision)); clearDraftBackup(draftStore(), button.dataset.id); await showSaleDrafts(); }
    catch (error) { toast(error.message, true); }
  }
  else if (canSell(state) && action === 'draft-current-prices') {
    const form = modal.querySelector('[data-form=sale]');
    form?.querySelectorAll('[data-receipt-line]').forEach(row => {
      const p = state.products.find(p => p.id === row.querySelector('[name=productId]').value && p.isActive); if (!p) return;
      for (const key of ['unitPrice','taxRate','priceMode']) row.querySelector(`[name=${key}]`).value = p[key];
      row.dataset.draftCatalog = JSON.stringify(catalogSnapshot(p));
    });
    previewReceipt();
  }
  else if (canSell(state) && action === 'repeat-sale') await repeatSaleAsDraft(button);
  else if (canSell(state) && action === 'retry-last-price') await refreshRowPrice(button.closest('[data-receipt-line]'));
  else if (canSell(state) && action === 'use-last-price') useLastCustomerPrice(button.closest('[data-receipt-line]'));
  else if (canSell(state) && action === 'new-sale') await showSaleForm();
  else if (canSell(state) && action === 'sale-file-share') showSaleFileShare();
  else if (canSell(state) && action === 'prepare-sale-file') await prepareSaleFile(button.dataset.format);
  else if (canSell(state) && action === 'share-sale-file') await shareSaleFile();
  else if (canSell(state) && action === 'file-whatsapp') window.open(whatsappTextUrl(state.modalItem.caption || 'Satış özeti', state.modalItem.phone), '_blank', 'noopener,noreferrer');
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
  else if (canSell(state) && action === 'barcode-find') await addSaleBarcode();
  else if (canSell(state) && action === 'barcode-camera') await startSaleCamera();
  else if (canSell(state) && action === 'barcode-stop') { barcodeCamera.stop(); barcodeStatus('Kamera kapatıldı. Barkodu elle girebilirsiniz.'); }
  else if (isOwner(state) && action === 'sale-due-date') await showSaleDueDate(button.dataset.id || state.modalItem?.id);
  else if (canSell(state) && action === 'sale-details') await showSaleDetails(button.dataset.id, button);
  else if (isOwner(state) && action === 'sale-shares') await showSaleShares(state.modalItem?.id || pendingReceipt('sale-share')?.saleId);
  else if (isOwner(state) && action === 'sale-shares-retry') await showSaleShares(state.modalItem.id);
  else if (isOwner(state) && action === 'revoke-sale-share') await revokeSaleShare(button.dataset.id);
  else if (isOwner(state) && action === 'copy-sale-share') await copySaleShare(button);
  else if (canRefund(state) && action === 'new-refund') await showMoneyForm('refund');
  else if (canReturn(state) && action === 'new-return') openModal('return', state.modalItem);
  else if (canCollect(state) && action === 'new-payment') await showMoneyForm('payment');
  else if (isOwner(state) && action === 'new-receipt') openModal('receipt');
  else if (isOwner(state) && action === 'receipt-details') await showReceiptDetails(button.dataset.id, button);
  else if (isOwner(state) && action === 'new-supplier-refund') await showSupplierRefundForm();
  else if (isOwner(state) && action === 'new-supplier-payment') await showMoneyForm('supplier-payment');
  else if (canSell(state) && action === 'add-receipt-line') {
    const region = modal.querySelector('#receipt-lines');
    if (region && region.children.length < 100) region.insertAdjacentHTML('beforeend', receiptRow(state, ++receiptRowIndex, modal.dataset.kind === 'sale'));
  }
  else if (canSell(state) && action === 'remove-receipt-line') {
    if (modal.querySelectorAll('[data-receipt-line]').length > 1) { button.closest('[data-receipt-line]').remove(); previewReceipt(); }
  }
  else if (isOwner(state) && action === 'card-export') await exportCards(button);
  else if (isOwner(state) && action === 'card-import') openModal('card-import', { kind: state.page, pending: pendingCardImport(state.page) });
  else if (isOwner(state) && action === 'new-product') openModal('product');
  else if (isOwner(state) && action === 'new-party') openModal('party');
  else if (isOwner(state) && action === 'new-member') openModal('member');
  else if (action === 'product-details') await showProductDetails(button.dataset.id);
  else if (action === 'party-details') { const item = state.parties.find(item => item.id === button.dataset.id); if (item) openModal('party-details', item); }
  else if (isOwner(state) && action === 'member-permissions') await showMemberPermissions(button.dataset.id);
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
async function showSaleForm(options = {}) {
  const tenantId = state.tenant?.tenantId, epoch = state.loadEpoch;
  if (!tenantId || !canSell(state)) return;
  if (pendingReceipt('sale')) { openModal('sale', { availableAccounts: [] }); return; }
  try {
    const store = draftStore(), backup = !options.fresh && !options.id ? readDraftBackup(store) : null;
    const id = options.id || backup?.id;
    const draft = id ? store.get(id) : null;
    if (id) {
      try {
        const posted = await api.sale(tenantId, id);
        if (state.tenant?.tenantId !== tenantId || state.loadEpoch !== epoch) return;
        await store.complete(id); clearDraftBackup(store, id); toast('Bu sepet zaten satılmış. Mevcut satış açıldı.'); await refreshData(); await showSaleDetails(posted.id); return;
      } catch (error) { if (!(error instanceof ApiError && error.status === 404)) throw error; }
      if (!draft && (!backup || backup.revision > 0 || store.read().completed.includes(id))) { clearDraftBackup(store, id); toast('Sepet silinmiş veya kapanmış. Güncel listeyi kontrol edin.', true); await showSaleDrafts(); return; }
    }
    const accounts = []; let offset = 0;
    while (canCollect(state) || canRefund(state)) {
      const page = await api.saleAccounts(tenantId, offset); accounts.push(...page.entries);
      if (!page.hasMore) break; offset += page.limit;
    }
    const [products, parties] = await Promise.all([api.products(tenantId), api.parties(tenantId)]);
    if (state.tenant?.tenantId === tenantId && state.loadEpoch === epoch) {
      state.products = products; state.parties = parties;
      const latest = id ? store.get(id) : null;
      if (id && !latest && (draft || store.read().completed.includes(id))) { clearDraftBackup(store, id); toast('Sepet artık mevcut değil. Güncel listeyi kontrol edin.', true); await showSaleDrafts(); return; }
      if (options.repeatTemplate && !options.repeatCurrent?.()) return;
      openModal('sale', { availableAccounts: accounts, draftId: id });
      const form = modal.querySelector('[data-form=sale]');
      if (form) { initialiseDraft(form, store, latest, backup); if (options.repeatTemplate) await seedRepeatDraft(form, options.repeatTemplate); refreshAllPrices(form); }
    }
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
let checkoutRowIndex = 0;
function updateSaleCheckout(form) {
  if (!form?.isConnected || !modal.contains(form) || !form.elements.settlement) return;
  const general = form.elements.customerId.value === 'general';
  const busy = form.dataset.busy === 'true';
  if (general) form.elements.settlement.value = 'Immediate';
  else if (form.dataset.general === 'true') form.elements.settlement.value = 'Credit';
  form.dataset.general = String(general);
  form.elements.settlement.disabled = general || busy;
  if (!canCredit(state)) form.elements.settlement.value = 'Immediate';
  if (!canCollect(state)) form.elements.settlement.value = 'Credit';
  form.elements.settlement.querySelector('[value=Credit]').disabled = !canCredit(state);
  form.elements.settlement.querySelector('[value=Immediate]').disabled = !canCollect(state);
  const immediate = form.elements.settlement.value === 'Immediate';
  const payment = form.querySelector('[data-sale-payment]'); payment.hidden = !immediate;
  const split = immediate && form.elements.splitPayment.checked;
  form.elements.splitPayment.disabled = !immediate || busy;
  form.querySelector('[data-single-checkout]').hidden = split;
  form.querySelector('[data-split-checkout]').hidden = !split;
  if (split && !form.querySelector('[data-checkout-part]')) {
    form.querySelector('[data-checkout-parts]').innerHTML = checkoutPaymentRow(++checkoutRowIndex) + checkoutPaymentRow(++checkoutRowIndex, 'Card');
  }
  form.elements.method.disabled = !immediate || split || busy;
  form.elements.accountId.disabled = !immediate || split || busy;
  form.elements.accountId.required = immediate && !split;
  form.elements.dueDate.disabled = immediate || busy;
  if (immediate) form.elements.dueDate.value = '';
  form.querySelector('[data-sale-due-date]').hidden = immediate;
  if (immediate && !split) updatePaymentAccounts(form);
  form.querySelectorAll('[name=splitAmount]').forEach(x => x.setCustomValidity(''));
  const accounts = state.modalItem?.availableAccounts || [];
  let minimum = '2000-01-01';
  if (immediate && !split) minimum = accounts.find(x => x.id === form.elements.accountId.value)?.openingDate || minimum;
  form.querySelectorAll('[data-checkout-part]').forEach(row => {
    row.querySelectorAll('input, select, button').forEach(input => { input.disabled = !split || busy; });
    const method = row.querySelector('[name=splitMethod]').value, kind = method === 'Cash' ? 'Cash' : method === 'Card' ? 'Pos' : 'Bank';
    const select = row.querySelector('[name=splitAccountId]'), selected = select.value;
    const matching = accounts.filter(x => x.kind === kind);
    select.innerHTML = '<option value="">Hesap seçin</option>' + matching.map(x => `<option value="${escape(x.id)}">${escape(x.code)} · ${escape(x.name)}</option>`).join('');
    if (matching.some(x => x.id === selected)) select.value = selected;
    row.querySelector('[data-part-hint]').textContent = matching.length ? '' : 'Bu yöntem için önce Kasa ve banka bölümünde hesap oluşturun.';
    const date = matching.find(x => x.id === select.value)?.openingDate;
    if (split && date && date > minimum) minimum = date;
  });
  form.elements.operationDate.min = minimum;
  form.querySelector('[data-checkout-hint]').textContent = form.elements.accountId.options.length < 2
    ? 'Bu yöntem için hesap yok. Önce Kasa ve banka bölümünde uygun bir hesap oluşturun.'
    : 'Nakit → kasa; kart → POS; banka → banka hesabı. İşlem tarihi hesabın açılışından önce olamaz.';
  applySalePermissions(form);
  previewReceipt();
}

async function showMoneyForm(kind) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !(kind === 'payment' ? canCollect(state) : kind === 'refund' ? canRefund(state) : isOwner(state))) return;
  const item = state.modalItem; if (!item) return;
  if (pendingReceipt(kind)) { openModal(kind, item); return; }
  const origin = modal.dataset.kind;
  const button = modal.querySelector(`[data-action="${kind === 'refund' ? 'new-refund' : kind === 'payment' ? 'new-payment' : 'new-supplier-payment'}"]`);
  if (button) button.disabled = true;
  try {
    const accounts = []; let offset = 0;
    while (canCollect(state) || canRefund(state)) {
      const page = await api.saleAccounts(tenantId, offset); accounts.push(...page.entries);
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
  const accounts = (state.modalItem?.availableAccounts || []).filter(x => x.kind === kind);
  select.innerHTML = '<option value="">Hesap seçin</option>' + accounts.map(x => `<option value="${escape(x.id)}">${escape(x.code)} · ${escape(x.name)} ${typeof x.balance === 'number' ? '(' + escape(money(x.balance)) + ')' : ''}</option>`).join('');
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
  const source = state.modalItem; if (!source || !canSell(state)) return;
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
  if (!id || !canSell(state)) return;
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

document.addEventListener('change', event => { if (event.target.form?.dataset.form === 'sale' && ['customerId', 'settlement', 'method', 'accountId', 'splitPayment', 'splitMethod', 'splitAccountId'].includes(event.target.name)) updateSaleCheckout(event.target.form); if (event.target.form?.dataset.form === 'expense' && event.target.name === 'accountId') { const account = state.modalItem?.availableAccounts.find(x => x.id === event.target.value); event.target.form.elements.operationDate.min = account?.openingDate || '2000-01-01'; } if (event.target.matches('[name=method]')) updatePaymentAccounts(event.target.form); if (event.target.form?.dataset.form === 'transfer') updateTransferAccounts(event.target.form); });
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
  event.target.closest('[data-receipt-line]')?.querySelector('[name=discountValue]')?.setCustomValidity('');
  if (event.target.form?.dataset.form === 'sale') event.target.form.querySelectorAll('[name=splitAmount]').forEach(x => x.setCustomValidity(''));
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
  if (event.target.matches('[data-receipt-line] [name=discountKind]')) updateLineDiscount(event.target.closest('[data-receipt-line]'));
  if (event.target.matches('[data-receipt-line] [name=productId]')) {
    const product = state.products.find(x => x.id === event.target.value);
    if (product) {
      const row = event.target.closest('[data-receipt-line]');
      row.dataset.draftCatalog = JSON.stringify(catalogSnapshot(product));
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
  if (kind === 'member-permissions') {
    const cashier = text('role') === 'Cashier';
    return { role: text('role'), version: state.modalItem.version, reason: text('reason'),
      ...Object.fromEntries(['canCollectPayments','canSellOnCredit','canReturnSales','canRefundSales','canChangeSalePrices'].map(k => [k, cashier && data.has(k)])),
      maxDiscountPercent: cashier ? Number(text('maxDiscountPercent')) : 0 };
  }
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
    if (kind === 'sale' && (!validateDraftReview(form) || !validateSalePermissions(form))) return null;
    const lines = [...form.querySelectorAll('[data-receipt-line]')].map(row => {
      const value = name => row.querySelector(`[name=${name}]`).value;
      return { productId: value('productId'), quantity: Number(value('quantity').replace(',', '.')), unitPrice: Number(value('unitPrice').replace(',', '.')), taxRate: Number(value('taxRate')), priceMode: value('priceMode'), ...(kind === 'sale' ? { discountKind: value('discountKind'), discountValue: value('discountKind') === 'None' ? 0 : Number(value('discountValue').replace(',', '.')), discountReason: value('discountKind') === 'None' ? null : value('discountReason').trim() } : {}) };
    });
    if (lines.some(x => !Number.isFinite(x.quantity) || x.quantity <= 0 || x.quantity > 1000000 || !Number.isFinite(x.unitPrice) || x.unitPrice < 0 || x.unitPrice > 1000000000)) {
      const input = form.querySelector('[name=quantity]'); input.setCustomValidity('Miktar 0’dan büyük ve en fazla 1.000.000; fiyat en fazla 1.000.000.000 olmalıdır.'); return null;
    }
    if (kind === 'sale') {
      const invalidIndex = lines.findIndex(x => x.discountKind !== 'None' && (!Number.isFinite(x.discountValue) || x.discountValue <= 0 || Math.round(x.discountValue * 100) / 100 !== x.discountValue ||
        (x.discountKind === 'Percentage' ? x.discountValue > 100 : x.discountValue > Math.round(x.quantity * x.unitPrice * 100) / 100) || !x.discountReason));
      if (invalidIndex >= 0) {
        const row = form.querySelectorAll('[data-receipt-line]')[invalidIndex];
        row.querySelector(lines[invalidIndex].discountReason ? '[name=discountValue]' : '[name=discountReason]').setCustomValidity('Geçerli iskonto ve neden girin. Yüzde en fazla 100; tutar satır toplamını aşamaz.'); return null;
      }
    }
    if (kind === 'sale' && text('dueDate') && text('dueDate') < text('operationDate')) { form.elements.dueDate.setCustomValidity('Vade tarihi satış tarihinden önce olamaz.'); return null; }
    const general = kind === 'sale' && text('customerId') === 'general';
    const immediate = kind === 'sale' && (general || text('settlement') === 'Immediate');
    const split = immediate && form.elements.splitPayment.checked;
    if (immediate && !split && !text('accountId')) { form.elements.accountId.setCustomValidity('Tahsilat hesabını seçin.'); return null; }
    let immediatePayments = null;
    if (split) {
      const parts = [...form.querySelectorAll('[data-checkout-part]')];
      const cents = parts.map(row => amountCents(row.querySelector('[name=splitAmount]').value));
      const invalid = cents.findIndex(x => x === null || x <= 0n || x > 100000000000n);
      if (invalid >= 0) { parts[invalid].querySelector('[name=splitAmount]').setCustomValidity('Pozitif, en fazla 1.000.000.000 TL ve iki ondalıklı tutar girin.'); return null; }
      const total = currentSaleTotal(form), sum = cents.reduce((a,b) => a + b, 0n);
      if (total === null || total <= 0n || sum !== total) {
        parts[0].querySelector('[name=splitAmount]').setCustomValidity('Ödemelerin toplamı indirimli satış tutarına eşit olmalıdır.'); return null;
      }
      immediatePayments = parts.map((row,index) => ({ accountId: row.querySelector('[name=splitAccountId]').value, method: row.querySelector('[name=splitMethod]').value, amount: Number(centsText(cents[index])) }));
    }
    return { [kind === 'sale' ? 'customerId' : 'supplierId']: general ? '00000000-0000-0000-0000-000000000000' : text(kind === 'sale' ? 'customerId' : 'supplierId'), operationDate: text('operationDate'), reference: text('reference') || null, lines, ...(kind === 'sale' ? { dueDate: immediate ? null : text('dueDate') || null, useGeneralCustomer: general, immediatePayment: immediate && !split ? { accountId: text('accountId'), method: text('method') } : null, ...(split ? { immediatePayments } : {}) } : {}) };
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
  if (!busy && form.dataset.form === 'member-permissions') form.querySelector('[data-cashier-options]').disabled = form.elements.role.value !== 'Cashier';
  if (!busy && form.dataset.form === 'product') updateInitialStock(form);
  if (!busy && form.dataset.form === 'sale') { updateSaleCheckout(form); form.querySelectorAll('[data-receipt-line]').forEach(updateLineDiscount); }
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
  if (kind === 'collection') { await submitCollection(form); return; }
  if (kind === 'party-opening') { await submitPartyOpening(form); return; }
  if (kind === 'cash-count') { await submitCashCount(form); return; }
  if (kind === 'cash-count-filter') { if (modal.dataset.busy === 'true') return; if (form.reportValidity()) await showCashCount(state.modalItem.preview.accountId, form.elements.date.value); return; }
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
  if (kind === 'sale') captureCurrentDraft();
  setFormBusy(form, true);
  const postingDraft = kind === 'sale' && !pendingReceipt('sale') ? await flushCurrentDraft().catch(error => { errorNode.textContent = error.message; return false; }) : null;
  if (postingDraft === false) { setFormBusy(form, false); return; }
  let alreadyPostedSaleId = null;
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
      if (!tenantId || !({ sale: canSell(state), payment: canCollect(state), return: canReturn(state), refund: canRefund(state) }[kind] ?? isOwner(state))) throw new ApiError(403, 'Bu işlem için yetkin yok.');
      if (['receipt', 'sale', 'payment', 'return', 'refund', 'supplier-payment', 'purchase-return', 'supplier-refund', 'stock-count', 'account', 'transfer', 'expense'].includes(kind)) {
        const previousPending = pendingReceipt(kind);
        const pending = previousPending || { key: postingDraft?.id || crypto.randomUUID(), payload, ...(postingDraft ? { draftId: postingDraft.id } : {}), ...(kind === 'sale' && payload.immediatePayments ? { checkoutParts: payload.immediatePayments.map(p => ({ ...p, accountCode: state.modalItem.availableAccounts.find(x => x.id === p.accountId)?.code })) } : {}), ...(kind === 'sale' && payload.immediatePayment ? { checkoutAccountCode: state.modalItem.availableAccounts.find(x => x.id === payload.immediatePayment.accountId)?.code } : {}), ...(kind === 'expense' ? { accountCode: state.modalItem.availableAccounts.find(x => x.id === payload.accountId)?.code } : {}), ...(kind === 'transfer' ? { sourceCode: state.modalItem.availableAccounts.find(x => x.id === payload.sourceAccountId)?.code, targetCode: state.modalItem.availableAccounts.find(x => x.id === payload.targetAccountId)?.code } : {}), ...(kind === 'stock-count' ? { productId: countProductId, productName: countProductName } : {}), ...(['supplier-payment', 'purchase-return', 'supplier-refund'].includes(kind) ? { receiptId: supplierReceiptId, receiptNumber: saleNumber } : {}), ...(['payment', 'return', 'refund'].includes(kind) ? { saleId: paymentSaleId, saleNumber } : {}) };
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
          else if (kind === 'sale') {
            try { await api.createSale(tenantId, pending.payload, pending.key); }
            catch (error) {
              if (!(pending.draftId && error instanceof ApiError && error.code === 'sale_conflict')) throw error;
              alreadyPostedSaleId = (await api.sale(tenantId, pending.key)).id;
            }
            if (pending.draftId) await completeSaleDraft(pending.draftId);
          }
          else await api.receiveGoods(tenantId, pending.payload, pending.key);
          savePendingReceipt(null, kind);
        }
        catch (error) {
          if (error instanceof ApiError && ((!previousPending && error.status >= 400 && error.status < 500 && error.status !== 409) || ['insufficient_stock', 'payment_exceeds_remaining', 'return_exceeds_quantity', 'purchase_return_exceeds_quantity', 'refund_exceeds_due', 'supplier_refund_exceeds_due', 'supplier_payment_exceeds_remaining', 'stock_changed', 'account_code_exists', 'insufficient_cash', 'account_required', 'checkout_total_mismatch', 'insufficient_transfer_balance'].includes(error.code))) savePendingReceipt(null, kind);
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
      else if (kind === 'member-permissions') await api.setSalesPermissions(tenantId, memberId, payload);
      else if (kind === 'remove-member') await api.deactivate(tenantId, memberId);
      closeModal(true);
      toast(alreadyPostedSaleId ? 'Bu sepet başka sekmede satılmış. Mevcut satış açıldı.' : kind === 'sale' && (payload.immediatePayment || payload.immediatePayments) ? 'Peşin satış ve tahsilat kaydedildi. Stok ve hesap bakiyesi güncellendi.' : ({ 'member-permissions': 'Kasiyer yetkileri kaydedildi.', 'product-edit': 'Ürün kartı ve fiyatı kaydedildi.', 'product-status': 'Ürün durumu güncellendi.', 'party-contact': 'Cari iletişim bilgileri kaydedildi.', expense: 'Gider kaydedildi. Hesap bakiyesi güncellendi.', transfer: 'Transfer kaydedildi. İki hesabın bakiyesi güncellendi.', account: 'Hesap ve açılış bakiyesi kaydedildi.', 'product-barcode': 'Ürün barkodu kaydedildi.', 'stock-threshold': 'Minimum stok seviyesi kaydedildi.', 'stock-count': 'Stok sayımı kaydedildi. Stok miktarı güncellendi.', 'supplier-refund': 'Tedarikçiden para iadesi kaydedildi. Hesap ve cari bakiye güncellendi.', 'purchase-return': 'Alış iadesi kaydedildi. Stok ve tedarikçi bakiyesi güncellendi.', 'supplier-payment': 'Tedarikçi ödemesi kaydedildi. Kalan borç güncellendi.', refund: 'Para iadesi kaydedildi. Müşteriye geri ödenecek tutar güncellendi.', return: 'Satış iadesi kaydedildi. Stok ve müşteri bakiyesi güncellendi.', payment: 'Tahsilat kaydedildi. Kalan borç güncellendi.', sale: 'Satış kaydedildi. Stok ve müşteri borcu güncellendi.', receipt: 'Mal girişi kaydedildi. Stok ve tedarikçi borcu güncellendi.', product: 'Ürün kartı eklendi.', party: 'Cari kartı eklendi.', member: 'Çalışan ekibine eklendi.', 'remove-member': 'Çalışanın işletme erişimi kaldırıldı.' })[kind]);
      if (state.tenant?.tenantId === tenantId) { await refreshData(); if (kind === 'party-contact') { const party = await api.party(tenantId, memberId); openModal('party-details', party); } if (alreadyPostedSaleId) await showSaleDetails(alreadyPostedSaleId); if (kind === 'expense' && postedExpenseId) await showExpenseDetails(postedExpenseId); if (kind === 'transfer' && postedTransferId) await showTransferDetails(postedTransferId); if (['payment', 'return', 'refund'].includes(kind)) await showSaleDetails(paymentSaleId); if (['supplier-payment', 'purchase-return', 'supplier-refund'].includes(kind)) await showReceiptDetails(supplierReceiptId); if (kind === 'stock-count') await showStockMovements(countProductId); if (['stock-threshold', 'product-barcode', 'product-edit', 'product-status'].includes(kind)) await showProductDetails(thresholdProductId); }
    }
  } catch (error) {
    if ((kind === 'login' || kind === 'register')) {
      if (kind === 'register' && state.authNotice) { render(); document.querySelector('form .form-error').textContent = error instanceof ApiError ? error.message : 'Giriş yapılamadı.'; }
      else errorNode.textContent = error instanceof ApiError ? error.message : 'İşlem tamamlanamadı.';
    } else if (!(await accessError(error))) {
      errorNode.textContent = error instanceof ApiError ? error.message : 'İşlem tamamlanamadı. Lütfen tekrar deneyin.';
      if (kind === 'member-permissions' && error instanceof ApiError && error.code === 'membership_changed') { setFormBusy(form, false); toast(error.message, true); await refreshData(); await showMemberPermissions(memberId); }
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
  const current = () => modal.open && modal.dataset.kind === 'sale' && form.isConnected && state.tenant?.tenantId === tenantId && state.loadEpoch === epoch && canSell(state) && form.dataset.busy !== 'true';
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
  if (!form || !tenantId || !canSell(state) || form.dataset.busy === 'true' || form.dataset.barcodeBusy === 'true' || pendingReceipt('sale')) return;
  const input = form.querySelector('#sale-barcode'), code = input.value.trim();
  if (!code || code.length > 128) { barcodeStatus('1–128 karakter arasında bir barkod girin.'); input.focus(); return; }
  barcodeCamera.stop();
  const token = ++barcodeLookup;
  barcodeAbort?.abort(); barcodeAbort = new AbortController();
  barcodeBusy(form, true); barcodeStatus('Barkod aranıyor…');
  const current = () => token === barcodeLookup && epoch === state.loadEpoch && state.tenant?.tenantId === tenantId && modal.open && modal.dataset.kind === 'sale' && form.isConnected && canSell(state);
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
    refreshRowPrice(row);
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
function pendingKey(kind = 'receipt') { return state.user && state.tenant ? `islek.${kind === 'collection' ? 'pendingCollection' : kind === 'party-opening' ? 'pendingPartyOpening' : kind === 'cash-count' ? 'pendingCashCount' : kind === 'reminder' ? 'pendingReminder' : kind === 'sale-due-date' ? 'pendingSaleDueDate' : kind === 'sale-share' ? 'pendingSaleShare' : kind === 'expense' ? 'pendingExpense' : kind === 'transfer' ? 'pendingTransfer' : kind === 'account' ? 'pendingAccount' : kind === 'stock-count' ? 'pendingStockCount' : kind === 'supplier-refund' ? 'pendingSupplierRefund' : kind === 'purchase-return' ? 'pendingPurchaseReturn' : kind === 'supplier-payment' ? 'pendingSupplierPayment' : kind === 'refund' ? 'pendingRefund' : kind === 'return' ? 'pendingReturn' : kind === 'payment' ? 'pendingPayment' : kind === 'sale' ? 'pendingSale' : 'pendingReceipt'}.${state.user.userId}.${state.tenant.tenantId}` : null; }
function pendingReceipt(kind = 'receipt') {
  const key = pendingKey(kind); if (!key) return null;
  if (pendingReceipts.has(key)) return pendingReceipts.get(key);
  try { const value = JSON.parse(sessionStorage.getItem(key) || 'null'); if (value?.key && (kind === 'collection' ? value.customerId && Array.isArray(value.payload?.allocations) : kind === 'party-opening' ? value.partyId && typeof value.payload?.balance === 'number' : kind === 'cash-count' ? value.accountId && typeof value.payload?.countedAmount === 'number' && typeof value.payload?.movementRevision === 'string' : kind === 'reminder' ? value.saleId && [1, 7, 30].includes(value.payload?.days) : kind === 'sale-due-date' ? value.saleId && Number.isInteger(value.payload?.expectedRevision) && typeof value.payload?.reason === 'string' : kind === 'sale-share' ? value.saleId && [1, 7, 30].includes(value.payload?.days) : kind === 'expense' ? value.payload?.accountId && typeof value.payload?.amount === 'number' && typeof value.payload?.description === 'string' : kind === 'transfer' ? value.payload?.sourceAccountId && value.payload?.targetAccountId && typeof value.payload?.amount === 'number' : kind === 'account' ? typeof value.payload?.openingBalance === 'number' && typeof value.payload?.code === 'string' : kind === 'stock-count' ? value.productId && typeof value.payload?.countedQuantity === 'number' : ['supplier-payment', 'supplier-refund'].includes(kind) ? value.receiptId && typeof value.payload?.amount === 'number' : ['payment', 'refund'].includes(kind) ? value.saleId && typeof value.payload?.amount === 'number' : Array.isArray(value?.payload?.lines) && (kind !== 'return' || value.saleId) && (kind !== 'purchase-return' || value.receiptId))) { pendingReceipts.set(key, value); return value; } } catch { /* Depolama kapalı olabilir. */ }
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

function updateLineDiscount(row) {
  const fields = row.querySelector('[data-line-discount]'); if (!fields) return;
  const kind = row.querySelector('[name=discountKind]').value, active = kind !== 'None';
  fields.hidden = !active;
  fields.querySelectorAll('input').forEach(input => { input.disabled = !active; input.required = active; if (!active) { input.value = ''; input.setCustomValidity(''); } });
}
function currentSaleTotal(form) {
  return saleTotalCents([...form.querySelectorAll('[data-receipt-line]')].map(row => Object.fromEntries(
    ['quantity','unitPrice','taxRate','priceMode','discountKind','discountValue'].map(name => [name, row.querySelector(`[name=${name}]`).value]))));
}
function previewReceipt() {
  const region = modal.querySelector('#receipt-preview'); if (!region) return;
  if (modal.dataset.kind === 'sale') captureCurrentDraft();
  let total = 0;
  modal.querySelectorAll('[data-receipt-line]').forEach(row => {
    const value = name => row.querySelector(`[name=${name}]`).value;
    let amount = Math.round(Number(value('quantity').replace(',', '.')) * Number(value('unitPrice').replace(',', '.')) * 100) / 100;
    if (modal.dataset.kind === 'sale') { const discount = Number(value('discountValue').replace(',', '.')); const kind = value('discountKind'); if (kind !== 'None' && Number.isFinite(discount)) amount = Math.max(0, amount - (kind === 'Percentage' ? Math.round(amount * discount) / 100 : discount)); }
    total += value('priceMode') === 'TaxInclusive' ? amount : amount + Math.round(amount * Number(value('taxRate'))) / 100;
  });
  if (modal.dataset.kind === 'sale') {
    const form = modal.querySelector('[data-form=sale]'), cents = currentSaleTotal(form);
    total = Number(cents ?? 0n) / 100;
    if (form.elements.settlement?.value === 'Immediate') {
      region.textContent = `Peşin tahsil edilecek tahmini toplam: ${money(total)} · Satıştan kalan borç: ${money(0)}`;
      if (form.elements.splitPayment.checked) {
        const sum = [...form.querySelectorAll('[name=splitAmount]')].reduce((value, input) => value + (amountCents(input.value) ?? 0n), 0n);
        const difference = (cents ?? 0n) - sum;
        form.querySelector('[data-split-preview]').textContent = `Ödemeler toplamı: ${money(Number(sum)/100)} · ${difference >= 0n ? 'Kalan' : 'Fazla ödeme'}: ${money(Number(difference < 0n ? -difference : difference)/100)}`;
      }
      return;
    }
  }
  region.textContent = `${modal.dataset.kind === 'sale' ? 'Müşteriye' : 'Tedarikçiye'} eklenecek tahmini borç: ${money(Number.isFinite(total) ? total : 0)}`;
}
function draftStore() { return new DraftStore(state.user.userId, state.tenant.tenantId); }
function draftBackupKey(store) { return `${store.key}.current`; }
function readDraftBackup(store) { try { return JSON.parse(sessionStorage.getItem(draftBackupKey(store)) || 'null'); } catch { return null; } }
function draftFingerprint(value) { return JSON.stringify([String(value.title || 'Satış sepeti').trim() || 'Satış sepeti', value.status || 'Active', value.content]); }
function writeDraftBackup(s) {
  try {
    const old = readDraftBackup(s.store);
    if (saleDraftSession !== s && old?.id !== s.id) return;
    sessionStorage.setItem(draftBackupKey(s.store), JSON.stringify({ id: s.id, revision: s.revision, title: s.title, status: s.status, content: s.content, inFlight: s.inFlight }));
    s.backupOK = true;
  } catch { s.backupOK = false; }
}
function clearDraftBackup(store, id) { try { if (!id || readDraftBackup(store)?.id === id) sessionStorage.removeItem(draftBackupKey(store)); } catch { /* Persisted list is still available. */ } }
function draftStatus(s, message, error = false) {
  if (saleDraftSession !== s || !s.form.isConnected) return;
  const node = s.form.querySelector('[data-draft-status]'); if (!node) return;
  node.textContent = message; node.dataset.error = String(error);
}
function captureCurrentDraft() {
  const s = saleDraftSession;
  if (!s || s.restoring || s.completed || s.conflicted || !s.form.isConnected || pendingReceipt('sale') ||
      state.user?.userId !== s.userId || state.tenant?.tenantId !== s.tenantId || s.form.dataset.busy === 'true') return;
  s.content = captureSaleForm(s.form, state.products); s.title = s.form.elements.draftTitle.value.trim();
  if (!s.revision && !meaningful(s.content, s.title)) return;
  reviewCurrentDraft();
  if (draftFingerprint(s) === s.base) return;
  s.dirty = true; writeDraftBackup(s);
  void persistDraft(s).catch(() => {});
}
async function persistDraft(s) {
  if (s.work) return s.work;
  if (s.conflicted) throw new DraftConflict('Sepet başka bir sekmede değişti. Sepetler listesinden tekrar açın.');
  s.work = (async () => {
    while (s.dirty && !s.completed) {
      if (s.conflicted) throw new DraftConflict('Sepet başka sekmede değişti.');
      const candidate = { id: s.id, title: s.title, status: s.status, content: structuredClone(s.content) };
      const fingerprint = draftFingerprint(candidate);
      s.dirty = false; s.inFlight = fingerprint; writeDraftBackup(s); draftStatus(s, 'Sepet kaydediliyor…');
      try {
        const saved = await s.store.save(candidate, s.revision);
        s.revision = saved.revision; s.base = fingerprint; s.inFlight = null; s.error = null;
        writeDraftBackup(s); draftStatus(s, 'Taslak bu tarayıcıda kaydedildi. Stok ayrılmadı.');
      } catch (error) {
        s.dirty = true; s.error = error; s.conflicted = error instanceof DraftConflict;
        draftStatus(s, error.message, true); throw error;
      }
    }
  })();
  try { await s.work; } finally { s.work = null; }
}
function reviewCurrentDraft() {
  const s = saleDraftSession; if (!s?.wasRestored || !s.form.isConnected || s.restoring) return { errors: [], changes: [] };
  const review = draftReview(captureSaleForm(s.form, state.products), state.products, state.parties);
  const signature = JSON.stringify(review);
  if (signature !== s.reviewSignature) {
    s.reviewSignature = signature; s.form.elements.draftReviewed.checked = false;
    s.form.elements.draftReviewed.setCustomValidity('');
    s.form.querySelector('[data-draft-warnings]').innerHTML = (s.form.dataset.repeatSource ? `<p>${escape(s.form.dataset.repeatSource)} satışından yeni sepet açıldı. Orijinal miktarlar güncel fiyatlarla aktarıldı; eski ödeme, vade ve iskontolar taşınmadı.</p>` : '<p>Sepet geri açıldı. Güncel bilgileri kontrol edip kaydedin.</p>') + [...review.errors, ...review.changes].map(x => `<p>${escape(x)}</p>`).join('');
  }
  s.form.querySelector('[data-draft-review]').hidden = false;
  s.form.querySelector('[data-draft-price-review]').hidden = review.changes.length === 0 && !salePriceMismatch(s.form);
  return review;
}
function validateDraftReview(form) {
  const s = saleDraftSession;
  if (s?.conflicted) { form.querySelector('.form-error').textContent = 'Sepet başka bir sekmede değişti. Sepetler listesinden güncel kaydı açın.'; return false; }
  const review = reviewCurrentDraft();
  if (review.errors.length) { form.querySelector('.form-error').textContent = review.errors.join(' '); return false; }
  if (review.changes.length && !form.elements.draftReviewed.checked) {
    form.elements.draftReviewed.setCustomValidity('Değişen kart bilgilerini kontrol edin veya güncel fiyatları uygulayın.'); form.reportValidity(); return false;
  }
  form.elements.draftReviewed?.setCustomValidity(''); return true;
}
async function flushCurrentDraft() {
  captureCurrentDraft(); const s = saleDraftSession;
  if (!s) return null;
  if (s.conflicted) throw new DraftConflict('Sepet başka bir sekmede değişti. Sepetler listesinden güncel kaydı açın.');
  await persistDraft(s);
  return s;
}
async function showSaleDrafts() {
  if (!canSell(state)) return;
  try { if (!saleDraftSession?.conflicted) await flushCurrentDraft(); } catch (error) { toast(error.message, true); }
  try { const store = draftStore(); openModal('sale-drafts', { entries: store.list(), pendingId: pendingReceipt('sale')?.key }); }
  catch (error) { openModal('sale-drafts', { entries: [], error: error.message }); }
}
async function holdSaleDraft() {
  const s = saleDraftSession; if (!s) return;
  captureCurrentDraft();
  if (!meaningful(s.content, s.title)) { toast('Bekletmek için sepete ürün veya müşteri bilgisi girin.', true); return; }
  setFormBusy(s.form, true);
  try {
    await persistDraft(s); s.status = 'Held'; s.dirty = true; await persistDraft(s);
    s.completed = true; clearDraftBackup(s.store, s.id); closeModal(true); await showSaleForm({ fresh: true });
    toast('Sepet bekletildi. Sepetler listesinden tekrar açabilirsiniz.');
  } catch (error) { draftStatus(s, error.message, true); }
  finally { if (s.form.isConnected) setFormBusy(s.form, false); }
}
async function discardSaleDraft() {
  const s = saleDraftSession; if (!s) { closeModal(); return; }
  setFormBusy(s.form, true);
  try {
    if (s.work) await s.work;
    if (s.revision) await s.store.remove(s.id, s.revision);
    s.completed = true; clearDraftBackup(s.store, s.id); closeModal(true);
  } catch (error) { draftStatus(s, error.message, true); }
  finally { if (s.form.isConnected) setFormBusy(s.form, false); }
}
function initialiseDraft(form, store, draft, backup) {
  const s = { store, id: draft?.id || backup?.id || crypto.randomUUID(), revision: draft?.revision || 0, title: draft?.title || '', status: 'Active',
    content: null, base: null, inFlight: null, dirty: false, completed: false, conflicted: false, restoring: true,
    form, userId: state.user.userId, tenantId: state.tenant.tenantId, wasRestored: Boolean(draft || backup), backupOK: true };
  saleDraftSession = s;
  let source = draft?.content;
  if (backup) {
    const sameVersion = draft ? backup.revision === draft.revision || backup.inFlight === draftFingerprint(draft) : backup.revision === 0;
    if (sameVersion) { source = backup.content; s.title = backup.title || ''; }
    else toast('Sepetin başka sekmede güncellenmiş hali açıldı; eski yerel değişiklikler uygulanmadı.', true);
  }
  if (source) restoreSaleForm(form, source, s.title);
  s.restoring = false;
  s.content = captureSaleForm(form, state.products); s.title = form.elements.draftTitle.value.trim();
  s.base = draft && !backup ? draftFingerprint({ title: s.title, status: 'Active', content: s.content }) : null;
  reviewCurrentDraft();
  if (s.wasRestored) writeDraftBackup(s);
  draftStatus(s, s.wasRestored ? 'Sepet geri açıldı. Fiyat ve stok bilgilerini kontrol edin.' : 'Bu tarayıcıda otomatik saklanır; stok ayırmaz.');
  captureCurrentDraft();
}
function restoreSaleForm(form, data, title) {
  const put = (name, value) => { if (form.elements[name]) form.elements[name].value = String(value ?? ''); };
  if (data.repeatSource) form.dataset.repeatSource = String(data.repeatSource); else delete form.dataset.repeatSource;
  put('draftTitle', title);
  for (const name of ['customerId','settlement','operationDate','dueDate','reference','method']) put(name, data[name]);
  if (data.customerId && form.elements.customerId.value !== data.customerId) {
    form.elements.customerId.add(new Option('Müşteri artık listede yok', String(data.customerId))); put('customerId', data.customerId);
  }
  form.querySelector('#receipt-lines').innerHTML = '';
  for (const saved of data.lines) {
    form.querySelector('#receipt-lines').insertAdjacentHTML('beforeend', receiptRow(state, ++receiptRowIndex, true));
    const row = form.querySelector('[data-receipt-line]:last-child'), select = row.querySelector('[name=productId]');
    if (saved.productId && ![...select.options].some(x => x.value === saved.productId)) select.add(new Option(`${saved.catalog?.name || 'Ürün'} · Kullanılamıyor`, String(saved.productId)));
    for (const name of ['productId','quantity','unitPrice','taxRate','priceMode','discountKind','discountValue','discountReason']) row.querySelector(`[name=${name}]`).value = String(saved[name] ?? '');
    row.dataset.draftCatalog = JSON.stringify(saved.catalog || null); updateLineDiscount(row);
    const product = state.products.find(p => p.id === saved.productId);
    if (product) { const hint = document.createElement('p'); hint.className = 'stock-hint muted small'; hint.textContent = product.kind === 'Stock' ? `Mevcut stok: ${product.stockQuantity ?? 0} ${product.unit}` : 'Hizmet · stoktan düşmez'; row.append(hint); }
  }
  form.elements.dueDate.min = form.elements.operationDate.value || '2000-01-01';
  form.elements.splitPayment.checked = Boolean(data.splitPayment);
  const parts = form.querySelector('[data-checkout-parts]'); parts.innerHTML = '';
  for (const payment of data.payments) {
    parts.insertAdjacentHTML('beforeend', checkoutPaymentRow(++checkoutRowIndex));
    const row = parts.lastElementChild;
    row.querySelector('[name=splitMethod]').value = payment.method; row.querySelector('[name=splitAmount]').value = payment.amount;
  }
  updateSaleCheckout(form); put('accountId', data.accountId);
  [...parts.children].forEach((row, index) => { row.querySelector('[name=splitAccountId]').value = data.payments[index]?.accountId || ''; });
  updateSaleCheckout(form); previewReceipt();
}
async function completeSaleDraft(id) {
  const s = saleDraftSession;
  if (s?.id === id) s.completed = true;
  try { const store = draftStore(); await store.complete(id); clearDraftBackup(store, id); }
  catch { toast('Satış kaydedildi; yerel taslak temizlenemedi. Sepeti tekrar açarsanız mevcut satış gösterilir.', true); }
}
window.addEventListener('beforeunload', event => {
  captureCurrentDraft();
  if (saleDraftSession?.dirty && !saleDraftSession.backupOK) { event.preventDefault(); event.returnValue = ''; }
});
window.addEventListener('storage', event => {
  const s = saleDraftSession;
  if (!s || event.key !== s.store.key || !s.revision || s.completed) return;
  try { if (s.store.get(s.id)?.revision !== s.revision) { s.conflicted = true; draftStatus(s, 'Sepet başka bir sekmede değişti veya kapandı. Sepetler listesinden tekrar açın.', true); } }
  catch (error) { draftStatus(s, error.message, true); }
});

boot();

async function showMemberPermissions(id) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  try {
    const [members, history] = await Promise.all([api.members(tenantId), api.salesPermissionHistory(tenantId, id)]);
    if (state.tenant?.tenantId !== tenantId || !isOwner(state)) return;
    const item = members.find(x => x.id === id);
    if (item?.isActive && item.role !== 'Owner') openModal('member-permissions', { ...item, history });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
function applySalePermissions(form) {
  const busy = form.dataset.busy === 'true';
  form.querySelectorAll('[data-receipt-line]').forEach(row => {
    row.querySelectorAll('[data-action=use-last-price]').forEach(button => { button.disabled = busy || !canPrice(state) || row.priceMemory?.last.canApplyEffectiveUnitPrice === false; });
    for (const name of ['unitPrice','taxRate','priceMode']) row.querySelector(`[name=${name}]`).disabled = busy || !canPrice(state);
    const select = row.querySelector('[name=discountKind]');
    select.disabled = busy || (discountLimit(state) === 0 && select.value === 'None');
    [...select.options].forEach(x => { x.disabled = x.value !== 'None' && discountLimit(state) === 0; });
  });
}
function salePriceMismatch(form) {
  return !canPrice(state) && [...form.querySelectorAll('[data-receipt-line]')].some(row => {
    const value = k => row.querySelector(`[name=${k}]`).value;
    const p = state.products.find(x => x.id === value('productId'));
    return p && (Number(value('unitPrice').replace(',', '.')) !== p.unitPrice || Number(value('taxRate')) !== p.taxRate || value('priceMode') !== p.priceMode);
  });
}
function validateSalePermissions(form) {
  let error = '';
  if (salePriceMismatch(form)) error = 'Fiyat değiştirme yetkin yok. Güncel fiyatları uygula veya sepeti yeniden oluştur.';
  const immediate = form.elements.customerId.value === 'general' || form.elements.settlement.value === 'Immediate';
  if (immediate ? !canCollect(state) : !canCredit(state)) error = 'Bu satış şekli için yetkin yok.';
  form.querySelectorAll('[data-receipt-line]').forEach(row => {
    const v = k => row.querySelector(`[name=${k}]`).value.replace(',', '.');
    const kind = v('discountKind'), discount = Number(v('discountValue'));
    const base = saleTotalCents([{ quantity: v('quantity'), unitPrice: v('unitPrice'), taxRate: '0', priceMode: 'TaxInclusive', discountKind: 'None', discountValue: '0' }]);
    const discountCents = amountCents(v('discountValue')), cap = amountCents(String(discountLimit(state)));
    if ((kind === 'Percentage' && discount > discountLimit(state)) || (kind === 'Amount' && base !== null && discountCents !== null && cap !== null && discountCents * 10000n > base * cap)) error = `İskonto yetkin en fazla %${discountLimit(state)}. Sepetteki iskontoyu düzelt.`;
  });
  if (error) form.querySelector('.form-error').textContent = error;
  return !error;
}
document.addEventListener('change', event => {
  const form = event.target.form;
  if (form?.dataset.form === 'member-permissions' && event.target.name === 'role') {
    const cashier = form.elements.role.value === 'Cashier';
    form.querySelector('[data-cashier-options]').disabled = !cashier;
    if (!cashier) { form.querySelectorAll('input[type=checkbox]').forEach(x => { x.checked = false; }); form.elements.maxDiscountPercent.value = '0'; }
    else if (!form.elements.canCollectPayments.checked && !form.elements.canSellOnCredit.checked) form.elements.canCollectPayments.checked = true;
  }
  if (form?.dataset.form === 'sale') applySalePermissions(form);
});

let cashCountEpoch = 0;
async function showCashCount(accountId, date = new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Istanbul' }).format(new Date()), offset = 0) {
  const tenantId = state.tenant?.tenantId, load = state.loadEpoch, epoch = ++cashCountEpoch;
  if (!accountId || !tenantId || !isOwner(state) || modal.dataset.busy === 'true') return;
  const pending = pendingReceipt('cash-count');
  if (pending) { openModal('cash-count', { pending }); return; }
  try {
    const [preview, history] = await Promise.all([api.cashCountPreview(tenantId, accountId, date), api.cashCountHistory(tenantId, accountId, offset)]);
    if (epoch === cashCountEpoch && load === state.loadEpoch && state.tenant?.tenantId === tenantId && isOwner(state)) openModal('cash-count', { preview, history });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
function previewCashDifference(form) {
  const cents = amountCents(form.elements.countedAmount.value), expected = amountCents(String(state.modalItem?.preview?.expectedAmount));
  const node = form.querySelector('[data-cash-difference]'); if (!node) return;
  const difference = cents === null || expected === null ? null : cents - expected;
  node.textContent = difference === null ? 'Geçerli sayılan nakit tutarını girin.' : difference === 0n ? 'Fark yok. Kasa tutarı eşleşiyor.' : `Kasa ${difference > 0n ? 'fazlası' : 'eksiği'}: ${money(Number(difference > 0n ? difference : -difference) / 100)}. Açıklama gereklidir.`;
  form.elements.reason.required = difference !== null && difference !== 0n;
}
document.addEventListener('input', event => {
  if (event.target.form?.dataset.form === 'cash-count') { event.target.setCustomValidity(''); previewCashDifference(event.target.form); }
});
async function submitCashCount(form) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const item = state.modalItem, previous = pendingReceipt('cash-count');
  let pending = previous;
  if (!pending) {
    previewCashDifference(form);
    const amount = amountCents(form.elements.countedAmount.value), reason = form.elements.reason.value.trim();
    if (amount === null || amount < 0n || amount > 100000000000n) { form.elements.countedAmount.setCustomValidity('0–1.000.000.000 arasında, en fazla iki ondalıklı tutar girin.'); form.reportValidity(); return; }
    if (form.elements.reason.required && !reason) { form.elements.reason.setCustomValidity('Kasa farkının nedenini açıklayın.'); form.reportValidity(); return; }
    if (!form.reportValidity()) return;
    pending = { key: crypto.randomUUID(), accountId: item.preview.accountId, accountCode: item.preview.code,
      payload: { operationDate: item.preview.date, countedAmount: Number(centsText(amount)), reason: reason || null, movementRevision: item.preview.movementRevision, expectedCountRevision: item.preview.countRevision } };
  }
  const errorNode = form.querySelector('.form-error'); errorNode.textContent = '';
  setFormBusy(form, true); form.querySelectorAll('textarea').forEach(x => { x.disabled = true; });
  savePendingReceipt(pending, 'cash-count');
  try {
    await api.postCashCount(tenantId, pending.accountId, pending.payload, pending.key);
    savePendingReceipt(null, 'cash-count'); closeModal(true);
    toast('Kasa sayımı kaydedildi.'); await refreshData();
    if (state.tenant?.tenantId === tenantId) await showCashCount(pending.accountId, pending.payload.operationDate);
  } catch (error) {
    if (error instanceof ApiError && ((error.status >= 400 && error.status < 500 && error.status !== 409 && !previous) || error.code === 'cash_count_changed')) savePendingReceipt(null, 'cash-count');
    if (await accessError(error)) return;
    setFormBusy(form, false);
    if (error instanceof ApiError && error.code === 'cash_count_changed') {
      toast(error.message, true); await showCashCount(pending.accountId, pending.payload.operationDate);
    } else if (pendingReceipt('cash-count')) {
      openModal('cash-count', { pending }); modal.querySelector('.form-error').textContent = 'Sonuç doğrulanamadı. Aynı kaydı tekrar kontrol edin.';
    } else errorNode.textContent = error.message;
  } finally { if (form.isConnected) { setFormBusy(form, false); form.querySelectorAll('textarea').forEach(x => { x.disabled = false; }); } }
}

let openingEpoch = 0;
async function showPartyOpening(partyId, offset = 0) {
  const tenantId = state.tenant?.tenantId, load = state.loadEpoch, epoch = ++openingEpoch;
  if (!partyId || !tenantId || !isOwner(state) || modal.dataset.busy === 'true') return;
  const pending = pendingReceipt('party-opening'); if (pending) { openModal('party-opening', { pending }); return; }
  try {
    const [party, data] = await Promise.all([api.party(tenantId, partyId), api.partyOpenings(tenantId, partyId, offset)]);
    if (epoch === openingEpoch && load === state.loadEpoch && state.tenant?.tenantId === tenantId && isOwner(state)) openModal('party-opening', { party, data });
  } catch (error) { if (!(await accessError(error))) toast(error.message, true); }
}
function updateOpeningForm(form, reset = false) {
  if (!form?.elements.side) return;
  const side = form.elements.side.value, previous = state.modalItem.data[side === 'Customer' ? 'customer' : 'supplier'];
  if (reset) {
    form.elements.direction.innerHTML = ['1','-1'].map(sign => `<option value="${sign}">${escape(side === 'Customer' ? sign === '1' ? 'Müşteriden alacağımız' : 'Müşteriye borcumuz / avans' : sign === '1' ? 'Tedarikçiye borcumuz' : 'Tedarikçideki alacağımız / avans')}</option>`).join('');
    form.elements.direction.value = previous?.balance < 0 ? '-1' : '1';
    form.elements.amount.value = previous ? String(Math.abs(previous.balance)) : '';
    form.elements.operationDate.value = previous?.operationDate || new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Istanbul' }).format(new Date());
  }
  form.elements.operationDate.disabled = Boolean(previous);
  const cents = amountCents(form.elements.amount.value);
  const balance = cents === null ? null : Number(centsText(cents)) * Number(form.elements.direction.value);
  const delta = balance === null ? null : (balance - (previous?.balance || 0)) * (side === 'Customer' ? 1 : -1);
  form.querySelector('[data-opening-preview]').textContent = delta === null ? 'Geçmişten gelen toplam devir tutarını girin.' : `Ekstreye eklenecek fark: ${money(delta)}. Mevcut satış/alış tutarları değişmez.`;
}
document.addEventListener('change', event => { if (event.target.form?.dataset.form === 'party-opening') { event.target.form.elements.amount?.setCustomValidity(''); updateOpeningForm(event.target.form, event.target.name === 'side'); } });
document.addEventListener('input', event => { if (event.target.form?.dataset.form === 'party-opening') { event.target.setCustomValidity(''); updateOpeningForm(event.target.form); } });
async function submitPartyOpening(form) {
  const tenantId = state.tenant?.tenantId; if (!tenantId || !isOwner(state)) return;
  const previousPending = pendingReceipt('party-opening'); let pending = previousPending;
  if (!pending) {
    const item = state.modalItem, side = form.elements.side.value, previous = item.data[side === 'Customer' ? 'customer' : 'supplier'];
    const cents = amountCents(form.elements.amount.value), reason = form.elements.reason.value.trim();
    if (cents === null || cents > 100000000000n || (!previous && cents === 0n)) { form.elements.amount.setCustomValidity('En fazla iki ondalıklı, 1.000.000.000 TL’yi aşmayan tutar girin. İlk devir sıfır olamaz.'); form.reportValidity(); return; }
    const balance = Number(centsText(cents)) * Number(form.elements.direction.value);
    if (previous && balance === previous.balance) { form.elements.amount.setCustomValidity('Mevcut devirden farklı bir tutar girin.'); form.reportValidity(); return; }
    if (!reason) { form.elements.reason.setCustomValidity('Devir veya düzeltme nedenini açıklayın.'); form.reportValidity(); return; }
    if (!form.reportValidity()) return;
    pending = { key: crypto.randomUUID(), partyId: item.party.id, partyName: item.party.name, payload: { side, balance, operationDate: previous?.operationDate || form.elements.operationDate.value, expectedRevision: previous?.revision || 0, reason } };
  }
  const errorNode = form.querySelector('.form-error'); errorNode.textContent = ''; setFormBusy(form, true);
  form.querySelectorAll('textarea').forEach(x => { x.disabled = true; }); savePendingReceipt(pending, 'party-opening');
  try {
    await api.postPartyOpening(tenantId, pending.partyId, pending.payload, pending.key);
    savePendingReceipt(null, 'party-opening'); closeModal(true); toast('Cari devir bakiyesi kaydedildi.'); await refreshData();
    if (state.tenant?.tenantId === tenantId) await showPartyOpening(pending.partyId);
  } catch (error) {
    if (error instanceof ApiError && ((!previousPending && error.status >= 400 && error.status < 500 && error.status !== 409) || error.code === 'party_opening_changed')) savePendingReceipt(null, 'party-opening');
    if (await accessError(error)) return; setFormBusy(form, false);
    if (error instanceof ApiError && error.code === 'party_opening_changed') { toast(error.message, true); await showPartyOpening(pending.partyId); }
    else if (pendingReceipt('party-opening')) { openModal('party-opening', { pending }); modal.querySelector('.form-error').textContent = 'Sonuç doğrulanamadı. Aynı kaydı tekrar kontrol edin.'; }
    else errorNode.textContent = error.message;
  } finally { if (form.isConnected) { setFormBusy(form, false); form.querySelectorAll('textarea').forEach(x => { x.disabled = false; }); if (!previousPending) updateOpeningForm(form); } }
}

let collectionEpoch=0;
async function showCollection(customerId,offset=0) {
  const tenantId=state.tenant?.tenantId,load=state.loadEpoch,epoch=++collectionEpoch;
  if(!customerId || !tenantId || !isOwner(state) || modal.dataset.busy==='true') return;
  const pending=pendingReceipt('collection'); if(pending) { openModal('collection',{pending}); return; }
  try {
    const [party,history]=await Promise.all([api.party(tenantId,customerId),api.collectionHistory(tenantId,customerId,offset)]);
    const entries=[],availableAccounts=[]; let start=0,totalAmount=null,totalCount=null;
    while(true) {
      const page=await api.collectionItems(tenantId,customerId,start);
      if(totalAmount!==null && (totalAmount!==page.totalAmount || totalCount!==page.totalCount)) throw new Error('Açık kalemler yükleme sırasında değişti. Yeniden açın.');
      totalAmount=page.totalAmount; totalCount=page.totalCount; entries.push(...page.entries);
      if(!page.hasMore) break; start+=page.limit;
    }
    start=0; while(true) { const page=await api.saleAccounts(tenantId,start); availableAccounts.push(...page.entries); if(!page.hasMore) break; start+=page.limit; }
    if(epoch===collectionEpoch && load===state.loadEpoch && state.tenant?.tenantId===tenantId && isOwner(state)) openModal('collection',{party,history,entries,totalAmount,availableAccounts});
  } catch(error) { if(!(await accessError(error))) toast(error.message,true); }
}
function collectionRows(form) { return [...form.querySelectorAll('[data-collection-part]')]; }
function previewCollection(form) {
  if(!form?.elements.amount || !form.isConnected) return;
  const total=amountCents(form.elements.amount.value); let allocated=0n,valid=true,min=state.modalItem.availableAccounts.find(x=>x.id===form.elements.accountId.value)?.openingDate || '2000-01-01';
  collectionRows(form).forEach(row=>{ const value=row.querySelector('input').value.trim(),cents=value?amountCents(value):0n; if(cents===null) valid=false; else { allocated+=cents; if(cents>0n && row.dataset.date>min) min=row.dataset.date; } });
  form.elements.operationDate.min=min;
  form.querySelector('[data-collection-preview]').textContent=total===null || !valid ? 'Geçerli tahsilat ve dağılım tutarlarını girin.' : `Tahsilat: ${money(Number(total)/100)} · Dağıtılan: ${money(Number(allocated)/100)} · ${allocated>total?'Fazla dağıtım':'Dağıtılmayan'}: ${money(Number(allocated>total?allocated-total:total-allocated)/100)}`;
}
function autoCollection() {
  const form=modal.querySelector('[data-form=collection]'); if(!form?.elements.amount || form.dataset.busy==='true') return;
  let rest=amountCents(form.elements.amount.value),used=0;
  if(rest===null || rest<=0n) { toast('Önce pozitif tahsilat tutarını girin.',true); return; }
  collectionRows(form).forEach(row=>{ const field=row.querySelector('input'); field.setCustomValidity(''); const remaining=amountCents(row.dataset.remaining);
    const value=row.dataset.date<=form.elements.operationDate.value && used<100 && remaining!==null ? (rest<remaining?rest:remaining) : 0n;
    field.value=value>0n?centsText(value):''; rest-=value; if(value>0n) used++; });
  form.elements.amount.setCustomValidity(''); previewCollection(form);
}
document.addEventListener('input',event=>{if(event.target.form?.dataset.form==='collection') { event.target.form.querySelectorAll('input').forEach(x=>x.setCustomValidity('')); previewCollection(event.target.form); }});
document.addEventListener('change',event=>{if(event.target.form?.dataset.form==='collection') { if(event.target.name==='method') updatePaymentAccounts(event.target.form); previewCollection(event.target.form); }});
async function showCollectionDetails(customer,id) {
  const tenantId=state.tenant?.tenantId,load=state.loadEpoch;
  if(!tenantId || !isOwner(state) || modal.dataset.busy==='true') return;
  try { const item=await api.collection(tenantId,customer,id); if(load===state.loadEpoch && state.tenant?.tenantId===tenantId && isOwner(state)) openModal('collection-details',item); }
  catch(error) { if(!(await accessError(error))) toast(error.message,true); }
}
async function submitCollection(form) {
  const tenantId=state.tenant?.tenantId; if(!tenantId || !isOwner(state)) return;
  const previous=pendingReceipt('collection'); let pending=previous;
  if(!pending) {
    const total=amountCents(form.elements.amount.value),parts=[]; let sum=0n;
    if(total===null || total<=0n || total>100000000000n) { form.elements.amount.setCustomValidity('Pozitif, en fazla 1.000.000.000 TL ve iki ondalıklı tutar girin.'); form.reportValidity(); return; }
    for(const row of collectionRows(form)) {
      const field=row.querySelector('input'),cents=field.value.trim()?amountCents(field.value):0n,remaining=amountCents(row.dataset.remaining);
      if(cents===null || remaining===null || cents>remaining) { field.setCustomValidity('Geçerli, kalan borcu aşmayan tutar girin.'); form.reportValidity(); return; }
      if(cents>0n) { parts.push({kind:row.dataset.kind,id:row.dataset.id,amount:Number(centsText(cents))}); sum+=cents; }
    }
    if(sum!==total || parts.length<1 || parts.length>100) { form.elements.amount.setCustomValidity('1–100 kalem seçin ve dağıtım toplamını tahsilata eşitleyin.'); form.reportValidity(); return; }
    if(!form.reportValidity()) return;
    pending={key:crypto.randomUUID(),customerId:state.modalItem.party.id,customerName:state.modalItem.party.name,payload:{accountId:form.elements.accountId.value,amount:Number(centsText(total)),method:form.elements.method.value,operationDate:form.elements.operationDate.value,reference:form.elements.reference.value.trim()||null,allocations:parts}};
  }
  const errorNode=form.querySelector('.form-error'); errorNode.textContent=''; setFormBusy(form,true); savePendingReceipt(pending,'collection');
  try {
    const result=await api.postCollection(tenantId,pending.customerId,pending.payload,pending.key);
    savePendingReceipt(null,'collection'); closeModal(true); toast('Tahsilat ve dağılım kaydedildi.'); await refreshData();
    if(state.tenant?.tenantId===tenantId) await showCollectionDetails(pending.customerId,result.collection.id);
  } catch(error) {
    if(error instanceof ApiError && ((!previous && error.status>=400 && error.status<500 && error.status!==409) || error.code==='collection_items_changed')) savePendingReceipt(null,'collection');
    if(await accessError(error)) return; setFormBusy(form,false);
    if(error instanceof ApiError && error.code==='collection_items_changed') { toast(error.message,true); await showCollection(pending.customerId); }
    else if(pendingReceipt('collection')) { openModal('collection',{pending}); modal.querySelector('.form-error').textContent='Sonuç doğrulanamadı. Aynı tahsilatı tekrar kontrol edin.'; }
    else errorNode.textContent=error.message;
  } finally { if(form.isConnected) setFormBusy(form,false); }
}

const priceRequests = new Set();
let priceMemoryEpoch = 0;
function stopPriceMemory() { priceMemoryEpoch++; for (const controller of priceRequests) controller.abort(); priceRequests.clear(); }
function historyPrice(value) { return new Intl.NumberFormat('tr-TR', { style:'currency',currency:'TRY',minimumFractionDigits:2,maximumFractionDigits:4 }).format(Number(value)); }
function refreshAllPrices(form) { if (form?.isConnected) form.querySelectorAll('[data-receipt-line]').forEach(row => { refreshRowPrice(row); }); }
async function refreshRowPrice(row) {
  if (!row) return;
  const form=row.closest('[data-form=sale]'),region=row.querySelector('[data-price-memory]');
  if (!form || !region || form.dataset.busy==='true' || pendingReceipt('sale')) return;
  row.priceRequest?.abort(); row.priceMemory=null;
  const customer=form.elements.customerId.value, product=row.querySelector('[name=productId]').value;
  const tenantId=state.tenant?.tenantId,userId=state.user?.userId,load=state.loadEpoch,epoch=priceMemoryEpoch;
  const token=(row.priceToken||0)+1; row.priceToken=token;
  if(!customer || customer==='general' || !product || !tenantId || !canSell(state)) { region.hidden=true; region.innerHTML=''; return; }
  region.hidden=false; region.textContent='Son satış fiyatı aranıyor…';
  const controller=new AbortController(); row.priceRequest=controller; priceRequests.add(controller);
  const current=()=>!controller.signal.aborted && row.isConnected && form.isConnected && modal.open && modal.dataset.kind==='sale' && row.priceToken===token && priceMemoryEpoch===epoch && state.loadEpoch===load && state.tenant?.tenantId===tenantId && state.user?.userId===userId && form.elements.customerId.value===customer && row.querySelector('[name=productId]').value===product;
  try {
    const data=await api.lastCustomerPrice(tenantId,customer,product,controller.signal); if(!current()) return;
    const last=data.lastSale;
    if(!last) { region.textContent=state.tenant.role==='Cashier' ? 'Bu müşteri ve ürün için kendi satışlarında önceki fiyat bulunamadı.' : 'Bu müşteri ve ürün için önceki satış fiyatı bulunamadı.'; return; }
    row.priceMemory={customer,product,last};
    region.innerHTML=`<p><strong>Bu müşteriye son satış</strong> · ${escape(last.operationDate)} · ${escape(last.saleNumber)}${state.tenant.role==='Cashier'?' · Kendi satışların':''}</p><p>Birim fiyat: ${escape(historyPrice(last.unitPrice))} · KDV %${escape(last.taxRate)} (${last.priceMode==='TaxInclusive'?'dahil':'hariç'}) · Miktar: ${escape(last.quantity)}</p>${last.discountAmount>0?`<p>Satır iskontosu: ${escape(historyPrice(last.discountAmount))}. İskonto sonrası birim: ${escape(historyPrice(last.effectiveUnitPrice))}.</p>`:''}<p>KDV hariç birim: ${escape(historyPrice(last.netUnitPrice))} · KDV dahil birim: ${escape(historyPrice(last.grossUnitPrice))}. Birim değerler dört ondalığa yuvarlanır.</p><button class="text-button" type="button" data-action="use-last-price" ${!canPrice(state) || last.canApplyEffectiveUnitPrice===false || form.dataset.busy==='true'?'disabled':''}>${last.discountAmount>0?'İskonto sonrası son fiyatı kullan':'Son fiyatı kullan'}</button>${!canPrice(state)?'<p>Son fiyatı uygulamak için fiyat değiştirme yetkisi gerekir.</p>':''}${last.canApplyEffectiveUnitPrice===false?'<p>Pozitif birim fiyat dört ondalıkla temsil edilemiyor; yuvarlanmış sıfır otomatik uygulanamaz. Fiyatı elle belirleyin.</p>':last.isApproximate?'<p>Bu birim fiyat yaklaşık değerdir. Yeni satır toplamını kontrol edin.</p>':''}`;
  } catch(error) {
    if(!current()) return;
    if(await accessError(error)) return;
    region.innerHTML='<p>Son fiyat yüklenemedi.</p><button class="text-button" type="button" data-action="retry-last-price">Yeniden dene</button>';
  } finally { priceRequests.delete(controller); }
}
function useLastCustomerPrice(row) {
  const form=row?.closest('[data-form=sale]'),memory=row?.priceMemory;
  if(!form || !memory || !canPrice(state) || form.dataset.busy==='true' || modal.dataset.busy==='true' || pendingReceipt('sale')) return;
  if(form.elements.customerId.value!==memory.customer || row.querySelector('[name=productId]').value!==memory.product) return;
  const last=memory.last; if(last.canApplyEffectiveUnitPrice===false) return;
  row.querySelector('[name=unitPrice]').value=String(last.effectiveUnitPrice);
  row.querySelector('[name=taxRate]').value=String(last.taxRate);
  row.querySelector('[name=priceMode]').value=last.priceMode;
  row.querySelector('[name=discountKind]').value='None'; updateLineDiscount(row);
  row.querySelectorAll('input,select').forEach(x=>x.setCustomValidity(''));
  previewReceipt(); captureCurrentDraft();
  toast('Son satışın iskonto sonrası birim fiyatı uygulandı. Önceki iskonto ayrıca taşınmadı.');
}
document.addEventListener('change',event=>{
  const form=event.target.form;
  if(form?.dataset.form!=='sale') return;
  if(event.target.name==='customerId') refreshAllPrices(form);
  else if(event.target.name==='productId') refreshRowPrice(event.target.closest('[data-receipt-line]'));
});
async function preserveRepeatBackup(store) {
  if(saleDraftSession) await flushCurrentDraft();
  const backup=readDraftBackup(store); if(!backup || !meaningful(backup.content,backup.title)) return;
  const data=store.read(); if(data.completed.includes(backup.id)) return;
  const saved=data.drafts.find(x=>x.id===backup.id);
  if(saved && draftFingerprint(saved)===draftFingerprint(backup)) return;
  if(saved ? saved.revision!==backup.revision && backup.inFlight!==draftFingerprint(saved) : backup.revision!==0) throw new DraftConflict('Önceki sepet başka sekmede değişmiş. Sepetler listesinden kontrol edin.');
  await store.save({id:backup.id,title:backup.title,status:backup.status || 'Active',content:backup.content},saved?.revision||0);
}
async function repeatSaleAsDraft(button) {
  const source=state.modalItem,tenantId=state.tenant?.tenantId,load=state.loadEpoch;
  if(!source?.id || !tenantId || !canSell(state) || modal.dataset.busy==='true') return;
  if(pendingReceipt('sale')) { toast('Önce bekleyen satışın sonucunu kontrol edin.',true); return; }
  button.disabled=true;
  const current=()=>state.tenant?.tenantId===tenantId && state.loadEpoch===load && modal.open && modal.dataset.kind==='sale-details' && state.modalItem===source;
  try {
    const store=draftStore(); await preserveRepeatBackup(store);
    if(store.list().length>=20) throw new Error('Yeni sepet için önce Sepetler listesindeki kullanılmayan bir kaydı silin.');
    const template=await api.repeatSale(tenantId,source.id); if(!current()) return;
    await showSaleForm({fresh:true,repeatTemplate:template,repeatCurrent:current});
  } catch(error) { if(!(await accessError(error))) toast(error.message,true); }
  finally { if(button.isConnected) button.disabled=false; }
}
async function seedRepeatDraft(form,template) {
  const s=saleDraftSession; if(!s || s.form!==form) return;
  const today=new Intl.DateTimeFormat('sv-SE',{timeZone:'Europe/Istanbul'}).format(new Date());
  const lines=template.lines.map(line=>{
    const p=state.products.find(x=>x.id===line.productId);
    const catalog=p?catalogSnapshot(p):{sku:line.originalSku,name:line.originalName,unit:line.originalUnit,kind:line.originalKind,unitPrice:'',taxRate:'',priceMode:''};
    return {productId:line.productId,quantity:String(line.quantity),unitPrice:p?String(p.unitPrice):'',taxRate:p?String(p.taxRate):'',priceMode:p?.priceMode||'TaxInclusive',discountKind:'None',discountValue:'',discountReason:'',catalog};
  });
  const content={version:1,repeatSource:template.sourceNumber,customerId:template.isGeneralCustomer?'general':template.customerId,
    settlement:template.isGeneralCustomer || !canCredit(state)?'Immediate':'Credit',operationDate:today,dueDate:'',reference:'',method:'Cash',accountId:'',splitPayment:false,payments:[],lines};
  s.restoring=true; restoreSaleForm(form,content,`${template.sourceNumber} tekrar`); s.restoring=false; s.wasRestored=true;
  captureCurrentDraft(); await persistDraft(s); reviewCurrentDraft();
  if(!template.customerAvailable) form.querySelector('.form-error').textContent='Kaynak satışın müşterisi artık kullanılamıyor. Geçerli müşteri seçin.';
}
