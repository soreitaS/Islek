// Positive decimal arithmetic in integer minor units, matching server AwayFromZero rounding.
function scaled(value, places) {
  const text = String(value ?? '').trim().replace(',', '.');
  if (!new RegExp(`^\\d+(?:\\.\\d{1,${places}})?$`).test(text)) return null;
  const [whole, fraction = ''] = text.split('.');
  return BigInt(whole) * 10n ** BigInt(places) + BigInt(fraction.padEnd(places, '0'));
}
const round = (value, divisor) => (value + divisor / 2n) / divisor;
export const amountCents = value => scaled(value, 2);
export const centsText = value => `${value / 100n}.${String(value % 100n).padStart(2, '0')}`;
export function saleTotalCents(lines) {
  let total = 0n;
  for (const line of lines) {
    const quantity = scaled(line.quantity, 4), price = scaled(line.unitPrice, 4), tax = scaled(line.taxRate, 2);
    if (quantity === null || quantity <= 0n || price === null || tax === null || tax > 10000n) return null;
    let amount = round(quantity * price, 1000000n);
    const kind = line.discountKind || 'None';
    if (kind !== 'None') {
      const discount = amountCents(line.discountValue);
      if (discount === null || discount <= 0n) return null;
      if (kind === 'Percentage') { if (discount > 10000n) return null; amount -= round(amount * discount, 10000n); }
      else if (kind === 'Amount') { if (discount > amount) return null; amount -= discount; }
      else return null;
    }
    if (line.priceMode === 'TaxInclusive') total += amount;
    else if (line.priceMode === 'TaxExclusive') total += amount + round(amount * tax, 10000n);
    else return null;
  }
  return total;
}
