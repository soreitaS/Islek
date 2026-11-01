import { DraftStore, DraftConflict } from '/assets/sale-drafts.js';
import { catalogSnapshot, draftReview, meaningful } from '/assets/sale-draft-ui.js';
const sessions = new Map();
const fingerprint = d => JSON.stringify([String(d.title || 'Satış sepeti').trim() || 'Satış sepeti', d.status || 'Active', d.content]);
const backupKey = store => `${store.key}.current`;
function backup(store) {
    const raw = sessionStorage.getItem(backupKey(store));
    if (!raw) return null;
    try {
        const value=JSON.parse(raw), content=value?.content;
        if(!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value?.id || '') ||
            !Number.isInteger(value.revision) || value.revision<0 || typeof value.title!=='string' || value.title.length>100 ||
            content?.version!==1 || !Array.isArray(content.lines) || content.lines.length<1 || content.lines.length>100 ||
            !Array.isArray(content.payments) || content.payments.length>10 || new TextEncoder().encode(JSON.stringify(content)).length>204800)
            throw new Error();
        return value;
    } catch { throw new Error('Sekmedeki sepet yedeği okunamadı. Mevcut veri korunuyor.'); }
}
function clearBackup(store, id) { if (backup(store)?.id === id) sessionStorage.removeItem(backupKey(store)); }
export function list(user, tenant) { return new DraftStore(user, tenant).list(); }
export function choose(user, tenant, id, fresh) {
    const store = new DraftStore(user, tenant), data = store.read();
    const local = fresh ? null : backup(store);
    const target = id || local?.id;
    const current = target ? data.drafts.find(x => x.id === target) : null;
    if (target && !current && (data.completed.includes(target) || !local || local.id !== target || local.revision > 0))
        return { draft: { id: target, revision: -1, title: '', status: 'Closed', content: {}, updatedAt: null }, restored: true };
    const match = local && local.id === target && (current ? local.revision === current.revision || local.inFlight === fingerprint(current) : local.revision === 0);
    const source = match ? { ...local, revision: current?.revision || 0 } : current;
    return { draft: source || { id: crypto.randomUUID(), revision: 0, title: '', status: 'Active', content: {}, updatedAt: null }, restored: Boolean(source) };
}
export async function remove(user, tenant, id, revision) {
    const store = new DraftStore(user, tenant);
    await store.remove(id, revision); clearBackup(store, id);
}
function capture(s) {
    const f = s.form, val = name => f.querySelector(`[name="${name}"]`)?.value || '';
    const lines = [...f.querySelectorAll('[data-receipt-line]')].map(row => {
        const line = Object.fromEntries(['productId','quantity','unitPrice','taxRate','priceMode','discountKind','discountValue','discountReason'].map(k => [k, row.querySelector(`[name="${k}"]`)?.value || '']));
        try { line.catalog = JSON.parse(row.dataset.draftCatalog || 'null'); } catch { line.catalog = null; }
        line.catalog ??= catalogSnapshot(s.products.find(p => p.id === line.productId));
        return line;
    });
    const split = Boolean(f.querySelector('[name="splitPayment"]')?.checked);
    const payments = split ? [...f.querySelectorAll('[data-checkout-part]')].map(row => Object.fromEntries(
        [['method','splitMethod'],['accountId','splitAccountId'],['amount','splitAmount']].map(([key,name]) => [key,row.querySelector(`[name="${name}"]`)?.value || '']))) : [];
    return { version: 1, ...(s.repeatSource ? { repeatSource: s.repeatSource } : {}),
        ...(s.repeatCustomerUnavailable && val('customerId')===s.repeatCustomerId ? {repeatCustomerUnavailable:true} : {}),
        customerId:val('customerId'), settlement:val('settlement'), operationDate:val('operationDate'), dueDate:val('dueDate'), reference:val('reference'), method:val('method'), accountId:val('accountId'), splitPayment:split, lines, payments };
}
function writeBackup(s) {
    try { sessionStorage.setItem(backupKey(s.store), JSON.stringify({ id:s.id, revision:s.revision, title:s.title, status:s.status, content:s.content, inFlight:s.inFlight })); s.backupOK=true; }
    catch { s.backupOK=false; }
}
function status(s, message, blocked = false) {
    if (!s.disposed) void s.dotnet.invokeMethodAsync('DraftStatus', { message, blocked }).catch(() => {});
}
function record(s) {
    if (s.done || s.conflicted || !s.form.isConnected || s.form.closest('dialog')?.dataset.saving === 'true') return false;
    s.content = capture(s); s.title = s.form.querySelector('[name="draftTitle"]')?.value.trim() || '';
    const signature=fingerprint(s);
    if(signature===s.lastCapture)return false;
    s.lastCapture=signature;
    if (!s.revision && !meaningful(s.content,s.title)) return false;
    if (signature === s.base) return false;
    s.dirty = true; writeBackup(s); return true;
}
async function persist(s) {
    if (s.work) return s.work;
    if (s.conflicted) throw new DraftConflict('Sepet başka sekmede değişti. Sepetler listesinden güncel kaydı açın.');
    s.work = (async () => {
        while (s.dirty && !s.done) {
            if (s.conflicted) throw new DraftConflict('Sepet başka sekmede değişti.');
            const candidate = { id:s.id, title:s.title, status:s.status, content:structuredClone(s.content) };
            const signature = fingerprint(candidate);
            s.dirty=false; s.inFlight=signature; writeBackup(s);
            try {
                const saved = await s.store.save(candidate,s.revision);
                s.revision=saved.revision; s.base=signature; s.inFlight=null; writeBackup(s);
                status(s,'Taslak bu tarayıcıda kaydedildi. Stok ayrılmadı.');
            } catch(error) {
                s.dirty=true; s.conflicted=error instanceof DraftConflict;
                status(s,error.message,true); throw error;
            }
        }
    })();
    try { await s.work; } finally { s.work=null; }
}
export function attach(host,user,tenant,draft,products,parties,dotnet) {
    const form=host.querySelector('form'), token=crypto.randomUUID();
    const s={ form,store:new DraftStore(user,tenant),id:draft.id,revision:draft.revision,title:draft.title,status:'Active',
        content:null,base:draft.revision ? fingerprint(draft) : null,dirty:false,done:false,conflicted:false,backupOK:true,
        products,parties,dotnet,inFlight:null,work:null,repeatSource:draft.content?.repeatSource,
        repeatCustomerUnavailable:draft.content?.repeatCustomerUnavailable,repeatCustomerId:draft.content?.customerId };
    s.changed=()=>{ if(record(s)) void persist(s).catch(()=>{}); };
    s.leaving=event=>{ record(s); if(s.dirty&&!s.backupOK){event.preventDefault();event.returnValue='';} };
    s.storage=event=>{
        if(event.key!==s.store.key || s.done) return;
        try { const latest=s.store.get(s.id); if(s.revision && latest?.revision!==s.revision){s.conflicted=true;status(s,'Sepet başka sekmede değişti, silindi veya satıldı. Sepetler listesinden güncel kaydı açın.',true);} }
        catch(error){s.conflicted=true;status(s,error.message,true);}
    };
    form.addEventListener('input',s.changed); form.addEventListener('change',s.changed);
    window.addEventListener('beforeunload',s.leaving); window.addEventListener('storage',s.storage);
    sessions.set(token,s);
    if(s.revision>0){s.content=capture(s);s.title=form.querySelector('[name="draftTitle"]')?.value.trim()||'';writeBackup(s);}
    return token;
}
export function captureChanges(token) { const s=sessions.get(token); if(s&&!s.done){ if(record(s)) void persist(s).catch(()=>{}); } }
export function fieldValue(token,id) { return sessions.get(token)?.form.querySelector(`[id="${id}"]`)?.value ?? ''; }
export async function flush(token) {
    const s=sessions.get(token); if(!s) throw new Error('Sepet oturumu hazır değil.');
    record(s); await persist(s);
    if(s.conflicted) throw new DraftConflict('Sepet başka sekmede değişti.');
    // Verify the revision again immediately before a sale or explicit navigation.
    const latest=s.store.get(s.id);
    if(s.revision && latest?.revision!==s.revision) throw new DraftConflict('Sepet başka sekmede değişti veya kapandı.');
    return { id:s.id,revision:s.revision,title:s.title,status:s.status,content:s.content,updatedAt:latest?.updatedAt };
}
export function review(token) {
    const s=sessions.get(token), content=capture(s), result=draftReview(content,s.products,s.parties);
    if(content.repeatCustomerUnavailable)result.errors.push('Kaynak satışın müşterisi artık kullanılamıyor. Geçerli müşteri seçin.');
    return result;
}
export async function hold(token) {
    const s=sessions.get(token); await flush(token);
    if(!meaningful(s.content,s.title)) throw new Error('Bekletmek için sepete ürün veya müşteri bilgisi girin.');
    s.status='Held';s.dirty=true;await persist(s);s.done=true;clearBackup(s.store,s.id);
}
export async function discard(token) {
    const s=sessions.get(token); if(s.work) { try { await s.work; } catch { /* CAS below still protects another tab. */ } }
    if(s.conflicted) throw new DraftConflict('Sepet başka sekmede değişti. Güncel listeyi açın.');
    await s.store.remove(s.id,s.revision);s.done=true;clearBackup(s.store,s.id);
}
export async function detach(token) {
    const s=sessions.get(token);if(!s)return;
    s.disposed=true;
    formCleanup(s);
    try {
        if(s.store.read().completed.includes(s.id)){s.done=true;clearBackup(s.store,s.id);}
        else if(!s.done&&!s.conflicted){record(s);await persist(s);}
    } catch { /* Error/backup was already reported; never overwrite a conflicting revision. */ }
    sessions.delete(token);
}
function formCleanup(s) {
    s.form.removeEventListener('input',s.changed);s.form.removeEventListener('change',s.changed);
    window.removeEventListener('beforeunload',s.leaving);window.removeEventListener('storage',s.storage);
}

