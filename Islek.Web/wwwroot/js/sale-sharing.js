import { whatsappTextUrl, canShareFile } from '/assets/whatsapp.js';
const sessions = new Map();
export function attach(host, callback) {
    const id=crypto.randomUUID(), s={host,caption:'Satış özeti',phone:null,file:null,url:null,sharing:false,disposed:false};
    const status=text=>{const node=host.querySelector('[data-share-status]');if(node)node.textContent=text;};
    s.click=async event=>{
        const button=event.target.closest('[data-copy],[data-whatsapp],[data-share-file]');
        if(!button || !host.contains(button) || button.disabled)return;
        if(button.hasAttribute('data-copy')) {
            const input=button.closest('article')?.querySelector('input[readonly]')||host.querySelector('textarea[data-message]');
            if(!input)return;
            try{await navigator.clipboard.writeText(input.value);if(!s.disposed)status('Kopyalandı.');}
            catch{if(!s.disposed){input.focus();input.select();status('Metin seçildi; kopyalayabilirsiniz.');}}return;
        }
        const message=(button.dataset.message||host.querySelector('textarea[data-message]')?.value||s.caption).trim();
        if(!message || message.length>4000){status('1–4000 karakter arasında bir mesaj girin.');return;}
        if(button.hasAttribute('data-whatsapp')) {
            if (s.opening) return;
            s.opening = true;
            window.open(whatsappTextUrl(message,s.phone),'_blank','noopener,noreferrer');
            status('WhatsApp’ta alıcıyı seçip gönderimi tamamlayın.');
            if (callback) {
                try { await callback.invokeMethodAsync('NotifyWhatsAppRequested', crypto.randomUUID()); }
                catch { if (!s.disposed) status('Yönlendirme kaydı doğrulanamadı.'); }
            }
            s.opening = false;
            return;
        }
        if(!s.file || s.sharing)return;
        s.sharing=true;
        const controls=[...host.querySelectorAll('[data-share-file],[data-file-prepare]')].map(x=>[x,x.disabled]);
        controls.forEach(([x])=>x.disabled=true);
        try {
            // Called directly on a separate user click, with the file already prepared.
            await navigator.share({files:[s.file],title:'Satış özeti',text:message});
            if(!s.disposed)status('Paylaşım menüsü kapandı. Gönderim durumunu WhatsApp üzerinden kontrol edebilirsiniz.');
        }catch(error){if(!s.disposed)status(error.name==='AbortError'?'Paylaşım iptal edildi. Dosya hazır.':'Paylaşım açılamadı. Dosyayı indirip WhatsApp’a ekleyebilirsiniz.');}
        finally{s.sharing=false;if(!s.disposed)controls.forEach(([x,disabled])=>x.disabled=disabled);}
    };
    host.addEventListener('click',s.click);sessions.set(id,s);return id;
}
export function context(id,caption,phone){const s=sessions.get(id);if(s){s.caption=caption;s.phone=phone;}}
export async function prepare(id,name,mime,stream){
    const bytes=await stream.arrayBuffer(),s=sessions.get(id);if(!s || s.disposed)return null;
    if(s.url)URL.revokeObjectURL(s.url);
    s.file=new File([bytes],name,{type:mime});s.url=URL.createObjectURL(s.file);
    return {url:s.url,filename:name,canShare:canShareFile(s.file)};
}
export function clear(id){const s=sessions.get(id);if(s){if(s.url)URL.revokeObjectURL(s.url);s.file=null;s.url=null;}}
export function detach(id){const s=sessions.get(id);if(!s)return;s.disposed=true;clear(id);s.host.removeEventListener('click',s.click);sessions.delete(id);}
