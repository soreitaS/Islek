const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export class DraftConflict extends Error {}
export class DraftStore {
  constructor(userId, tenantId) {
    if (!UUID.test(userId) || !UUID.test(tenantId)) throw new Error('Taslak için oturum ve işletme gereklidir.');
    this.key = `islek.sale-drafts.v1.${userId}.${tenantId}`;
  }
  read() {
    let data;
    try { const raw = localStorage.getItem(this.key); data = raw ? JSON.parse(raw) : { version: 1, drafts: [], completed: [] }; }
    catch { throw new Error('Tarayıcıdaki taslaklar okunamadı. Depolama ayarlarını kontrol edin.'); }
    if (data.version !== 1 || !Array.isArray(data.drafts) || data.drafts.length > 20 || !Array.isArray(data.completed) ||
        data.drafts.some(x => !UUID.test(x.id) || !Number.isInteger(x.revision) || x.revision < 1 || typeof x.title !== 'string' || x.title.length > 100 || !validContent(x.content)))
      throw new Error('Taslak verisi okunamıyor; mevcut kayıtlar silinmedi.');
    return data;
  }
  list() { return this.read().drafts.sort((a,b) => b.updatedAt.localeCompare(a.updatedAt)); }
  get(id) { return this.read().drafts.find(x => x.id === id); }
  async change(action) {
    if (!navigator.locks?.request) throw new Error('Taslaklar için güncel bir tarayıcı kullanın.');
    return navigator.locks.request(this.key, () => {
      const data = this.read(), result = action(data);
      try { localStorage.setItem(this.key, JSON.stringify(data)); }
      catch { throw new Error('Taslak kaydedilemedi. Tarayıcı depolaması dolu veya kapalı olabilir.'); }
      return result;
    });
  }
  async save(draft, revision) {
    if (!UUID.test(draft.id) || !validContent(draft.content)) throw new Error('Sepet en fazla 100 ürün, 10 ödeme satırı ve 200 KiB olabilir.');
    return this.change(data => {
      const i = data.drafts.findIndex(x => x.id === draft.id), old = data.drafts[i];
      if (data.completed.includes(draft.id) || (old ? old.revision !== revision : revision !== 0)) throw new DraftConflict('Sepet başka bir sekmede değişti, silindi veya satıldı. Güncel sepeti listeden tekrar açın.');
      if (!old && data.drafts.length >= 20) throw new Error('Bu işletmede en fazla 20 sepet saklanabilir. Önce kullanılmayan bir sepeti silin.');
      const saved = { ...draft, title: String(draft.title || 'Satış sepeti').trim().slice(0,100) || 'Satış sepeti', revision: revision + 1, updatedAt: new Date().toISOString() };
      if (i < 0) data.drafts.push(saved); else data.drafts[i] = saved;
      return saved;
    });
  }
  async remove(id, revision) {
    return this.change(data => {
      const draft = data.drafts.find(x => x.id === id);
      if (draft && draft.revision !== revision) throw new DraftConflict('Sepet başka bir sekmede değişti. Güncel listeyi kontrol edin.');
      data.drafts = data.drafts.filter(x => x.id !== id);
      data.completed = [...data.completed.filter(x => x !== id), id].slice(-100);
    });
  }
  async complete(id) {
    if (!UUID.test(id)) return;
    return this.change(data => { data.drafts = data.drafts.filter(x => x.id !== id); data.completed = [...data.completed.filter(x => x !== id), id].slice(-100); });
  }
}
function validContent(x) {
  return x?.version === 1 && Array.isArray(x.lines) && x.lines.length >= 1 && x.lines.length <= 100 &&
    x.lines.every(line => line && typeof line === 'object' && !Array.isArray(line)) &&
    Array.isArray(x.payments) && x.payments.length <= 10 && x.payments.every(p => p && typeof p === 'object') &&
    new TextEncoder().encode(JSON.stringify(x)).length <= 204800;
}
