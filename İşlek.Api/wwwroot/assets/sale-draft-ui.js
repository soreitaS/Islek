// Form snapshots contain raw strings so incomplete quantities and discounts survive reloads.
export function catalogSnapshot(product) {
  if (!product) return null;
  return Object.fromEntries(['sku','name','unit','kind','unitPrice','taxRate','priceMode'].map(k => [k, String(product[k] ?? '')]));
}
export function captureSaleForm(form, products) {
  const value = key => form.elements[key]?.value || '';
  return {
    version: 1, ...(form.dataset.repeatSource ? { repeatSource: form.dataset.repeatSource } : {}), customerId: value('customerId'), settlement: value('settlement'), operationDate: value('operationDate'), dueDate: value('dueDate'),
    reference: value('reference'), method: value('method'), accountId: value('accountId'), splitPayment: form.elements.splitPayment.checked,
    lines: [...form.querySelectorAll('[data-receipt-line]')].map(row => {
      const line = Object.fromEntries(['productId','quantity','unitPrice','taxRate','priceMode','discountKind','discountValue','discountReason'].map(k => [k, row.querySelector(`[name=${k}]`).value]));
      try { line.catalog = JSON.parse(row.dataset.draftCatalog || 'null'); } catch { line.catalog = null; }
      if (!line.catalog) line.catalog = catalogSnapshot(products.find(p => p.id === line.productId));
      return line;
    }),
    payments: [...form.querySelectorAll('[data-checkout-part]')].map(row => Object.fromEntries(
      [['method','splitMethod'],['accountId','splitAccountId'],['amount','splitAmount']].map(([k,name]) => [k,row.querySelector(`[name=${name}]`).value])))
  };
}
export function meaningful(content, title) {
  return Boolean(title || content.customerId || content.reference || content.lines.some(x => x.productId || x.unitPrice || x.discountReason || (x.quantity && x.quantity !== '1')));
}
export function draftReview(content, products, parties) {
  const errors = [], changes = [], quantities = new Map();
  if (content.customerId && content.customerId !== 'general' && !parties.some(p => p.id === content.customerId && p.isCustomer && !p.isGeneralCustomer)) errors.push('Müşteri artık listede yok. Başka müşteri seçin.');
  for (const line of content.lines) {
    if (!line.productId) continue;
    const p = products.find(p => p.id === line.productId);
    if (!p?.isActive) { errors.push(`${line.catalog?.name || 'Ürün'} arşivde veya bulunamadı; satırı kaldırın ya da başka ürün seçin.`); continue; }
    if (line.catalog && JSON.stringify(catalogSnapshot(p)) !== JSON.stringify(line.catalog)) changes.push(`${p.sku} · ${p.name}: kart bilgileri/fiyatı değişti. Birim: ${p.unit}, tür: ${p.kind === 'Stock' ? 'Ürün' : 'Hizmet'}. Güncel fiyat ${p.unitPrice} TL, KDV %${p.taxRate} (${p.priceMode === 'TaxInclusive' ? 'dahil' : 'hariç'}).`);
    const quantity = quantityUnits(line.quantity);
    if (p.kind === 'Stock' && quantity !== null && quantity > 0n) quantities.set(p.id, (quantities.get(p.id) || 0n) + quantity);
  }
  for (const [id, qty] of quantities) {
    const p = products.find(p => p.id === id);
    if (qty > (quantityUnits(p.stockQuantity ?? 0) ?? 0n)) errors.push(`${p.sku}: güncel stok ${p.stockQuantity ?? 0} ${p.unit}; sepette ${Number(qty) / 10000} var.`);
  }
  return { errors: [...new Set(errors)], changes: [...new Set(changes)] };
}

function quantityUnits(value) {
  const text = String(value ?? '').replace(',', '.');
  if (!/^\d+(?:\.\d{1,4})?$/.test(text)) return null;
  const [whole, fraction = ''] = text.split('.');
  return BigInt(whole) * 10000n + BigInt(fraction.padEnd(4, '0'));
}
