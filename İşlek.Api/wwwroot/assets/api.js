export class ApiError extends Error {
  constructor(status, message, code = null) { super(message); this.status = status; this.code = code; }
}

function messageFor(status, problem) {
  if (status === 429) return 'Çok fazla deneme yaptınız. Bir dakika bekleyip yeniden deneyin.';
  if (status >= 500) return 'İşlem tamamlanamadı. Lütfen biraz sonra tekrar deneyin.';
  if (problem?.errors) return 'Lütfen zorunlu alanları ve girdiğiniz değerleri kontrol edin.';
  if (problem?.title && !/^(One or more|An error|Bad Request|Unauthorized|Forbidden|Not Found)/i.test(problem.title)) return problem.title;
  return ({ 400: 'İsteğiniz doğrulanamadı. Sayfayı yenileyip tekrar deneyin.', 401: 'Oturumunuz sona erdi. Yeniden giriş yapın.',
    403: 'Bu işlem için yetkiniz bulunmuyor.', 404: 'Kayıt bulunamadı.', 409: 'Bu bilgilerle bir kayıt zaten bulunuyor veya kayıt değiştirildi.' })[status] || 'İşlem tamamlanamadı.';
}

async function request(path, options = {}) {
  const method = options.method || 'GET';
  const headers = { Accept: options.download ? 'text/csv' : 'application/json' };
  if (options.key) headers['Idempotency-Key'] = options.key;
  if (method !== 'GET') {
    const csrf = await request('/api/v1/auth/csrf');
    headers['X-CSRF-TOKEN'] = csrf.requestToken;
    if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  }
  let response;
  try {
    response = await fetch(path, { method, headers, credentials: 'same-origin', cache: 'no-store',
      body: options.body === undefined ? undefined : JSON.stringify(options.body), signal: options.signal });
  } catch {
    throw new ApiError(0, 'Sunucuya ulaşılamadı. Bağlantınızı kontrol edip tekrar deneyin.');
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new ApiError(response.status, messageFor(response.status, problem), problem?.code);
  }
  if (options.download) return response.blob();
  return response.status === 204 ? null : response.json();
}