export async function complete(user,tenant,id) {
    const store=new DraftStore(user,tenant); await store.complete(id); clearBackup(store,id);
}
export async function prepareRepeat(user,tenant) {
    if(sessionStorage.getItem(`islek.pendingSale.${user}.${tenant}`)!==null)throw new Error('Önce bekleyen satışın sonucunu kontrol edin.');
    const store=new DraftStore(user,tenant), local=backup(store), data=store.read();
    if(local && meaningful(local.content,local.title) && !data.completed.includes(local.id)) {
        const saved=data.drafts.find(x=>x.id===local.id);
        if(!saved || fingerprint(saved)!==fingerprint(local)) {
            if(saved ? saved.revision!==local.revision && local.inFlight!==fingerprint(saved) : local.revision!==0)
                throw new DraftConflict('Önceki sepet başka sekmede değişmiş. Sepetler listesinden kontrol edin.');
            await store.save({id:local.id,title:local.title,status:local.status||'Active',content:local.content},saved?.revision||0);
        }
    }
    if(store.list().length>=20)throw new Error('Yeni sepet için önce Sepetler listesindeki kullanılmayan bir kaydı silin.');
}
export async function createRepeat(user,tenant,template,canCredit) {
    await prepareRepeat(user,tenant);
    const store=new DraftStore(user,tenant);
    const lines=template.lines.map(line=>{
        const p=line.currentProduct;
        return {productId:line.productId,quantity:String(line.quantity),unitPrice:p?String(p.unitPrice):'',taxRate:p?String(p.taxRate):'',priceMode:p?.priceMode||'TaxInclusive',
            discountKind:'None',discountValue:'',discountReason:'',catalog:p?catalogSnapshot(p):{sku:line.originalSku,name:line.originalName,unit:line.originalUnit,kind:line.originalKind,unitPrice:'',taxRate:'',priceMode:''}};
    });
    const content={version:1,repeatSource:template.sourceNumber,...(!template.customerAvailable?{repeatCustomerUnavailable:true}:{}),
        customerId:template.isGeneralCustomer?'general':template.customerId,settlement:template.isGeneralCustomer||!canCredit?'Immediate':'Credit',
        operationDate:new Intl.DateTimeFormat('sv-SE',{timeZone:'Europe/Istanbul'}).format(new Date()),dueDate:'',reference:'',method:'Cash',accountId:'',splitPayment:false,payments:[],lines};
    return await store.save({id:crypto.randomUUID(),title:`${template.sourceNumber} tekrar`.slice(0,100),status:'Active',content},0);
}
