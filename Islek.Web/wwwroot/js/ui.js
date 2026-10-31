export function openDialog(dialog) { if (!dialog.open) dialog.showModal(); }
export function closeDialog(dialog) { if (dialog.open) dialog.close(); }
export function readStockCount(key) { return sessionStorage.getItem(key); }
export function todayInIstanbul() { return new Intl.DateTimeFormat('sv-SE', { timeZone: 'Europe/Istanbul' }).format(new Date()); }
export function reserveStockCount(key, value) {
    const existing = sessionStorage.getItem(key);
    if (existing !== null) return existing;
    sessionStorage.setItem(key, value);
    return value;
}
export function clearStockCount(key, expected) {
    const existing = sessionStorage.getItem(key);
    if (existing !== null && existing !== expected) return false;
    sessionStorage.removeItem(key);
    return true;
}
export const readPending = readStockCount;
export const reservePending = reserveStockCount;
export const clearPending = clearStockCount;
export async function downloadCsv(fileName, stream) {
    const bytes = await stream.arrayBuffer();
    const url = URL.createObjectURL(new Blob([bytes], { type: 'text/csv;charset=utf-8' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    try { link.click(); }
    finally { link.remove(); setTimeout(() => URL.revokeObjectURL(url), 60000); }
}
export function openLegacy(page, userId, tenantId) {
    // Navigation preference only. The API still validates active membership.
    try { sessionStorage.setItem(`islek.tenant.${userId}`, tenantId); } catch { }
    location.assign(`/#${page}`);
}

export async function completeLegacySaleDraft(userId, tenantId, draftId) {
    const { DraftStore } = await import('/assets/sale-drafts.js');
    const store = new DraftStore(userId, tenantId);
    await store.complete(draftId);
    const backupKey = `${store.key}.current`;
    const raw = sessionStorage.getItem(backupKey);
    if (raw && JSON.parse(raw)?.id === draftId) sessionStorage.removeItem(backupKey);
}