const tenantPath = id => `/api/v1/tenants/${encodeURIComponent(id)}`;
async function allCards(id, kind) {
  const cards = new Map();
  for (let offset = 0; ; offset += 100) {
    const page = await request(`${tenantPath(id)}/${kind}?limit=100&offset=${offset}`);
    page.forEach(card => cards.set(card.id, card));
    if (page.length < 100) return [...cards.values()];
  }
}
export const api = {
  lastCustomerPrice: (id, customerId, productId, signal) => request(`${tenantPath(id)}/sales/last-customer-price?${new URLSearchParams({ customerId, productId })}`, { signal }),
  repeatSale: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/repeat-template`),
  collectionItems: (id, customer, offset = 0) => request(`${tenantPath(id)}/parties/${encodeURIComponent(customer)}/collections/open-items?offset=${offset}&limit=100`),
  collectionHistory: (id, customer, offset = 0) => request(`${tenantPath(id)}/parties/${encodeURIComponent(customer)}/collections?offset=${offset}&limit=25`),
  collection: (id, customer, collection) => request(`${tenantPath(id)}/parties/${encodeURIComponent(customer)}/collections/${encodeURIComponent(collection)}`),
  postCollection: (id, customer, body, key) => request(`${tenantPath(id)}/parties/${encodeURIComponent(customer)}/collections`, { method: 'POST', body, key }),
  partyOpenings: (id, partyId, offset = 0) => request(`${tenantPath(id)}/parties/${encodeURIComponent(partyId)}/opening-balances?offset=${offset}&limit=25`),
  postPartyOpening: (id, partyId, body, key) => request(`${tenantPath(id)}/parties/${encodeURIComponent(partyId)}/opening-balances`, { method: 'POST', body, key }),
  cashCountPreview: (id, account, date) => request(`${tenantPath(id)}/financial-accounts/${encodeURIComponent(account)}/cash-counts/preview?${new URLSearchParams({ date })}`),
  cashCountHistory: (id, account, offset = 0) => request(`${tenantPath(id)}/financial-accounts/${encodeURIComponent(account)}/cash-counts?offset=${offset}&limit=25`),
  postCashCount: (id, account, body, key) => request(`${tenantPath(id)}/financial-accounts/${encodeURIComponent(account)}/cash-counts`, { method: 'POST', body, key }),
  saleFile: (id, saleId, format, signal) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/summary/file/${encodeURIComponent(format)}`, { download: true, signal }),
  saleReminder: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/reminder`),
  reminderLink: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/reminder/link`, { method: 'POST', body, key }),
  saleReceivables: (id, { filter = 'All', offset = 0, limit = 50 } = {}) => request(`${tenantPath(id)}/sales/receivables?${new URLSearchParams({ filter, offset: String(offset), limit: String(limit) })}`),
  productByBarcode: (id, barcode, signal) => request(`${tenantPath(id)}/products/by-barcode?${new URLSearchParams({ barcode })}`, { signal }),
  setProductBarcode: (id, productId, body) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/barcode`, { method: 'PUT', body }),
  exportCards: (id, kind) => request(`${tenantPath(id)}/card-exports/${kind}`, { download: true }),
  previewCards: (id, kind, csv) => request(`${tenantPath(id)}/card-imports/${kind}/preview`, { method: 'POST', body: { csv } }),
  confirmCards: (id, kind, token, key) => request(`${tenantPath(id)}/card-imports/${kind}/confirm`, { method: 'POST', body: { token }, key }),
  me: () => request('/api/v1/auth/me'),
  register: body => request('/api/v1/auth/register', { method: 'POST', body }),
  login: body => request('/api/v1/auth/login', { method: 'POST', body }),
  logout: () => request('/api/v1/auth/logout', { method: 'POST' }),
  setSalesPermissions: (id, memberId, body) => request(`${tenantPath(id)}/memberships/${encodeURIComponent(memberId)}/sales-permissions`, { method: 'PUT', body }),
  salesPermissionHistory: (id, memberId) => request(`${tenantPath(id)}/memberships/${encodeURIComponent(memberId)}/sales-permissions/history`),
  saleAccounts: (id, offset = 0) => request(`${tenantPath(id)}/sales/available-accounts?offset=${offset}&limit=100`),
  tenants: () => request('/api/v1/tenants'),
  createTenant: name => request('/api/v1/tenants', { method: 'POST', body: { name } }),
  product: (id, productId) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}`),
  editProduct: (id, productId, body) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}`, { method: 'PUT', body }),
  setProductStatus: (id, productId, body) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/status`, { method: 'PUT', body }),
  productChanges: (id, productId, offset = 0) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/changes?offset=${offset}&limit=25`),
  setStockThreshold: (id, productId, body) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/stock-threshold`, { method: 'PUT', body }),
  stockAlerts: (id, { filter = 'All', offset = 0, limit = 50 } = {}) => request(`${tenantPath(id)}/products/stock-alerts?${new URLSearchParams({ filter, offset: String(offset), limit: String(limit) })}`),
  profitability: (id, { from = '', to = '' } = {}) => {
    const query = new URLSearchParams(); if (from) query.set('from', from); if (to) query.set('to', to);
    return request(`${tenantPath(id)}/reports/profitability?${query}`);
  },
  salesReport: (id, { from = '', to = '', offset = 0 } = {}) => {
    const query = new URLSearchParams({ offset: String(offset), limit: '50' });
    if (from) query.set('from', from); if (to) query.set('to', to);
    return request(`${tenantPath(id)}/reports/sales?${query}`);
  },
  businessExpenses: (id, { from = '', to = '', category = '', offset = 0 } = {}) => {
    const query = new URLSearchParams({ offset: String(offset), limit: '50' });
    if (from) query.set('from', from); if (to) query.set('to', to); if (category) query.set('category', category);
    return request(`${tenantPath(id)}/business-expenses?${query}`);
  },
  businessExpense: (id, expenseId) => request(`${tenantPath(id)}/business-expenses/${encodeURIComponent(expenseId)}`),
  postBusinessExpense: (id, body, key) => request(`${tenantPath(id)}/business-expenses`, { method: 'POST', body, key }),
  posCommissions: (id, { from = '', to = '', offset = 0 } = {}) => {
    const query = new URLSearchParams({ offset: String(offset), limit: '50' });
    if (from) query.set('from', from); if (to) query.set('to', to);
    return request(`${tenantPath(id)}/pos-commission-expenses?${query}`);
  },
  transfer: (id, transferId) => request(`${tenantPath(id)}/account-transfers/${encodeURIComponent(transferId)}`),
  postTransfer: (id, body, key) => request(`${tenantPath(id)}/account-transfers`, { method: 'POST', body, key }),
  accounts: (id, offset = 0) => request(`${tenantPath(id)}/financial-accounts?${new URLSearchParams({ offset: String(offset), limit: '50' })}`),
  account: (id, accountId, offset = 0) => request(`${tenantPath(id)}/financial-accounts/${encodeURIComponent(accountId)}?offset=${offset}&limit=50`),
  openAccount: (id, body, key) => request(`${tenantPath(id)}/financial-accounts`, { method: 'POST', body, key }),
  products: id => allCards(id, 'products'),
  stockCountState: (id, productId) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/stock-counts/state`),
  postStockCount: (id, productId, body, key) => request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/stock-counts`, { method: 'POST', body, key }),
  stockMovements: (id, productId, { from = '', to = '', offset = 0 } = {}) => {
    const query = new URLSearchParams({ offset: String(offset), limit: '50' });
    if (from) query.set('from', from); if (to) query.set('to', to);
    return request(`${tenantPath(id)}/products/${encodeURIComponent(productId)}/stock-movements?${query}`);
  },
  partyStatement: (id, partyId, { from = '', to = '', offset = 0 } = {}) => {
    const query = new URLSearchParams({ offset: String(offset), limit: '50' });
    if (from) query.set('from', from); if (to) query.set('to', to);
    return request(`${tenantPath(id)}/parties/${encodeURIComponent(partyId)}/statement?${query}`);
  },
  parties: id => allCards(id, 'parties'),
  saleShares: (id, saleId, offset = 0) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/shares?offset=${offset}&limit=50`),
  createSaleShare: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/shares`, { method: 'POST', body, key }),
  revokeSaleShare: (id, saleId, shareId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/shares/${encodeURIComponent(shareId)}`, { method: 'DELETE' }),
  saleReturns: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/returns`),
  createSaleReturn: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/returns`, { method: 'POST', body, key }),
  saleRefunds: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/refunds`),
  recordRefund: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/refunds`, { method: 'POST', body, key }),
  salePayments: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/payments`),
  receivePayment: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/payments`, { method: 'POST', body, key }),
  saleDueDate: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/due-date`),
  changeSaleDueDate: (id, saleId, body, key) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}/due-date`, { method: 'POST', body, key }),
  sale: (id, saleId) => request(`${tenantPath(id)}/sales/${encodeURIComponent(saleId)}`),
  sales: id => request(`${tenantPath(id)}/sales`),
  customerBalances: id => request(`${tenantPath(id)}/sales/customer-balances`),
  createSale: (id, body, key) => request(`${tenantPath(id)}/sales`, { method: 'POST', body, key }),
  receipt: (id, receiptId) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}`),
  purchaseReturns: (id, receiptId) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/returns`),
  createPurchaseReturn: (id, receiptId, body, key) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/returns`, { method: 'POST', body, key }),
  supplierRefunds: (id, receiptId) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/refunds`),
  recordSupplierRefund: (id, receiptId, body, key) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/refunds`, { method: 'POST', body, key }),
  supplierPayments: (id, receiptId) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/payments`),
  paySupplier: (id, receiptId, body, key) => request(`${tenantPath(id)}/goods-receipts/${encodeURIComponent(receiptId)}/payments`, { method: 'POST', body, key }),
  receipts: id => request(`${tenantPath(id)}/goods-receipts`),
  supplierBalances: id => request(`${tenantPath(id)}/goods-receipts/supplier-balances`),
  receiveGoods: (id, body, key) => request(`${tenantPath(id)}/goods-receipts`, { method: 'POST', body, key }),
  members: id => request(`${tenantPath(id)}/memberships`),
  createProduct: (id, body) => request(`${tenantPath(id)}/products`, { method: 'POST', body }),
  party: (id, partyId) => request(`${tenantPath(id)}/parties/${encodeURIComponent(partyId)}`),
  setPartyContact: (id, partyId, body) => request(`${tenantPath(id)}/parties/${encodeURIComponent(partyId)}/contact`, { method: 'PUT', body }),
  createParty: (id, body) => request(`${tenantPath(id)}/parties`, { method: 'POST', body }),
  addEmployee: (id, userId) => request(`${tenantPath(id)}/memberships`, { method: 'POST', body: { userId } }),
  deactivate: (id, memberId) => request(`${tenantPath(id)}/memberships/${encodeURIComponent(memberId)}`, { method: 'DELETE' })
};
