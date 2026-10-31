import { BarcodeCamera } from '/assets/barcode-camera.js';
const sessions = new Map();
function current(s) { return !s.closed && s.input.isConnected && s.video.closest('dialog')?.open && !document.hidden; }
function notify(s, method, ...args) { if (!s.closed) void s.dotnet.invokeMethodAsync(method, ...args).catch(() => {}); }
export function attach(input, video, dotnet) {
    const id = crypto.randomUUID(), s = { input, video, dotnet, camera:new BarcodeCamera(), closed:false };
    s.key = event => {
        if (event.key !== 'Enter') return;
        event.preventDefault(); event.stopPropagation();
        if (!event.isComposing && !event.repeat && !input.disabled && current(s)) notify(s,'BarcodeEntered',input.value);
    };
    s.hidden = () => { if (document.hidden) { s.camera.stop(); notify(s,'PauseBarcode'); } };
    s.pagehide = () => { s.camera.stop(); notify(s,'PauseBarcode'); };
    input.addEventListener('keydown',s.key);
    document.addEventListener('visibilitychange',s.hidden); window.addEventListener('pagehide',s.pagehide);
    sessions.set(id,s); return id;
}
export function isCurrent(id) { const s=sessions.get(id); return Boolean(s && current(s)); }
export async function start(id) {
    const s=sessions.get(id); if(!s || !current(s)) return;
    await s.camera.start(s.video, {
        isCurrent:()=>current(s),
        onCode:code=>{if(current(s))notify(s,'CameraCode',code);},
        onStatus:message=>{if(current(s))notify(s,'CameraStatus',message);},
        onStop:()=>notify(s,'CameraState',false)
    });
    if(!s.camera.video)notify(s,'CameraState',false);
}
export function stop(id) { const s=sessions.get(id); if(s)s.camera.stop(); }
export function detach(id) {
    const s=sessions.get(id);if(!s)return;
    s.closed=true;s.camera.stop();
    s.input.removeEventListener('keydown',s.key);document.removeEventListener('visibilitychange',s.hidden);window.removeEventListener('pagehide',s.pagehide);
    sessions.delete(id);
}
