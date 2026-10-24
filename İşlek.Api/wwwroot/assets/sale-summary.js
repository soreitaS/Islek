import { whatsappTextUrl, canShareFile } from './whatsapp.js';
document.querySelector('#print-summary')?.addEventListener('click', () => window.print());
const region = document.querySelector('[data-export-base]');
if (region) {
  const status = document.querySelector('#file-status');
  const download = document.querySelector('#download-summary');
  const share = document.querySelector('#share-summary-file');
  const whatsapp = document.querySelector('#open-summary-whatsapp');
  let ready = null, url = null, busy = false;
  const clear = () => { if (url) URL.revokeObjectURL(url); url = null; ready = null; download.hidden = share.hidden = whatsapp.hidden = true; };
  region.addEventListener('click', async event => {
    const button = event.target.closest('[data-prepare-file]'); if (!button || busy) return;
    busy = true; clear();
    region.querySelectorAll('[data-prepare-file]').forEach(x => x.disabled = true);
    status.textContent = 'Dosya hazırlanıyor…';
    try {
      const format = button.dataset.prepareFile;
      const response = await fetch(`${region.dataset.exportBase}/file/${format}`, { credentials: 'same-origin', cache: 'no-store' });
      if (!response.ok) { const problem = await response.json().catch(() => null); throw new Error(problem?.title || 'Dosya hazırlanamadı. Yeniden deneyin.'); }
      const blob = await response.blob();
      const number = document.querySelector('.document-info dd')?.textContent.trim() || 'satis';
      ready = new File([blob], `${number}-satis-ozeti.${format}`, { type: blob.type });
      url = URL.createObjectURL(ready); download.href = url; download.download = ready.name; download.textContent = `${format.toUpperCase()} indir`; download.hidden = false;
      const canShare = canShareFile(ready);
      whatsapp.href = whatsappTextUrl(number + ' satış özeti', region.dataset.whatsappPhone); whatsapp.hidden = false;
      share.hidden = !canShare;
      status.textContent = canShare ? 'Dosya hazır. Paylaş düğmesinden WhatsApp’ı seçebilir veya dosyayı indirebilirsiniz.' : 'Dosya hazır. Bu tarayıcı dosya paylaşımını desteklemiyor; indirip WhatsApp’a ekleyebilirsiniz.';
    } catch (error) { status.textContent = error.message; }
    finally { busy = false; region.querySelectorAll('[data-prepare-file]').forEach(x => x.disabled = false); }
  });
  // A separate click after preparation preserves the browser's user-gesture requirement.
  share.addEventListener('click', async () => {
    if (!ready || busy) return;
    busy = true; share.disabled = true;
    try { await navigator.share({ files: [ready], title: 'Satış özeti' }); status.textContent = 'Paylaşım menüsü kapandı.'; }
    catch (error) { status.textContent = error.name === 'AbortError' ? 'Paylaşım iptal edildi. Dosya hazır.' : 'Paylaşım açılamadı. Dosyayı indirip WhatsApp’a ekleyebilirsiniz.'; }
    finally { busy = false; share.disabled = false; }
  });
  window.addEventListener('pagehide', clear);
}
